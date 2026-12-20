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

namespace AgentHub
{
    internal partial class Desk
    {
        int clipboardSequence;
        FrameworkElement Chat()
        {
            var pane=Rows(46,-1,0);
            var display=RawLabel(SessionTitle(active),14,TextInk,true);
            var titleButton=Btn(Pair(display,Space(Icon("down",15,Muted),8)),null,36);
            AutomationProperties.SetName(titleButton,Translate("当前对话选项"));
            titleButton.Padding=Inset(6,0);
            titleButton.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            titleButton.Click+=delegate { ConversationMenu(titleButton,active); };
            var title=LeftOf(titleButton);
            var controls=Row();
            var tabToggle=ActionIcon("panelR",ShortcutHint(showGraph?"隐藏标签页":"显示标签页",Shortcut.Graph),ToggleGraph,33,19,Accent,showGraph?Tint:null);
            AutomationProperties.SetAcceleratorKey(tabToggle,ShortcutLabel(Shortcut.Graph));
            controls.Children.Add(tabToggle);
            var header=Pair(title,controls);
            Adapt(delegate { header.Margin=Gap(SlimChat?12:21,0,SlimChat?14:22); });
            var head=Box(null,0,darkTheme?StrongLine:BorderLine,header);
            FrostCard(head,darkTheme?.63:.52);
            if (PhotoVisible) head.CornerRadius=new CornerRadius(16,0,0,0);
            head.BorderThickness=Gap(0,0,0,1);
            Put(pane,DragRegion(head));

            transcript=null;
            if (active.Items.Count==0) {
                Put(pane,Starter(),0,1);
            } else {
                var items=Stack();
                items.MaxWidth=770;
                foreach (var turn in active.Items) items.Children.Add(TurnBlock(turn));
                Adapt(delegate { items.Margin=Gap(ChatMargin,Micro?10:Tight?12:Short?16:26,ChatMargin,Short?4:12); });
                transcript=Scroll(items);
                Put(pane,transcript,0,1);
            }
            Put(pane,Editor(),0,2);
            return pane;
        }

        FrameworkElement Starter()
        {
            var headline=CenterOf(Label("想让团队一起完成什么？",22,TextInk,true));
            var issue=active.Team.Select(member=>member.App).FirstOrDefault(client=>!client.Health.Install.Ready || client.Health.Link<0 || client.Health.Usable<0);
            string sub=issue==null?"发送后将调用当前分工中的客户端":issue.Name+" · "+Translate(HealthLabel(issue));
            var summary=CenterOf(Label(sub,13.5,issue==null?Muted:ProblemInk));
            var starters=Stack();
            string[] titles={"检查客户端","调整分工","选择工作文件夹"};
            string[] icons={"clients","graph","folder"};
            Action[] actions={Manage,delegate { Assign(0); },WorkspaceOptions};
            for (int index=0;index<titles.Length;index++) {
                var row=Pair(Prefix(Space(Icon(icons[index],17,Accent),0,0,10),Label(titles[index],13.5,Secondary)),Icon("next",16,Muted));
                var button=Btn(row,actions[index],41,0,Raised,14,BorderLine);
                if (PhotoVisible) {
                    button.Background=Frost(button,darkTheme?.62:.54);
                    button.BorderBrush=GlassEdge;
                }
                button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                button.Padding=Inset(14,0);
                AutomationProperties.SetName(button,Translate(titles[index]));
                starters.Children.Add(Space(button,0,0,0,8));
            }
            starters.MaxWidth=350;
            var intro=Stack(CenterOf(Logo("hub",46)),Space(headline,0,12),Space(summary,0,7));
            FrameworkElement heading=intro;
            if (PhotoVisible) {
                headline.Foreground=Paint(GlassText);
                summary.Foreground=Paint(GlassSecondary);
                if (darkTheme) {
                    headline.Effect=Shade(5,.68,1);
                    summary.Effect=Shade(4,.85,1);
                }
                var shade=Box();
                shade.Background=WelcomeShade();
                shade.MaxWidth=692;
                shade.Margin=Gap(-152,-78,-152,-118);
                shade.IsHitTestVisible=false;
                heading=Overlay(shade,intro);
            }
            var welcome=Stack(heading,Space(starters,0,23));
            welcome.VerticalAlignment=VerticalAlignment.Center;
            Adapt(delegate {
                headline.FontSize=SlimChat?21:26;
                welcome.Margin=Gap(ChatMargin,0,ChatMargin,Short?0:12);
            });
            return Scroll(welcome);
        }
        void CopyResult(string result)
        {
            if (closing || String.IsNullOrEmpty(result)) return;
            int request=++clipboardSequence;
            ClipboardWriter.Copy(Dispatcher,result,delegate { return !closing && request==clipboardSequence; },delegate(bool success) {
                if (closing || request!=clipboardSequence) return;
                Notice(success ? "已复制到剪贴板" : "无法访问剪贴板，请关闭占用剪贴板的程序后重试");
            });
        }
        void ShowStage(Stage stage)
        {
            var body=Stack();
            var badge=Row(Logo(stage.App.Kind,24),Space(RawLabel(stage.App.Name,14,TextInk,true),8),
                Space(Label(StateName(stage.State),13,StageInk(stage.State)),9));
            var meta=Pair(badge,Label(stage.Elapsed==0?"":stage.Elapsed+" ms",12.5,Muted));
            body.Children.Add(Space(meta,0,0,0,13));
            body.Children.Add(Space(Body(Message("模型  {0}    思考强度  {1}",Translate(stage.App.Model),EffortTitle(stage.App.Effort)),13,Muted,20),0,0,0,9));
            if (stage.WorkPath!="") {
                string access=stage.CwdConfirmed?Translate("目录一致")+" · "+Translate(stage.AccessNote):Translate(stage.AccessNote);
                body.Children.Add(Space(Pair(Label("工作目录",13,Secondary,true),Label(access,12.5,stage.CwdConfirmed?Passed:Secondary)),0,0,0,4));
                body.Children.Add(Space(Body(stage.WorkPath,12.5,Muted,19),0,0,0,11));
            }
            if (stage.VerifiedFiles.Count!=0 || stage.WorkFiles.Count!=0) {
                var original=active.Items.FirstOrDefault(turn=>turn.Steps.Contains(stage));
                string identity=original==null?"":original.FolderId;
                body.Children.Add(Label(stage.VerifiedFiles.Count==0?"目录内文件变化":"已核实的写入文件",13,Secondary,true));
                foreach (var name in stage.VerifiedFiles)
                    body.Children.Add(FileRecordButton(stage.WorkPath,identity,name,stage));
                var other=stage.WorkFiles.Except(stage.VerifiedFiles,StringComparer.OrdinalIgnoreCase).ToArray();
                if (other.Length>0 && stage.VerifiedFiles.Count>0) body.Children.Add(Label("另有其他文件变化",13,Secondary,true));
                foreach(var name in other) body.Children.Add(FileRecordButton(stage.WorkPath,identity,name,stage));
                body.Children.Add(Box(null,0,null,new Border { Height=9 }));
            }
            if (stage.FileNote!="") body.Children.Add(Space(Body(stage.FileNote,12.5,Muted,19),0,0,0,9));
            if (stage.Activity.Count!=0) body.Children.Add(Space(ActivityBlock(stage,true),0,0,0,12));
            if (stage.Assignment!="") {
                body.Children.Add(Label("分配的任务",13,Secondary,true));
                body.Children.Add(Space(SelectableText(stage.Assignment,14,Secondary,22),0,4,0,13));
            }
            if (stage.Fault!="") body.Children.Add(Space(SelectableText(stage.Attention.HasValue?stage.Fault:Translate(stage.Fault),14,ProblemInk,22),0,0,0,12));
            if (stage.Output!="") {
                body.Children.Add(Label("客户端回复",13,Secondary,true));
                body.Children.Add(Space(SelectableText(stage.Output,14,TextInk,23),0,4));
            }
            if (stage.State==StageState.Working || stage.State==StageState.Waiting)
                body.Children.Add(Body("客户端回复会在这一步完成后显示。",14,Muted,22));
            var actions=Row();
            if (stage.Output!="") actions.Children.Add(Space(Press("复制回复",delegate { CopyResult(stage.Output); },false,"copy"),0,0,9));
            actions.Children.Add(Press("关闭",CloseOverlay,true));
            Dialog(Message("{0}记录",Translate(stage.Action)),body,RightOf(actions),598);
            visibleStage=stage;
        }
        static string ReplyPreview(string answer)
        {
            if (String.IsNullOrEmpty(answer)) return "";
            bool fenced=answer.Contains("```") || answer.Contains("~~~");
            if (!fenced && answer.Length<1400) return answer;
            var summary=new List<string>();
            string marker=null;
            int lines=0,chars=0,sourceLines=0;
            using (var reader=new System.IO.StringReader(answer)) {
                string raw;
                while ((raw=reader.ReadLine())!=null) {
                    string line=raw.Trim();
                    if (marker!=null) {
                        if (line.StartsWith(marker,StringComparison.Ordinal) && line.Trim(marker[0]).Length==0) marker=null;
                        else { lines++;chars+=raw.Length; }
                        continue;
                    }
                    if (line.StartsWith("```",StringComparison.Ordinal) || line.StartsWith("~~~",StringComparison.Ordinal)) {
                        marker=line.Substring(0,line.TakeWhile(c=>c==line[0]).Count());
                        continue;
                    }
                    if (line.Length==0 || line.StartsWith("#",StringComparison.Ordinal) || line=="---") continue;
                    if (!fenced && System.Text.RegularExpressions.Regex.IsMatch(line,
                        @"^(?:import |from \S+ import |(?:async )?def |self\.|class |using \w+.*;|(?:public|private|const|let|function|var) |#include )")) {
                        sourceLines++;continue;
                    }
                    if (summary.Count<3 && sourceLines==0) summary.Add(line.TrimStart('-',' ').Replace("**",""));
                }
            }
            if (lines<12 && chars<720 && sourceLines<6) return answer;
            string shortText=String.Join("\n",summary).Trim();
            return shortText==""?"较长的代码已折叠。":LimitText(shortText,280);
        }
        static TextBox AnswerBody(string answer)
        {
            return SelectableText(LimitText(answer,10000),14.5,TextInk,24);
        }
        FrameworkElement TurnBlock(Turn turn)
        {
            var content=Stack();
            var prompt=Stack();
            if (turn.Prompt!="") prompt.Children.Add(SelectableText(LimitText(turn.Prompt,3200),14,TextInk,22));
            if (turn.File!=null) {
                var files=new WrapPanel { MaxWidth=510 };
                foreach (var file in turn.Files) files.Children.Add(Space(FileChip(file,false),0,5,5));
                prompt.Children.Add(files);
            }
            var user=RightOf(Box(Bubble,20,null,prompt));
            if (PhotoVisible) {
                user.BorderThickness=Gap(1);
                FrostCard(user,darkTheme?.59:.53);
            }
            user.MaxWidth=540;
            user.Padding=Gap(15,9,15,11);
            content.Children.Add(user);
            var author=Row(Logo("hub",22),Space(Label("agentHub",14,TextInk,true),8),Space(Label(turn.Time,12,Muted),9,1));
            string preview=ReplyPreview(turn.Answer);
            bool folded=preview!=turn.Answer;
            var copy=ActionIcon("copy",folded?"复制摘要":"复制本轮回复",delegate { CopyResult(preview); },27,15,Muted);
            copy.Visibility=turn.Answer==""?Visibility.Collapsed:Visibility.Visible;
            var top=Pair(author,copy);
            var response=content;
            if (PhotoVisible) {
                response=Stack();
                var panel=Box(null,19,BorderLine,response);
                panel.Padding=Gap(15,12,15,13);
                FrostCard(panel,darkTheme?.68:.64);
                content.Children.Add(Space(panel,0,12));
            }
            response.Children.Add(top);
            var plan=PlanCard(turn);
            response.Children.Add(plan);
            if (turn.WorkPath!="" && (turn.Directory!="" || turn.TemporaryOutput)) response.Children.Add(Space(FolderRecord(turn),0,5));
            if (turn.State==StageState.Finished) {
                response.Children.Add(Space(AnswerBody(preview),0,10));
                if ((folded || turn.Answer.Length>10000) && turn.Steps.Count>0) {
                    var more=Row(Press("查看完整结果",delegate { ShowStage(turn.Steps.Last()); },false,null,30));
                    if (folded && !turn.Writable)
                        more.Children.Add(Space(Press("重新编辑",delegate { RestoreTask(turn); },false,"reload",30),8));
                    response.Children.Add(Space(LeftOf(more),0,8));
                }
            } else if (turn.Fault!="") {
                response.Children.Add(Space(SelectableText(turn.State==StageState.NeedsInput?turn.Fault:Translate(turn.Fault),13.5,turn.State==StageState.Failed?ProblemInk:Muted,22),0,9));
                bool permission=turn.Steps.Any(step=>step.Attention==AlertKind.Permission);
                string title=permission?"更换工作文件夹":turn.State!=StageState.NeedsInput?"重新编辑":"补充回答";
                var restore=Press(title,delegate {
                    bool mayRestore=active.Run==null && active.Draft=="" && active.File==null;
                    RestoreTask(turn);
                    if (mayRestore && permission) WorkspaceOptions();
                },false,permission?"shield":"reload",30);
                var actions=Row(restore);
                if (permission) actions.Children.Add(Space(Press("重新编辑",delegate { RestoreTask(turn); },false,"reload",30),8));
                else if (turn.State==StageState.Failed) actions.Children.Add(Space(Press("客户端管理",Manage,false,"clients",30),8));
                response.Children.Add(Space(actions,0,9));
            } else {
                var current=turn.Steps.Where(item=>item.State==StageState.Working).ToList();
                string progress=current.Count==0?"正在准备工作目录并核对客户端…":
                    Message("{0} 正在{1}…",String.Join(languageColumn==1 || languageColumn==3?", ":"、",current.Select(step=>step.App.Name)),Translate(current[0].Action));
                response.Children.Add(Space(Body(progress,13.5,Muted,21),0,10));
            }
            Adapt(delegate {
                user.Margin=Gap(SmallChat?9:SlimChat?16:56);
                top.Margin=Gap(0,PhotoVisible?0:Tight?13:21);
                plan.Margin=Gap(0,Tight?8:13);
                content.Margin=Gap(0,0,0,Short?12:24);
            });
            return content;
        }
        Border RoleBadge(int index,bool icon=true)
        {
            return Badge(RoleTitle(index),roleColors[index],roleFills[index],icon?roleIcons[index]:null);
        }
        FrameworkElement FileChip(Attachment file,bool removable)
        {
            bool sheet=file.Name.EndsWith(".xlsx",StringComparison.OrdinalIgnoreCase)||file.Name.EndsWith(".csv",StringComparison.OrdinalIgnoreCase);
            var name=RawLabel(file.Name,13,TextInk,true);
            var size=Label(file.Size,11.5,Muted);
            var icon=sheet?Logo("sheet",21):(FrameworkElement)Icon("file",18,Accent);
            var tile=Columns(0,-1,0,0);
            Put(tile,Space(icon,0,0,7));
            Put(tile,name,1);
            Put(tile,Space(size,7),2);
            if (removable) {
                var owner=active;
                var remove=ActionIcon("close","移除附件",delegate {
                    if (active!=owner || !owner.Files.Contains(file)) return;
                    owner.SetFiles(owner.Files.Where(item=>item!=file));
                    AttachmentsChanged();
                },23,15);
                AutomationProperties.SetHelpText(remove,file.Name);
                Put(tile,Space(remove,5),3);
            }
            var chip=Box(Raised,12,BorderLine,tile);
            if (!String.IsNullOrEmpty(file.Location)) {
                name.Cursor=icon.Cursor=Cursors.Hand;
                MouseButtonEventHandler open=delegate(object sender,MouseButtonEventArgs args) {
                    args.Handled=true;
                    if (String.IsNullOrEmpty(active.Directory)) { OpenAttachmentPreview(file);return; }
                    var book=CurrentFolder();
                    if (book==null) { OpenAttachmentPreview(file);return; }
                    string relative;
                    if (BoundFolder.CheckFile(file.Location,book.Root,out relative)) OpenDocument(book,relative);
                    else OpenAttachmentPreview(file);
                };
                name.MouseLeftButtonUp+=open;icon.MouseLeftButtonUp+=open;
            }
            chip.Padding=Gap(9,5,removable?5:10,5);
            chip.MaxWidth=removable?244:228;
            chip.ToolTip=String.IsNullOrEmpty(file.Location)?file.Name+" · "+Translate("仅保留了文件名，发送前请重新添加"):file.Location;
            AutomationProperties.SetName(chip,file.Name+"  "+size.Text);
            return chip;
        }

        FrameworkElement StatusMark(StageState state)
        {
            if (state==StageState.Failed || state==StageState.NeedsInput) return Icon("info",16,ProblemInk);
            if (state==StageState.Finished) return Icon("check",16,Secondary,2.3);
            if (state==StageState.Working) {
                var icon=Icon("progress",16,Accent,2.2);
                if (!reducedMotion) {
                    icon.RenderTransformOrigin=new Point(.5,.5);
                    var spin=new RotateTransform();
                    icon.RenderTransform=spin;
                    spin.BeginAnimation(RotateTransform.AngleProperty,new DoubleAnimation(0,360,TimeSpan.FromSeconds(1.9)) { RepeatBehavior=RepeatBehavior.Forever });
                }
                return icon;
            }
            return Icon(state==StageState.Waiting?"clock":"minus",16,Muted);
        }
        FrameworkElement PlanCard(Turn turn)
        {
            int count=turn.Steps.Count(step=>step.State==StageState.Finished);
            var summary=Row(Space(Icon("list",17,Accent),0,0,7),Label("协作进度",13.5,TextInk,true),Space(Label(count+" / "+turn.Steps.Count,12.5,Muted),8));
            var show=Btn(Row(summary,Space(Icon(turn.Expanded?"down":"next",14,Muted),6)),delegate {
                turn.Expanded=!turn.Expanded;SaveSoon();
                double offset=transcript.VerticalOffset;Redraw();transcript.ScrollToVerticalOffset(offset);
            },30,0,null,6,null,turn.Expanded?"收起步骤":"展开步骤");
            FrameworkElement status=turn.Running?(FrameworkElement)Btn(Label("停止",13,LinkText,true),StopRun,27,46,null,8,null,"停止本轮任务"):
                Label(StateName(turn.State),12.5,StageInk(turn.State));
            var heading=Pair(LeftOf(show),status);
            var card=Stack(Space(heading,14,4,14,4));
            if (turn.Expanded) {
                card.Children.Add(Rule());
                var steps=Stack();
                foreach (var step in turn.Steps) {
                    var stage=step;
                    var state=Row(Space(StatusMark(step.State),0,0,5),Label(StateName(step.State),12,StageInk(step.State)));
                    var row=Columns(-1,60,0);
                    Put(row,Prefix(Space(Logo(step.App.Kind,19),0,0,8),RawLabel(step.App.Name,13,TextInk,true)));
                    Put(row,Label(step.Action,12.5,Secondary),1);
                    Put(row,state,2);
                    var view=Btn(row,delegate { ShowStage(stage); },34,0,step.State==StageState.Working?Tint:null,11,null,Message("查看 {0} 的{1}记录",step.App.Name,Translate(step.Action)));
                    view.Padding=Inset(9,0);
                    view.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                    steps.Children.Add(view);
                    if (stage.Activity.Count>0) steps.Children.Add(Space(ActivityBlock(stage,false),8,0,8,3));
                }
                card.Children.Add(Space(steps,5,5,6,5));
            }
            var plan=Box(Surface,17,BorderLine,card);
            if (PhotoVisible) {
                plan.Background=Paint(darkTheme?"#3E0C101A":"#52FFFFFF");
                plan.BorderBrush=GlassEdge;
            }
            return plan;
        }
        FrameworkElement Editor()
        {
            input=new TextBox { AcceptsReturn=true, TextWrapping=TextWrapping.Wrap, Text=active.Draft, FontFamily=Font, FontSize=14,
                Foreground=Paint(TextInk), HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled, VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                MinHeight=Micro?40:Short?44:51,MaxHeight=Short?74:132, Padding=new Thickness(0),MaxLength=20000 };
            TextBlock.SetLineHeight(input,24);
            AutomationProperties.SetName(input,Translate("任务输入框"));
            var placeholder=TopOf(Label("输入任务，或 @ 指定客户端…",13.5,PhotoVisible?GlassSecondary:InputHint));
            placeholder.IsHitTestVisible=false;
            placeholder.Margin=Gap(1,2);
            placeholder.Visibility=active.Draft.Length==0?Visibility.Visible:Visibility.Collapsed;
            var edit=input;
            edit.TextChanged+=delegate {
                if (edit!=input) return;
                active.Draft=edit.Text;SaveSoon();
                placeholder.Visibility=edit.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
            };
            edit.PreviewKeyDown+=delegate(object sender,KeyEventArgs args) {
                if (args.Key==Key.Return && ((enterSends && Keyboard.Modifiers==ModifierKeys.None) ||
                    Keyboard.Modifiers==ModifierKeys.Control)) { args.Handled=true;Submit(); }
            };
            bool running=active.Run!=null;
            var attach=ActionIcon("plus","添加附件",ChooseFile,28,19,darkTheme?TextInk:Secondary);
            var mention=ActionIcon("at","指定客户端",null,28,17,InputTool);
            mention.Click+=delegate { Mentions(mention); };
            var selection=Btn(Row(Space(Icon("spark",15,ModeText,1.9),0,0,5), Label(active.Manual?"自定义分工":"默认分工",12.5,TextInk,true),
                Space(Icon("down",13,Secondary,2),5)),delegate { Assign(0); },28,0,null,14,null,"调整客户端分工");
            selection.Padding=Inset(6,0);
            var stop=Box(OnAccent,2);stop.Height=stop.Width=11;
            var send=running?Btn(stop,StopRun,30,30,Accent,15,null,"停止任务"):
                Btn(Icon("up",17,OnAccent,2.3),Submit,30,30,Accent,15,null,enterSends?"发送  Enter":"发送  Ctrl+Enter");
            var voiceButton=Btn(Icon("mic",18,darkTheme?TextInk:Secondary,1.7),StartVoice,30,30,null,15,null,"开始听写");
            voiceButton.ToolTip=Translate("开始听写")+" · "+VoiceLanguageName();
            voiceButton.IsEnabled=!running;
            voiceButton.Margin=Gap(4,0,6);
            Action refreshSend=delegate {
                bool empty=!running && String.IsNullOrWhiteSpace(edit.Text) && active.File==null;
                send.Background=Paint(empty?EmptySend:Accent);
            };
            refreshSend();
            edit.TextChanged+=delegate { refreshSend(); };
            var tools=Pair(Row(attach,Space(mention,2)),Row(selection,voiceButton,send));
            edit.PreviewTextInput+=delegate(object sender,TextCompositionEventArgs args) {
                if (args.Text=="@") {
                    Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(delegate {
                        if (input==edit && edit.IsKeyboardFocused && menuLayer==null) Mentions(mention);
                    }));
                }
            };
            var elements=Stack();
            elements.Children.Add(AttachmentTray(refreshSend));
            var editorField=Overlay(placeholder,input);
            elements.Children.Add(editorField);
            elements.Children.Add(tools);
            var composer=Box(Composer,20,InputLine,elements);
            FrostCard(composer,darkTheme?.65:.59);
            EnableFilePaste(edit,composer);
            AutomationProperties.SetHelpText(edit,Translate("按 Ctrl+V 粘贴文件，或将文件拖入输入框。"));
            attach.ToolTip=Translate("按 Ctrl+V 粘贴文件，或将文件拖入输入框。");
            edit.GotKeyboardFocus+=delegate { composer.BorderBrush=Paint(HoverLine); };
            edit.LostKeyboardFocus+=delegate { composer.BorderBrush=PhotoVisible?GlassEdge:Paint(InputLine); };
            normalComposer=composer;
            voiceComposer=Box(darkTheme?"#2B2B2E":"#F5F5F6",21,darkTheme?null:BorderLine);
            DisplayVoiceBar();
            var area=Stack(Overlay(composer,voiceComposer),Space(WorkspaceButton(),2,PhotoVisible?6:3,2));
            Adapt(delegate {
                edit.MinHeight=Micro?40:Short?44:51;
                edit.MaxHeight=Short?74:132;
                editorField.Margin=Gap(4,0,2,Short?5:10);
                composer.Padding=Gap(9,Short?12:14,9,9);
                area.Margin=Gap(ChatMargin,Micro?6:12,ChatMargin,Micro?10:Short?16:25);
            });
            area.MaxWidth=770;
            return area;
        }
    }
}
