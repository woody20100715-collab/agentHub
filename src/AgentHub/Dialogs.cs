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
        Grid menuLayer;
        IInputElement focusBefore;
        void CloseOverlay()
        {
            shortcutEditor=null;
            CancelProof();
            if (accessView!=null) CancelFolderCheck();
            CancelModels();
            detailActivity=null;visibleStage=null;
            bool fromManager=clientPanel!=null;
            clientPanel=null;typeChooser=null;accessPanel=null;
            if ((fromManager || needsRefresh) && !closing) {
                needsRefresh=false;
                RefreshActivity(active);
            }
            modalLayer.Children.Clear();
            modalLayer.Visibility=Visibility.Collapsed;
            front.IsEnabled=true;
            if (menuLayer!=null) {
                surface.Children.Remove(menuLayer);menuLayer=null;
            }
            if (focusBefore!=null) {
                Keyboard.Focus(focusBefore);focusBefore=null;
            }
            if (waitingForWallpaper && !closing) Dispatcher.BeginInvoke(DispatcherPriority.Background,
                new Action(delegate { if (waitingForWallpaper) RefreshWallpaper(); }));
        }

        void Dialog(string title,UIElement body, FrameworkElement footer=null, double width=488, TextBox initial=null,bool rawTitle=false)
        {
            if (toast!=null && toast.IsHitTestVisible) ClearNotice();
            if (dictation!=null) CancelVoice();
            CloseOverlay();
            focusBefore=Keyboard.FocusedElement;
            modalLayer.Visibility=Visibility.Visible;
            front.IsEnabled=false;
            var backdrop=Box("#66000000");
            backdrop.MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs args) { args.Handled=true; LeaveModels(); };
            modalLayer.Children.Add(backdrop);
            var close=ActionIcon("close","关闭",LeaveModels,31,20);
            var header=Pair(RawLabel(rawTitle?title:Translate(title),19,TextInk,true),close);
            var content=Rows(0,-1,0);
            Put(content,Space(header,24,18,18,16));
            var middle=Scroll(Space((FrameworkElement)body,24,0,24,2));
            middle.MaxHeight=Math.Max(264,WindowHeight-195);
            Put(content,middle,0,1);
            if (footer!=null) Put(content,Space(footer,24,18,24,23),0,2);
            else Put(content,Space(Box(),0,0,0,21),0,2);
            var card=CenterOf(Box(Raised,23,BorderLine,content));
            card.Width=width; card.MaxHeight=WindowHeight-60;
            card.VerticalAlignment=VerticalAlignment.Center;
            card.Effect=Shade(30,.17,6);
            KeyboardNavigation.SetTabNavigation(card,KeyboardNavigationMode.Cycle);
            modalLayer.Children.Add(card);
            if (initial==null) {
                card.Focusable=true;card.FocusVisualStyle=null;card.Focus();
            } else {
                initial.Focus();initial.SelectAll();
            }
        }
        void Pop(FrameworkElement anchor,FrameworkElement choices,double width=184,bool above=false,bool alignEnd=false)
        {
            CloseOverlay(); focusBefore=Keyboard.FocusedElement;
            var curtain=Box();
            curtain.MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs args) { args.Handled=true; CloseOverlay(); };
            curtain.MouseRightButtonDown+=delegate { CloseOverlay(); };
            var frame=TopOf(LeftOf(Box(Raised,15,BorderLine,choices)));
            frame.Padding=new Thickness(5);
            frame.Width=width;
            frame.Effect=Shade(23,.16,5);
            frame.MaxHeight=Math.Min(388,WindowHeight-30);
            frame.Measure(new Size(width,frame.MaxHeight));
            var origin=anchor.TranslatePoint(new Point(0,0),surface);
            double x=Math.Min(WindowWidth-width-14,Math.Max(12,alignEnd?origin.X+anchor.ActualWidth-width:origin.X));
            double y=origin.Y+anchor.ActualHeight+6;
            if (above || y+frame.DesiredSize.Height>WindowHeight-14) y=Math.Max(12,origin.Y-frame.DesiredSize.Height-6);
            frame.Margin=Gap(x,y);
            menuLayer=Overlay(curtain,frame);
            surface.Children.Add(menuLayer);
            KeyboardNavigation.SetTabNavigation(frame,KeyboardNavigationMode.Cycle);
            frame.Focusable=true;frame.FocusVisualStyle=null;frame.Focus();
        }
        Button MenuLine(string label,FrameworkElement icon,Action perform,string color=TextInk,string shortcut=null)
        {
            var content=Prefix(Space(icon,0,0,10),Label(label,14,color));
            if (!String.IsNullOrEmpty(shortcut)) content=Pair(content,Space(Label(shortcut,12,Muted),14));
            var entry=Btn(content,delegate { CloseOverlay(); perform(); },36);
            entry.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            entry.Padding=Inset(11,0);
            AutomationProperties.SetName(entry,Translate(label));
            if (!String.IsNullOrEmpty(shortcut)) AutomationProperties.SetAcceleratorKey(entry,shortcut);
            return entry;
        }
        void ConversationMenu(FrameworkElement anchor,Session session)
        {
            bool hasContent=HasArchiveContent(session);
            Pop(anchor,Stack(
                MenuLine("重命名",Icon("pen",16),delegate { Rename(session); }),
                hasContent?MenuLine("导出对话",Icon("outbox",16),delegate { ExportChats(session); }):null,
                hasContent?MenuLine("归档",Icon("archive",16),delegate { ArchiveChat(session); }):null,
                MenuLine("删除对话",Icon("trash",16,TextInk),delegate { DeleteDialog(session); },TextInk)
            ),158);
        }
        void Rename(Session session)
        {
            var name=new TextBox { Text=SessionTitle(session),MaxLength=50 };
            Action save=delegate {
                if (name.Text.Trim().Length==0) { Notice("请输入对话名称");return; }
                if (name.Text.Trim()!=SessionTitle(session)) session.Name=name.Text.Trim();
                SaveSoon();
                Redraw();
            };
            name.KeyDown+=delegate(object sender, KeyEventArgs args) { if (args.Key==Key.Enter) { args.Handled=true;save(); } };
            Dialog("重命名对话",Field(name,"对话名称"),RightOf(Row(Press("取消",CloseOverlay),Space(Press("保存",save,true),9))),416,name);
        }
        void DeleteDialog(Session session,Action afterDelete=null)
        {
            if (session.Tabs.Dirty) { Notice("请先保存或放弃当前编辑");return; }
            if (session.Run!=null) { Notice("请先停止这个对话的任务");return; }
            Action delete=delegate {
                CloseOverlay();
                sessions.Remove(session);
                if (lastImported==session) lastImported=null;
                EnsureActiveChat();
                SaveSoon();
                if (afterDelete==null) Redraw();
                else afterDelete();
            };
            var remove=Press("删除",delete,true);remove.Background=Paint(TextInk);
            string title=session.Archived?ArchiveTitle(session):SessionTitle(session);
            Dialog("删除对话",Body(Message("确定删除「{0}」及其本地对话记录吗？删除后无法恢复。",title),14.5,Secondary),RightOf(Row(Press("取消",CloseOverlay),Space(remove,10))),420);
        }
        void Mentions(FrameworkElement anchor)
        {
            int caret=input.CaretIndex;
            var list=Stack();
            list.Children.Add(Space(Label("指定客户端",12,Muted),10,7,0,6));
            foreach (var client in active.Team.Select(member=>member.App)) {
                list.Children.Add(MenuLine(client.Name+" · "+RoleTitle(ContactRole(client)),Logo(client.Kind,21),delegate {
                    int at=Math.Min(caret,input.Text.Length);
                    string token=(at>0 && input.Text[at-1]=='@'?"":"@")+client.Name+" ";
                    input.Text=input.Text.Insert(at,token);
                    input.Focus();input.CaretIndex=Math.Min(at+token.Length,input.Text.Length);
                }));
            }
            list.Children.Add(MenuLine("调整分工",Icon("clients",16),delegate { Assign(0); }));
            Pop(anchor,Scroll(list),241,true);
        }

        void Search()
        {
            var query=new TextBox { MaxLength=80 };
            var list=Stack();
            var control=Scroll(list);
            control.Height=Math.Min(330,WindowHeight-255);
            Session top=null;
            Action update=delegate {
                list.Children.Clear(); top=null;
                string phrase=query.Text.Trim();
                foreach (var session in VisibleChats.Where(candidate=>MatchesChat(candidate,phrase))) {
                    if (top==null) top=session;
                    var main=Prefix(Space(Icon("chat",17,session==active?Accent:Muted),0,0,10),
                        Pair(RawLabel(SessionTitle(session),14,TextInk),Label(session.Group,12,Muted)));
                    var item=Btn(main,delegate { Pick(session); },42,0,session==active?Tint:null);
                    item.Padding=Inset(11,0);
                    item.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                    list.Children.Add(item);
                }
                if (top==null) list.Children.Add(Space(CenterOf(Label("没有匹配的对话",14,Muted)),0,44));
                control.ScrollToTop();
            };
            update();
            query.TextChanged+=delegate { update(); };
            query.KeyDown+=delegate(object sender, KeyEventArgs args) {
                if (args.Key==Key.Enter && top!=null) { args.Handled=true; Pick(top); }
            };
            Dialog("搜索对话",Stack(Field(query,"搜索对话标题或任务内容","search"),Space(control,0,12)),null,490,query);
        }

        FrameworkElement ClientRow(Client client,FrameworkElement controls,Action action,string hint,bool selected=false)
        {
            var legend=Stack(RawLabel(client.Name,15,TextInk,true),Space(Label(ClientCaption(client),12.5,Muted),0,2));
            legend.VerticalAlignment=VerticalAlignment.Center;
            var heading=Prefix(Space(Logo(client.Kind,31),0,0,12),legend);
            var content=Pair(heading,Space(controls,12));
            var choice=Btn(content,action,61,0,selected?Subtle:Raised,11,selected?StrongLine:BorderLine);
            choice.Padding=Inset(14,0);
            choice.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            AutomationProperties.SetName(choice,hint);
            return Space(choice,0,0,0,8);
        }
        void Assign(int selected)
        {
            if (TeamLocked()) return;
            var tabs=Columns(-1,-1,-1);
            for (int index=0;index<roles.Length;index++) {
                int role=index;
                bool marked=role==selected;
                var count=CenterOf(Badge(RoleCount(role).ToString(),marked?roleColors[role]:Muted,marked?roleFills[role]:SelectedFill));
                count.Padding=Inset(6,1);
                var choice=Btn(Row(Space(Icon(roleIcons[role],17,marked?roleColors[role]:Secondary),0,0,6),
                    Label(RoleTitle(role),14,marked?roleColors[role]:Secondary,true),Space(count,7)),delegate { Assign(role); },36,0,
                    marked?Raised:null,8,marked?BorderLine:null);
                AutomationProperties.SetName(choice,RoleTitle(role));
                if (marked) choice.Effect=Shade(5,.06,1);
                Put(tabs,choice,role);
            }
            var switcher=Box(Tint,11,null,tabs);
            switcher.Padding=new Thickness(4);
            var list=Stack();
            var people=active.Team.Where(member=>member.Role==selected).ToArray();
            foreach (var person in people) {
                var remove=ActionIcon("minus",Message("移除 {0}",person.App.Name),delegate {
                    Exclude(person); Redraw(); Assign(selected);
                },31,16,Secondary,Tint);
                remove.IsEnabled=people.Length>minimum[selected];
                if (!remove.IsEnabled) {
                    remove.ToolTip=Message("至少保留一名{0}",RoleTitle(selected));
                    ToolTipService.SetShowOnDisabled(remove,true);
                }
                var change=Row(Label("更换",13,TextInk,true),Space(Icon("swap",15,TextInk),6));
                var current=ClientRow(person.Resolve(),change,delegate { ChooseReplacement(person); },Message("更换 {0}",person.App.Name),true);
                var tune=ActionIcon("sliders",Message("设置 {0} 的模型与思考强度",person.App.Name),
                    delegate { EditAssigned(person,delegate { Assign(selected); }); },31,17,Secondary,Tint);
                list.Children.Add(Pair(current,Space(Row(tune,Space(remove,5)),8,0,0,8)));
            }
            if (people.Length==0) {
                var empty=Box(Tint,10,null,Row(Space(Icon("shield",18,roleColors[2]),0,0,9),Label("未添加监督者，执行完成后直接返回结果。",13.5,Secondary)));
                empty.Padding=Inset(14,16);
                list.Children.Add(Space(empty,0,0,0,8));
            }
            var free=AvailableFirst(clients.Where(client=>ContactRole(client)<0)).ToList();
            var countHeader=Label("未分配的客户端",13.5,Secondary,true);
            list.Children.Add(Space(countHeader,0,11,0,10));
            foreach (var client in free) {
                var add=Row(Space(Icon("plus",16,TextInk,2),0,0,4),Label("添加",13,TextInk,true));
                if (client.Health.Install.Ready)
                    list.Children.Add(ClientRow(client,add,delegate {
                        EditRole(new Member(selected,client),delegate(Member person) {
                            UpdateTeam(active.Team.Concat(new[]{person}));Redraw();Assign(selected);
                        },delegate { Assign(selected); });
                    },
                        Message("添加 {0} 为{1}",client.Name,RoleTitle(selected))));
                else list.Children.Add(ClientRow(client,Label("查看",13,LinkText,true),delegate { ClientDetails(client); },Message("查看 {0}",client.Name)));
            }
            if (free.Count==0) list.Children.Add(Space(Label("所有客户端均已分配，可新增客户端或移除已有成员。",13,Muted),0,0,0,6));
            var restore=Btn(Row(Space(Icon("reload",15,Secondary),0,0,7),Label("恢复默认分工",13.5,Secondary)),delegate {
                UpdateTeam(Defaults(),false);
                Redraw();Notice("已恢复一名决策者和一名执行者");
            },34);
            restore.Padding=Inset(8,0);
            AutomationProperties.SetName(restore,"恢复默认分工");
            var bottom=Pair(LeftOf(restore),Press("新增客户端",delegate { EditClient(null,selected); },true,"plus"));
            var description=Pair(Label(roleHelp[selected],13.5,Secondary),Badge(minimum[selected]==1?"至少 1 名":"可选",roleColors[selected],roleFills[selected]));
            Dialog("调整分工",Stack(switcher,Space(description,1,15,0,13),list),bottom,488);
        }
        void ChooseReplacement(Member current)
        {
            if (TeamLocked()) return;
            var list=Stack();
            list.Children.Add(Space(Body(Message("选择一个客户端接替 {0}。选择已有其他角色的客户端时，两者将互换分工。",current.App.Name),14,Secondary,23),0,0,0,16));
            foreach (var client in AvailableFirst(clients.Where(candidate=>ContactRole(candidate)!=current.Role && candidate.Health.Install.Ready))) {
                int previous=ContactRole(client);
                FrameworkElement tag=previous<0?(FrameworkElement)Label("未分配",12.5,Muted):RoleBadge(previous);
                var legend=Row(tag,Space(Icon(previous<0?"next":"swap",16,Muted),13));
                list.Children.Add(ClientRow(client,legend,delegate {
                    var previousMember=active.Team.FirstOrDefault(item=>item.App==client);
                    var candidate=previousMember==null?new Member(current.Role,client):previousMember.CopyTo(current.Role);
                    EditRole(candidate,delegate(Member chosen) {
                        UpdateTeam(active.Team.Select(item=>item==current?chosen:item==previousMember?current.CopyTo(item.Role):item));
                        Redraw();Notice(Message("已将 {0} 设为{1}",client.Name,RoleTitle(current.Role)));
                    },delegate { ChooseReplacement(current); });
                },Message("改用 {0}",client.Name)));
            }
            var sources=active.Team.Where(member=>member!=current && member.App.Health.Install.Ready &&
                member.App.Health.Usable>=0 && member.App.Health.Link>=0).Select(member=>member.App).ToList();
            if (sources.Count!=0) {
                list.Children.Add(Space(Label("使用已有客户端的新会话",13.5,Secondary,true),0,10,0,7));
                list.Children.Add(Space(Body("将新建独立配置，沿用所选客户端的账号、模型和额度。",12.5,Muted,20),0,0,0,10));
                foreach (var source in sources) {
                    var separate=Row(Label("新建并使用",13,TextInk,true),Space(Icon("plus",15,TextInk),6));
                    list.Children.Add(ClientRow(source,separate,delegate { DuplicateForRole(current,source); },
                        Message("使用 {0} 的新会话作为{1}",source.Name,RoleTitle(current.Role))));
                }
            }
            var absent=clients.Where(candidate=>ContactRole(candidate)!=current.Role && !candidate.Health.Install.Ready).ToArray();
            if (absent.Length>0) {
                list.Children.Add(Space(Label("尚未就绪",13,Muted,true),0,12,0,8));
                foreach (var client in absent) {
                    list.Children.Add(ClientRow(client,Label("查看",13,LinkText,true),delegate { ClientDetails(client); },Message("查看 {0}",client.Name)));
                }
            }
            Dialog(Message("更换 {0}",RoleTitle(current.Role)),list,RightOf(Press("返回分工",delegate { Assign(current.Role); })),495);
        }


        void Settings()
        {
            OpenPreferences("常规");
        }
        bool ValidateMentions(string value)
        {
            string remaining=value;
            foreach (var client in clients.OrderByDescending(item=>item.Name.Length)) {
                var regex=new System.Text.RegularExpressions.Regex(@"(?<![\w@])@"+System.Text.RegularExpressions.Regex.Escape(client.Name)+@"(?![a-zA-Z0-9_])",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (ContactRole(client)<0 && regex.IsMatch(remaining)) {
                    Notice(Message("{0} 尚未分配，请先选择它的角色",client.Name));AddClients();return false;
                }
                remaining=regex.Replace(remaining," ");
            }
            return true;
        }
        void ShowUnavailable(Client[] unavailable)
        {
            var body=Stack(Body("上次检查发现以下成员无法接收任务，消息仍保留在输入框。",14,Secondary,23));
            foreach (var client in unavailable) {
                var info=client.Health;
                string cause=info.Link==-1?info.LinkNote:info.AnswerNote;
                body.Children.Add(Space(Body(client.Name+" · "+OptionsLabel(client)+" · "+Translate(cause),13.5,ProblemInk,22),0,12));
            }
            var retry=Press("仍要重试",delegate {
                CloseOverlay();
                if (ValidateWorkspace()) StartTurn(active.Draft.Trim());
            });
            var foot=Pair(LeftOf(retry),Row(Press("调整分工",delegate { Assign(active.Team.First(person=>person.App.Id==unavailable[0].Id).Role); }),Space(Press("客户端管理",Manage,true),8)));
            Dialog("有客户端需要处理",body,foot,530);
        }
        string GuideFile()
        {
            return new [] { "README.zh-CN.md","README.md","README.ja.md","README.ko.md","README.zh-TW.md" }[languageColumn];
        }
        void ReadGuide(string name)
        {
            try {
                var root=System.IO.Path.GetDirectoryName(typeof(Desk).Assembly.Location);
                var document=System.IO.Path.Combine(root,name);
                if (!System.IO.File.Exists(document)) {
                    var source=System.IO.Path.GetFullPath(System.IO.Path.Combine(root,@"..\..\.."));
                    if (System.IO.File.Exists(System.IO.Path.Combine(source,"build.ps1")))
                        document=System.IO.Path.Combine(source,name);
                }
                if (!System.IO.File.Exists(document)) throw new System.IO.FileNotFoundException();
                var start=new System.Diagnostics.ProcessStartInfo {
                    FileName=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),"notepad.exe"),
                    Arguments=QuoteArg(document),UseShellExecute=false
                };
                using (var process=System.Diagnostics.Process.Start(start)) {}
            } catch (Exception) { Notice("无法打开文件"); }
        }
        const string QqGroupNumber="1132226438";
        const string DiscordInvite="https://discord.gg/vEA2KxFy";
        void OpenDiscordInvite()
        {
            try {
                var start=new System.Diagnostics.ProcessStartInfo(DiscordInvite) { UseShellExecute=true };
                using (var process=System.Diagnostics.Process.Start(start)) {}
            } catch (Exception) {
                ActionNotice("无法打开 Discord 邀请","复制链接",delegate { CopyResult(DiscordInvite); });
            }
        }
        static Button CommunityButton(string title,string value,string icon,string hint,Action click)
        {
            var text=Stack(Label(title,13,TextInk,true),Space(RawLabel(value,12.5,Secondary),0,2));
            var action=Btn(Pair(text,Space(Icon(icon,16,Secondary),6)),click,56,0,Tint,11,null,hint);
            action.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            action.Padding=Inset(12,0);
            return action;
        }
        void AboutHub()
        {
            var content=Stack(Space(CenterOf(Logo("hub",46)),0,4,0,14),
                Body(Message("agentHub {0} · 通过本机客户端的后台接口派发任务，收集执行结果，按分工进行复核和汇总。",typeof(Desk).Assembly.GetName().Version.ToString(3)),14,Secondary,23),
                Space(Body("发送时会将任务、必要的近期对话和所选资料交给团队成员。各客户端自行连接服务，可能消耗额度。请勿输入密钥。",13.5,Muted,22),0,12));
            var community=Columns(-1,10,-1);
            Put(community,CommunityButton("QQ 群",QqGroupNumber,"copy",Message("复制 QQ 群号 {0}",QqGroupNumber),
                delegate { CopyResult(QqGroupNumber); }));
            Put(community,CommunityButton("加入 Discord",DiscordInvite.Substring("https://".Length),"open",
                Message("打开 Discord 邀请 {0}",DiscordInvite),OpenDiscordInvite),2);
            content.Children.Add(Space(community,0,16));
            content.Children.Add(Space(Body("© 2026 woody20100715-collab · "+Translate("保留所有权利。"),12.5,Muted,20),0,14));
            var guides=Row(Press("使用指南",delegate { ReadGuide(GuideFile()); },false,null,32),
                Space(Press("许可条款",delegate { ReadGuide("LICENSE"); },false,null,32),7));
            Dialog("关于 agentHub",content,Pair(guides,Press("知道了",CloseOverlay,true)),480);
        }
    }
}
