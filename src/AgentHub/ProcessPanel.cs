using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace AgentHub
{
    internal partial class Desk
    {
        sealed class ProcessPosition
        {
            public double Offset,LogOffset;
            public bool? Follow;
            public bool Log=false;
        }

        sealed class ProcessPanel
        {
            readonly Desk owner;
            readonly Stage stage;
            readonly bool detail;
            readonly ProcessPosition position;
            readonly TextBox reader;
            readonly StackPanel history=Stack();
            readonly ScrollViewer events;
            readonly Button reasoning,progress,bottom,copy;
            readonly TextBlock model;
            readonly Grid top;
            readonly Thumb grip;
            ScrollViewer outer;
            bool reading,initialized,restoring=true,resizeRunning;
            bool revealQueued;
            int consumed,logCount=-1;
            double startY,startHeight;
            public readonly Border Frame;

            public ProcessPanel(Desk desk,Stage step,bool inDetail)
            {
                owner=desk;stage=step;detail=inDetail;
                position=detail?stage.DetailPosition:stage.ChatPosition;
                var layout=Rows(0,-1,0);
                Frame=Box(Subtle,12,null,layout);
                Frame.MinHeight=112;
                Frame.ClipToBounds=true;
                reasoning=Btn(null,delegate { Select(false); },26,68,null,8,null,"查看思考过程");
                progress=Btn(null,delegate { Select(true); },26,68,null,8,null,"查看执行进度");
                copy=ActionIcon("copy","复制完整思考过程",delegate { owner.CopyResult(stage.ClientText); },25,15,Secondary);
                bottom=ActionIcon("down","回到最新内容",delegate { JumpToLatest(); },25,16,Secondary);
                model=Label(OptionsLabel(stage.App),12,Muted);
                model.ToolTip=OptionsLabel(stage.App);
                var options=Prefix(Row(reasoning,Space(progress,3)),Space(model,9));
                top=Pair(options,Row(bottom,copy));
                Put(layout,Space(top,9,7,8,5));
                reader=new TextBox {
                    FontFamily=Font,FontSize=13.5,Foreground=Paint(Secondary),IsReadOnly=true,
                    IsUndoEnabled=false,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,Cursor=Cursors.IBeam,
                    VerticalContentAlignment=VerticalAlignment.Top,HorizontalContentAlignment=HorizontalAlignment.Stretch,
                    HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto
                };
                TextBlock.SetLineHeight(reader,22);
                AutomationProperties.SetName(reader,Translate("完整思考过程"));
                reader.AddHandler(ScrollViewer.ScrollChangedEvent,new ScrollChangedEventHandler(OnTextScrolled));
                reader.Loaded+=delegate {
                    var host=reader.Template.FindName("PART_ContentHost",reader) as ScrollViewer;
                    if (host==null) return;
                    host.ApplyTemplate();
                    var bar=host.Template.FindName("PART_VerticalScrollBar",host) as ScrollBar;
                    if (bar!=null) { bar.Width=9;bar.Opacity=.8; }
                };
                Put(layout,Space(reader,13,1,6),0,1);
                events=Scroll(Space(history,4,0,9,2));
                events.ScrollChanged+=delegate(object sender,ScrollChangedEventArgs args) {
                    if (!restoring && !reading && events.IsVisible) position.LogOffset=events.VerticalOffset;
                };
                AutomationProperties.SetName(events,Translate("执行进度列表"));
                Put(layout,Space(events,9,0,4),0,1);
                grip=new Thumb();
                grip.SetResourceReference(FrameworkElement.StyleProperty,"ActivityGrip");
                Tip(grip,"上下拖动调整高度，双击恢复默认高度");
                AutomationProperties.SetName(grip,Translate("调整过程面板高度"));
                Put(layout,grip,0,2);
                grip.DragStarted+=delegate {
                    resizeRunning=true;
                    startY=Mouse.GetPosition(owner.surface).Y;
                    startHeight=Frame.ActualHeight;
                };
                grip.DragDelta+=delegate(object sender,DragDeltaEventArgs args) {
                    double change=Mouse.GetPosition(owner.surface).Y-startY;
                    Resize(grip.IsDragging?startHeight+change:Frame.ActualHeight+args.VerticalChange);
                };
                grip.DragCompleted+=delegate(object sender,DragCompletedEventArgs args) {
                    if (args.Canceled) Resize(startHeight);
                    resizeRunning=false;owner.SaveSoon();
                };
                grip.PreviewMouseDoubleClick+=delegate(object sender,MouseButtonEventArgs args) {
                    args.Handled=true;ResetHeight();
                };
                grip.PreviewKeyDown+=delegate(object sender,KeyEventArgs args) {
                    if (args.Key==Key.Home) ResetHeight();
                    else if (args.Key==Key.Up || args.Key==Key.Down) {
                        Resize(Frame.ActualHeight+(args.Key==Key.Up?-20:20));owner.SaveSoon();
                    } else return;
                    args.Handled=true;
                };
                Frame.PreviewMouseWheel+=OnWheel;
                Frame.SizeChanged+=delegate(object sender,SizeChangedEventArgs args) {
                    if (args.PreviousSize.Height>0 && args.NewSize.Height>args.PreviousSize.Height) RevealGrip();
                };
                Frame.Loaded+=delegate {
                    DependencyObject parent=Frame;
                    while ((parent=VisualTreeHelper.GetParent(parent))!=null && !(parent is ScrollViewer)) { }
                    outer=parent as ScrollViewer;
                    if (outer!=null) outer.SizeChanged+=OuterChanged;
                    UpdateHeight();
                    Restore();
                };
                Frame.Unloaded+=delegate {
                    restoring=true;
                    if (outer!=null) outer.SizeChanged-=OuterChanged;
                    outer=null;
                };
            }
            void OuterChanged(object sender,SizeChangedEventArgs args)
            {
                if (args.HeightChanged) {
                    UpdateHeight();
                    if (args.PreviousSize.Height>args.NewSize.Height) RevealGrip();
                }
            }
            void RevealGrip()
            {
                if (revealQueued || outer==null) return;
                revealQueued=true;
                Frame.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(delegate {
                    revealQueued=false;
                    if (outer==null || !Frame.IsVisible || outer.ViewportHeight<=0) return;
                    double top=Frame.TranslatePoint(new Point(0,0),outer).Y;
                    double move=top+Frame.ActualHeight+4-outer.ViewportHeight;
                    if (top<outer.ViewportHeight && move>0) outer.ScrollToVerticalOffset(outer.VerticalOffset+move);
                }));
            }
            void UpdateHeight()
            {
                double viewport=outer!=null && outer.ActualHeight>1?outer.ActualHeight:owner.WindowHeight-250;
                Frame.MaxHeight=Math.Max(Frame.MinHeight,Math.Floor(viewport-38));
                if (stage.ActivityHeight>0) Frame.Height=Math.Min(stage.ActivityHeight,Frame.MaxHeight);
                else if (stage.ClientTextLength>0) Frame.Height=Math.Min(Frame.MaxHeight,detail?292:236);
                else Frame.Height=Math.Min(Frame.MaxHeight,Math.Min(208,Math.Max(112,64+stage.Activity.Count*21+
                    (!detail && stage.Assignment!=""?44:0)+(!detail && stage.Output!=""?42:0))));
            }
            void Resize(double proposed)
            {
                stage.ActivityHeight=Math.Round(Math.Max(Frame.MinHeight,Math.Min(Frame.MaxHeight,proposed)));
                Frame.Height=stage.ActivityHeight;
                RevealGrip();
            }
            void ResetHeight()
            {
                stage.ActivityHeight=0;UpdateHeight();owner.SaveSoon();
            }
            void Select(bool log)
            {
                if (position.Log==log) return;
                position.Log=log;
                Render();
            }
            void ToolBar()
            {
                bool has=stage.ClientTextLength>0;
                reasoning.Visibility=progress.Visibility=has?Visibility.Visible:Visibility.Collapsed;
                copy.Visibility=reading?Visibility.Visible:Visibility.Collapsed;
                model.Margin=has?Gap(9):Gap(4);
                reasoning.Content=Label("思考过程",12.5,reading?TextInk:Muted,reading);
                progress.Content=Label("执行进度",12.5,reading?Muted:TextInk,!reading);
                reasoning.Background=Paint(reading?SelectedFill:null);
                progress.Background=Paint(reading?null:SelectedFill);
                AutomationProperties.SetItemStatus(reasoning,reading?Translate("已选中"):"");
                AutomationProperties.SetItemStatus(progress,reading?"":Translate("已选中"));
                reader.Visibility=reading?Visibility.Visible:Visibility.Collapsed;
                events.Visibility=reading?Visibility.Collapsed:Visibility.Visible;
                UpdateJump();
            }
            void UpdateJump()
            {
                bottom.Visibility=reading && position.Follow==false && reader.ExtentHeight>reader.ViewportHeight+2?
                    Visibility.Visible:Visibility.Collapsed;
            }
            void JumpToLatest()
            {
                position.Follow=true;
                reader.ScrollToEnd();
                UpdateJump();
            }
            void Restore()
            {
                if (!Frame.IsVisible) return;
                restoring=true;
                Frame.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(delegate {
                    if (Frame.IsVisible) {
                        if (reading) {
                            if (position.Follow==true) reader.ScrollToEnd();
                            else reader.ScrollToVerticalOffset(position.Offset);
                        } else events.ScrollToVerticalOffset(position.LogOffset);
                    }
                    restoring=false;UpdateJump();
                }));
            }
            void OnTextScrolled(object sender,ScrollChangedEventArgs args)
            {
                if (!reading || !reader.IsVisible || restoring) return;
                if (args.ExtentHeightChange==0 && args.ViewportHeightChange==0 && args.VerticalChange!=0)
                    position.Follow=args.VerticalOffset+args.ViewportHeight>=args.ExtentHeight-2;
                if (position.Follow==true && (args.ExtentHeightChange!=0 || args.ViewportHeightChange!=0)
                    && args.ExtentHeight-args.ViewportHeight>args.VerticalOffset+2 && reader.SelectionLength==0)
                    reader.ScrollToEnd();
                if (args.VerticalChange!=0) position.Offset=args.VerticalOffset;
                UpdateJump();
            }
            void OnWheel(object sender,MouseWheelEventArgs args)
            {
                if (resizeRunning || args.Delta==0) return;
                double viewport=reading?reader.ViewportHeight:events.ViewportHeight;
                double maximum=reading?reader.ExtentHeight-viewport:events.ScrollableHeight;
                int lines=SystemParameters.WheelScrollLines;
                double move=-args.Delta/120d*(lines<0?Math.Max(22,viewport-22):22*lines);
                if (maximum<=1) {
                    if (outer==null) return;
                    outer.ScrollToVerticalOffset(outer.VerticalOffset+move);
                } else if (reading) {
                    double next=Math.Max(0,Math.Min(maximum,reader.VerticalOffset+move));
                    position.Offset=next;position.Follow=next>=maximum-2;
                    reader.ScrollToVerticalOffset(next);UpdateJump();
                } else {
                    position.LogOffset=Math.Max(0,Math.Min(maximum,events.VerticalOffset+move));
                    events.ScrollToVerticalOffset(position.LogOffset);
                }
                args.Handled=true;
            }
            void DrawLog()
            {
                history.Children.Clear();
                if (stage.App.Kind=="dsh" && stage.State!=StageState.Working && stage.ClientTextLength==0 &&
                    stage.Activity.Contains("正在思考"))
                    history.Children.Add(Space(Body("此步骤只记录了状态，没有可回看的思考文本。",12.5,Muted,20),0,0,0,6));
                if (!detail && stage.Assignment!="")
                    history.Children.Add(Space(Body(Translate("收到的任务")+" · "+WorkPreview(stage.Assignment),12.5,Secondary,20),0,0,0,5));
                for (int index=0;index<stage.Activity.Count;index++) {
                    string item=stage.Activity[index];
                    var point=Space(TopOf(Dot(index==stage.Activity.Count-1?Secondary:Faint,4)),2,8,9);
                    bool summary=item.StartsWith("思考摘要",StringComparison.Ordinal) || item.StartsWith("工作摘要",StringComparison.Ordinal);
                    history.Children.Add(Prefix(point,Body(ActivityText(item),12.5,summary?TextInk:Muted,20)));
                }
                if (!detail && stage.State==StageState.Finished && stage.Output!="" && stage.Action!="汇总") {
                    var caption=Translate(stage.Action=="决策"?"已分配任务":stage.Action=="监督"?"复核结论":stage.Action=="建议"?"决策建议":"执行结果");
                    history.Children.Add(Space(Body(caption+" · "+WorkPreview(stage.Output),12.5,Secondary,20),0,5));
                }
                logCount=stage.Activity.Count;
            }
            public void Render()
            {
                int length=stage.ClientTextLength;
                bool next=length>0 && !position.Log;
                bool changed=!initialized || reading!=next;
                bool wasCollapsed=Frame.Visibility!=Visibility.Visible;
                Frame.Visibility=Visibility.Visible;
                if (changed || wasCollapsed || (!reading && logCount!=stage.Activity.Count)) UpdateHeight();
                if (changed || wasCollapsed) {
                    restoring=true;
                    reading=next;
                    if (position.Follow==null && reading) position.Follow=stage.State==StageState.Working;
                    ToolBar();initialized=true;
                }
                if (!reading && (logCount!=stage.Activity.Count || changed)) DrawLog();
                if (reading && consumed<length) {
                    reader.AppendText(stage.ClientTextFrom(consumed));
                    consumed=length;
                    if (position.Follow==true && reader.SelectionLength==0) reader.ScrollToEnd();
                }
                if (changed || wasCollapsed) Restore();
            }
        }
    }
}
