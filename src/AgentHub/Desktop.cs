using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.Reflection;
using System.Windows.Shell;

[assembly: AssemblyTitle("agentHub")]
[assembly: AssemblyProduct("agentHub")]
[assembly: AssemblyDescription("本机多客户端协作中枢")]
[assembly: AssemblyVersion("1.6.29.0")]
[assembly: AssemblyCopyright("Copyright © 2026 woody20100715-collab. All rights reserved.")]

namespace AgentHub
{
    internal partial class Desk : Window
    {
        [STAThread]
        public static void Main(string[] arguments)
        {
            if (arguments.Length==1 && arguments[0]=="--hub-folder-event") {
                Environment.ExitCode=DesktopFolder.HandleEvent();
                return;
            }
            var application = new Application();
            using (var resource=Assembly.GetExecutingAssembly().GetManifestResourceStream("Theme.xaml"))
            {
                application.Resources=(ResourceDictionary)System.Windows.Markup.XamlReader.Load(resource);
            }
            bool first;
            using (var gate=new System.Threading.Mutex(true,@"Local\AgentHub.Clients.Desktop.07",out first))
            using (var wake=new System.Threading.EventWaitHandle(false,System.Threading.EventResetMode.AutoReset,@"Local\AgentHub.Clients.Restore.07")) {
                if (!first) { wake.Set();return; }
                var desk=new Desk();
                var listener=System.Threading.ThreadPool.RegisterWaitForSingleObject(wake,delegate {
                    if (desk.Dispatcher.HasShutdownStarted) return;
                    desk.Dispatcher.BeginInvoke(new Action(desk.RestoreWindow));
                },null,-1,false);
                try { application.Run(desk); }
                finally { listener.Unregister(null);gate.ReleaseMutex(); }
            }
        }

        readonly Grid surface=new Grid(), modalLayer=new Grid { Visibility=Visibility.Collapsed };
        readonly ContentControl front=new ContentControl { HorizontalContentAlignment=HorizontalAlignment.Stretch, VerticalContentAlignment=VerticalAlignment.Stretch };
        readonly Border windowEdge=Box(SidebarColor,13,BorderLine);
        readonly RectangleGeometry windowOutline=new RectangleGeometry();
        Grid columns;
        TextBox input;
        string voiceLanguage="auto";
        readonly WeakReference lastTextArea=new WeakReference(null);
        ScrollViewer transcript;
        Button fullButton;
        FrameworkElement toast;
        readonly DispatcherTimer toastTimer=new DispatcherTimer { Interval=TimeSpan.FromSeconds(2.4) };
        readonly List<Action> layoutRules=new List<Action>();
        bool lastNarrow, lastShort, lastCompact, lastTight, lastMicro;
        void Adapt(Action update)
        {
            layoutRules.Add(update);
            update();
        }
        void UpdateDensity()
        {
            lastNarrow=Narrow;lastCompact=Compact;lastShort=Short;lastTight=Tight;lastMicro=Micro;
            previousSlim=SlimChat;previousChatMargin=ChatMargin;
            foreach (var apply in layoutRules) apply();
        }
        double DividerOverride;
        double WindowWidth { get { return surface.ActualWidth>1?surface.ActualWidth:Width-2; } }
        double WindowHeight { get { return surface.ActualHeight>1?surface.ActualHeight:Height-2; } }
        bool Narrow { get { return WindowWidth<974 && showGraph; } }
        bool Compact { get { return WindowWidth<1330 && showGraph; } }
        bool Short { get { return WindowHeight<875; } }
        bool Tight { get { return WindowHeight<775; } }
        bool SideHidden { get { return sidebarHidden || Narrow; } }
        double SideWidth { get { return SideHidden?62:Math.Max(204,Math.Min(258,WindowWidth-804)); } }
        const double MinimumChat=358,MinimumGraph=368;
        double GraphWidth
        {
            get
            {
                if (!showGraph) return 0;
                double available=WindowWidth-SideWidth;
                double preferred=DividerOverride>0 ? DividerOverride : Math.Min(690,Math.Max(446,Math.Round(available*.452)));
                return Math.Max(MinimumGraph,Math.Min(available-MinimumChat,preferred));
            }
        }
        double ChatWidth { get { return WindowWidth-SideWidth-GraphWidth; } }
        bool SlimChat { get { return ChatWidth<545; } }
        bool SmallChat { get { return ChatWidth<427; } }
        double ChatMargin { get { return SmallChat?14:SlimChat?18:(ChatWidth<635?24:34); } }
        bool Micro { get { return WindowHeight<687; } }
        bool previousSlim;
        double previousChatMargin;

        public Desk():this(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AgentHub"))
        {
            EnableTray();
            StartOpening(false);
        }
        internal Desk(string folder)
        {
            interfaceLanguage="system";
            LoadLocalState(folder);
            ApplyInterfaceLanguage();
            Title="agentHub";
            UpdateShellMark();
            FontFamily=Font;
            FontSize=14;
            Foreground=Paint(TextInk);
            ApplyTheme();
            UseLayoutRounding=true;
            SnapsToDevicePixels=true;
            TextOptions.SetTextFormattingMode(this,TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(this,TextRenderingMode.Grayscale);
            var work=SystemParameters.WorkArea;
            MinWidth=Math.Min(910,work.Width);
            MinHeight=Math.Min(600,work.Height);
            Width=Math.Min(1064,Math.Max(MinWidth,Math.Floor(work.Width*.97)));
            Height=Math.Min(618,Math.Max(MinHeight,Math.Floor(work.Height*.97)));
            if (Width<870) showGraph=false;
            WindowStartupLocation=WindowStartupLocation.CenterScreen;
            WindowStyle=WindowStyle.None;
            ResizeMode=ResizeMode.CanResize;
            WindowChrome.SetWindowChrome(this, new WindowChrome {
                CaptionHeight=0, GlassFrameThickness=new Thickness(0), CornerRadius=new CornerRadius(13),
                ResizeBorderThickness=new Thickness(6),UseAeroCaptionButtons=false
            });
            surface.Children.Add(front);
            surface.Children.Add(modalLayer);
            windowEdge.Child=surface;
            windowEdge.Clip=windowOutline;
            windowEdge.SizeChanged+=delegate {
                windowOutline.Rect=new Rect(0,0,windowEdge.ActualWidth,windowEdge.ActualHeight);
            };
            UpdateFrameShape();
            Content=windowEdge;
            SourceInitialized+=delegate { ConnectWindow(); };
            foreach (var client in clients) RecordInstallation(client,Detect(client));
            Closing+=OnDeskClosing;
            InitializeVoice();
            InitializeWallpaper();
            PrepareNotifications();
            toastTimer.Tick+=delegate { ClearNotice(); };
            surface.SizeChanged+=delegate {
                if (columns==null) return;
                UpdateColumns();
            };
            StateChanged+=delegate {
                UpdateFrameShape();
                windowEdge.BorderThickness=new Thickness(WindowState==WindowState.Maximized?0:1);
                if (fullButton!=null) {
                    fullButton.Content=Icon(WindowState==WindowState.Maximized?"restore":"maximize",15,TextInk,1.6);
                    Tip(fullButton,WindowState==WindowState.Maximized?"还原":"最大化");
                }
            };
            PreviewKeyDown+=OnKeys;
            AddHandler(Keyboard.GotKeyboardFocusEvent,new KeyboardFocusChangedEventHandler(delegate(object sender,KeyboardFocusChangedEventArgs e) {
                if (e.NewFocus is TextBoxBase) lastTextArea.Target=e.NewFocus;
            }),true);
            Loaded+=delegate { Redraw();if (opening==null && loadWarning!="") Notice(loadWarning); };
        }
        void UpdateFrameShape()
        {
            double corner=WindowState==WindowState.Maximized?0:13;
            windowOutline.RadiusX=windowOutline.RadiusY=corner;
            windowEdge.CornerRadius=new CornerRadius(corner);
        }
        void OnKeys(object sender,KeyEventArgs args)
        {
            Key key=args.Key==Key.System?args.SystemKey:args.Key;
            if (opening!=null) {
                if (key==Key.F4 && Keyboard.Modifiers==ModifierKeys.Alt) return;
                args.Handled=true;
                return;
            }
            if (key==Key.ImeProcessed || key==Key.DeadCharProcessed) return;
            if (HandleFileKeys(key,Keyboard.Modifiers,args.IsRepeat)) { args.Handled=true;return; }
            if ((key==Key.V && Keyboard.Modifiers==ModifierKeys.Control || key==Key.Insert && Keyboard.Modifiers==ModifierKeys.Shift) &&
                !(Keyboard.FocusedElement is TextBoxBase) && (codeView==null || !codeView.IsKeyboardFocusWithin) && EditorReady(input) && PasteFiles(input)) {
                args.Handled=true;return;
            }
            if (HandleShortcut(key,Keyboard.Modifiers,args.IsRepeat)) args.Handled=true;
        }
        void FocusInput()
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(delegate {
                if (!EditorReady(input)) return;
                input.Focus();
                input.CaretIndex=input.Text.Length;
            }));
        }
        void ChangeMaximize()
        {
            WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;
        }
        T DragRegion<T>(T header) where T:FrameworkElement
        {
            header.MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs args) {
                if (args.Handled || args.LeftButton!=MouseButtonState.Pressed) return;
                if (args.ClickCount==2) { ChangeMaximize(); return; }
                if (WindowState==WindowState.Maximized) {
                    Point local=args.GetPosition(this);
                    var point=PointToScreen(local);
                    var transform=PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice;
                    point=transform.Transform(point);
                    double percent=local.X/ActualWidth;
                    WindowState=WindowState.Normal;
                    Left=point.X-ActualWidth*percent;
                    Top=point.Y-local.Y;
                }
                DragMove();
            };
            return header;
        }
        StackPanel SystemButtons()
        {
            var minimize=Btn(Icon("minimize",15,TextInk,1.55),delegate{ WindowState=WindowState.Minimized; },30,44,null,5,null,"最小化");
            fullButton=Btn(Icon(WindowState==WindowState.Maximized?"restore":"maximize",15,TextInk,1.6),ChangeMaximize,30,44,null,5,null,WindowState==WindowState.Maximized?"还原":"最大化");
            var close=Btn(Icon("close",18,TextInk,1.6),Close,30,44,null,5,null,KeepTrayIcon?"关闭到系统托盘":"关闭");
            close.MouseEnter+=delegate { close.Background=Paint(TextInk); close.Content=Icon("close",18,OnAccent,1.7); };
            close.MouseLeave+=delegate { close.Background=Brushes.Transparent; close.Content=Icon("close",18,TextInk,1.6); };
            return Space(Row(minimize,fullButton,close),0,0,2);
        }
        void ToggleGraph()
        {
            showGraph=!showGraph;
            if (!showGraph) active.Tabs.Wide=false;
            SaveSoon();
            RedrawKeepingScroll();
        }
        void RedrawKeepingScroll()
        {
            double offset=transcript==null?-1:transcript.VerticalOffset;
            bool follow=transcript==null || transcript.ScrollableHeight-offset<32;
            Redraw();
            if (!follow && transcript!=null) transcript.ScrollToVerticalOffset(offset);
        }
        bool NeedsLayout()
        {
            return lastNarrow!=Narrow || lastShort!=Short || lastCompact!=Compact || lastTight!=Tight ||
                lastMicro!=Micro || previousSlim!=SlimChat || previousChatMargin!=ChatMargin;
        }
        void ToggleSidebar()
        {
            if (Narrow) { Search(); return; }
            sidebarHidden=!sidebarHidden;SaveSoon();
            Redraw();
        }
        void UpdateColumns()
        {
            var left=columns.ColumnDefinitions[0];
            var right=columns.ColumnDefinitions[2];
            double side=SideWidth,graph=GraphWidth;
            if (left.Width.Value!=side) left.Width=new GridLength(side);
            if (right.Width.Value!=graph) right.Width=new GridLength(graph);
            if (NeedsLayout()) UpdateDensity();
        }
        void Redraw()
        {
            DetachTabs();
            if (dictation!=null && (active!=dictation.Owner || showingPreferences)) CancelVoice();
            needsRefresh=false;
            activityViews.Clear();
            updateAttachments=null;
            bool wasTyping=input!=null && input.IsKeyboardFocused;
            int caret=input==null?0:input.SelectionStart;
            int selection=input==null?0:input.SelectionLength;
            CloseOverlay();
            graphViewport=null; graphStage=null;
            PrepareWallpaper();
            nodes.Clear();centers.Clear();links=null;
            layoutRules.Clear();
            UpdateDensity();
            var shell=Rows(34,-1);
            Put(shell,TitleStrip());
            if (showingPreferences) {
                columns=null;
                Put(shell,PreferenceLayout(),0,1);
                front.Content=shell;
                return;
            }
            var main=Columns(SideWidth,-1,GraphWidth);
            columns=main;
            UpdateColumns();
            var regular=Put(main,Sidebar(false));
            var rail=Put(main,Sidebar(true));
            Adapt(delegate {
                regular.Visibility=SideHidden?Visibility.Collapsed:Visibility.Visible;
                rail.Visibility=SideHidden?Visibility.Visible:Visibility.Collapsed;
            });
            var chatPanel=Box(Surface,17,PaneLine,Chat());
            if (PhotoVisible) {
                chatPanel.Background=WindowTint(darkTheme?.14:.09);
                chatPanel.BorderBrush=GlassEdge;
            }
            chatPanel.CornerRadius=new CornerRadius(17,0,0,17);
            chatPanel.BorderThickness=Gap(1,1);
            Put(main,chatPanel,1);
            if (showGraph) {
                bool wide=active.Tabs.Wide;
                tabHost=new Border { Background=Paint(Surface),ClipToBounds=true };
                if (wide) {
                    foreach (UIElement element in main.Children) element.Visibility=Visibility.Collapsed;
                    Put(main,tabHost);
                    Grid.SetColumnSpan(tabHost,3);
                } else Put(main,tabHost,2);
                DrawTabs();
                var splitter=new Thumb { Background=Brushes.Transparent, Cursor=Cursors.SizeWE, Width=7, HorizontalAlignment=HorizontalAlignment.Left,
                    Margin=Gap(-3), Opacity=0, Focusable=false };
                double start=0, cursor=0;
                splitter.DragStarted+=delegate { start=GraphWidth; cursor=Mouse.GetPosition(surface).X; };
                splitter.DragDelta+=delegate {
                    DividerOverride=Math.Max(MinimumGraph, Math.Min(WindowWidth-SideWidth-MinimumChat,start-(Mouse.GetPosition(surface).X-cursor)));
                    UpdateColumns();
                };
                splitter.DragCompleted+=delegate { UpdateColumns(); };
                splitter.MouseDoubleClick+=delegate { DividerOverride=0; UpdateColumns(); };
                if (!wide) Put(main,splitter,2);
            }
            Put(shell,main,0,1);
            front.Content=shell;
            if (wasTyping && input!=null) { input.Focus(); caret=Math.Min(caret,input.Text.Length);input.Select(caret,Math.Min(selection,input.Text.Length-caret)); }
            if (transcript!=null) transcript.ScrollToEnd();
        }
        void ClearNotice()
        {
            toastTimer.Stop();
            if (toast!=null) surface.Children.Remove(toast);
            toast=null;
        }
        void Notice(string message)
        {
            ShowNotice(Label(message,13.5,OnAccent),false);
        }
        void ActionNotice(string message,string action,Action perform)
        {
            var click=Btn(Label(action,13.5,OnAccent,true),delegate {
                ClearNotice();
                perform();
            },28);
            AutomationProperties.SetName(click,Translate(action));
            click.Padding=Inset(8,0);
            ShowNotice(Row(Label(message,13.5,OnAccent),Space(click,12)),true);
        }
        void ShowNotice(FrameworkElement content,bool interactive)
        {
            ClearNotice();
            toast=CenterOf(Box(TextInk,19,null,content));
            ((Border)toast).Padding=interactive?Gap(18,6,10,6):Inset(20,11);
            toast.IsHitTestVisible=interactive;
            bool aboveChat=interactive && !showingPreferences;
            toast.VerticalAlignment=aboveChat?VerticalAlignment.Top:VerticalAlignment.Bottom;
            toast.Margin=aboveChat?Gap(0,92):Gap(0,0,0,48);
            toast.Effect=Shade(16,.18);
            surface.Children.Add(toast);
            toastTimer.Interval=TimeSpan.FromSeconds(interactive?5:2.4);
            toastTimer.Start();
        }
        FrameworkElement Sidebar(bool hidden)
        {
            var bar=Rows(44,0,-1,0);
            var icon=Logo("hub",23);
            var brand=Row(Space(icon,0,0,8),Label("agentHub",16,PhotoVisible?GlassText:darkTheme?SideText:TextInk,true));
            var collapse=ActionIcon("panel",ShortcutHint("收起侧栏",Shortcut.Sidebar),ToggleSidebar,30,18.5,SideMuted);
            var top=hidden?(UIElement)Btn(Logo("hub",27),ToggleSidebar,42,44,null,9,null,ShortcutHint(Narrow?"查看对话":"展开侧栏",Shortcut.Sidebar)):
                Space(Pair(brand,collapse),15,0,12);
            var title=DragRegion(Overlay(top));
            title.Background=Brushes.Transparent;
            Put(bar,title);
            var compose=hidden?ActionIcon("pen",ShortcutHint("新建对话",Shortcut.NewChat),NewSession,40,19,OnAccent,Accent):
                NavButton("pen","新建对话",NewSession,true,ShortcutLabel(Shortcut.NewChat," "));
            var search=hidden?ActionIcon("search",ShortcutHint("搜索对话",Shortcut.SearchChats),Search,40,19):
                NavButton("search","搜索对话",Search,false,ShortcutLabel(Shortcut.SearchChats," "));
            var actions=Stack(compose,Space(search,0,2));
            Put(bar,Space(actions,hidden?0:9,7,hidden?0:9,4),0,1);
            var bottom=Stack();
            if (hidden) {
                var expand=ActionIcon(Narrow?"history":"panel",Narrow?"查看对话":"展开侧栏",ToggleSidebar,40,19);
                Adapt(delegate {
                    expand.Content=Icon(Narrow?"history":"panel",19,Secondary);
                    Tip(expand,ShortcutHint(Narrow?"查看对话":"展开侧栏",Shortcut.Sidebar));
                });
                Put(bar,TopOf(expand),0,2);
                bottom.Children.Add(ActionIcon("clients","客户端管理",Manage,40,20));
                bottom.Children.Add(ActionIcon("gear",ShortcutHint("设置",Shortcut.Settings),Settings,40,20));
            } else {
                var history=Stack();
                foreach (string groupName in new [] { "今天","昨天","过去 7 天","更早" }) {
                    var items=VisibleChats.Where(session=>session.Group==groupName).ToList();
                    if (items.Count==0) continue;
                    var timeTitle=Label(groupName,12.5,PhotoVisible?GlassSecondary:SideMuted);
                    history.Children.Add(timeTitle);
                    Adapt(delegate { timeTitle.Margin=Gap(8,Tight?9:Short?14:21,0,Tight?4:7); });
                    foreach (var session in items) {
                        bool selected=session==active;
                        var color=PhotoVisible?(selected?GlassText:GlassSecondary):selected?SideActive:SideText;
                        var titleBlock=RawLabel(SessionTitle(session),13,color,selected);
                        var caption=Prefix(Space(Icon(session.Run==null?"chat":"progress",15,selected?SideActive:SideMuted,1.65),0,0,9),titleBlock);
                        var item=Btn(caption,delegate { Pick(session); },Tight?29:Short?33:36,0,selected?SelectedFill:null,13);
                        if (selected) item.Background=PhotoVisible?Paint(darkTheme?"#29FFFFFF":"#72FFFFFF"):ActiveRowBrush();
                        Adapt(delegate {
                            item.Height=Tight?29:Short?33:36;
                            item.Padding=Gap(Compact?9:12,0,selected?(Compact?28:34):10);
                        });
                        item.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                        AutomationProperties.SetName(item,SessionTitle(session));
                        var menu=RightOf(Space(ActionIcon("more","对话选项",null,26,17,selected?Accent:Muted),0,0,Compact?2:6));
                        menu.Click+=delegate { ConversationMenu(menu,session); };
                        var line=Overlay(item,menu);
                        if (!selected) {
                            menu.Visibility=Visibility.Hidden;
                            line.MouseEnter+=delegate { menu.Visibility=Visibility.Visible;item.Padding=Gap(Compact?9:12,0,Compact?28:34); };
                            line.MouseLeave+=delegate { menu.Visibility=Visibility.Hidden;item.Padding=Gap(Compact?9:12,0,10); };
                        }
                        history.Children.Add(Space(line,0,0,0,1));
                    }
                }
                Adapt(delegate { history.Margin=Gap(Compact?10:14,0,Compact?10:14,8); });
                Put(bar,Scroll(history),0,2);
                var manage=NavButton("clients","客户端管理",Manage,false,null);
                var settings=NavButton("gear","设置",Settings,false,null);
                settings.ToolTip=ShortcutHint("设置",Shortcut.Settings);
                AutomationProperties.SetAcceleratorKey(settings,ShortcutLabel(Shortcut.Settings));
                bottom.Children.Add(manage);
                bottom.Children.Add(settings);
            }
            bottom.Children.Insert(0,Space(Rule(),5,0,5,6));
            Put(bar,Space(bottom,hidden?7:9,6,hidden?7:9,7),0,3);
            var bg=Box(SidebarColor,0,null,bar);
            bg.Background=PhotoVisible?Frost(bg,darkTheme?.64:.57):ChromeBrush(false);
            return bg;
        }

        Button NavButton(string icon, string text, Action click, bool primary,string shortcut)
        {
            string color=PhotoVisible?GlassSecondary:darkTheme?(shortcut==null?SideMuted:SideText):(primary?TextInk:Secondary);
            var caption=Row(Space(Icon(icon,16,color,1.75),0,0,8),Label(text,13.5,color,primary));
            UIElement main=caption;
            if (!String.IsNullOrEmpty(shortcut)) {
                var key=Box(null,6,null,Label(shortcut,11.5,PhotoVisible?GlassSecondary:Muted,true));
                key.VerticalAlignment=VerticalAlignment.Center;
                key.Padding=Inset(6,2);
                key.Measure(new Size(Double.PositiveInfinity,Double.PositiveInfinity));
                double keyWidth=key.DesiredSize.Width;
                Adapt(delegate { key.Visibility=keyWidth<=SideWidth-130?Visibility.Visible:Visibility.Collapsed; });
                main=Pair(caption,key);
            }
            var nav=Btn(main,click,32,0,null,10);
            nav.Padding=Gap(9,0,8);
            nav.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            AutomationProperties.SetName(nav,Translate(text));
            if (!String.IsNullOrEmpty(shortcut)) {
                nav.ToolTip=text+"  "+shortcut;
                AutomationProperties.SetAcceleratorKey(nav,shortcut);
            }
            return nav;
        }
    }
}
