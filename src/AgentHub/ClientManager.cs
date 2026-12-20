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
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using IOPath = System.IO.Path;

namespace AgentHub
{
    internal partial class Desk
    {
        StackPanel clientPanel;
        CancellationTokenSource checking;
        string checkingSummary="点击检查按钮，或选择单个客户端查看详情。";
        int checkingStep;
        readonly HashSet<string> probing=new HashSet<string>();
        const string Passed="Passed",ProblemInk="NeedsAttention";
        static string HealthLabel(Client client)
        {
            var info=client.Health;
            if (!info.Install.Found) return "未找到";
            if (!info.Install.Ready || info.Link<0) return "未连通";
            if (info.Usable==2 || info.Link==2) return "检查中";
            if (info.Usable<0) return BriefIssue(info.AnswerNote);
            if (info.Usable==1) return "可用";
            return info.Link==1?"已连通":"已安装";
        }
        static string ClientCaption(Client client)
        {
            return OptionsLabel(client)+" · "+Translate(HealthLabel(client));
        }
        string NextProfileName(Client source,int role)
        {
            string name=FindType(source.Kind).Name+" · "+(role<0?Translate("副本"):RoleTitle(role));
            string title=name;
            int count=2;
            while (clients.Any(item=>item.Name.Equals(title,StringComparison.OrdinalIgnoreCase))) title=name+" "+(count++);
            return title;
        }
        void DuplicateForRole(Member current,Client source)
        {
            if (TeamLocked()) return;
            var duplicate=source.Copy();
            duplicate.Id=Guid.NewGuid().ToString("N");
            duplicate.Name=NextProfileName(source,current.Role);
            RecordInstallation(duplicate,Detect(duplicate));
            var original=active.Team.FirstOrDefault(member=>member.App==source);
            var candidate=original==null?new Member(current.Role,duplicate):original.CopyTo(current.Role);
            candidate.App=duplicate;
            EditRole(candidate,delegate(Member selected) {
                clients.Add(duplicate);
                UpdateTeam(active.Team.Select(member=>member==current?selected:member));
                Redraw();
                Notice(Message("已创建独立配置「{0}」，使用原客户端的账号",duplicate.Name));
            },delegate { ChooseReplacement(current); });
        }
        void RemoveProfile(Client client)
        {
            if (IsBuiltin(client) || checking!=null) return;
            var assigned=sessions.FirstOrDefault(session=>session.Team.Any(member=>member.App==client));
            if (assigned!=null && assigned.Archived) {
                Notice(Message("已归档的「{0}」仍在使用此配置，请先取消归档并更换分工",assigned.Name));return;
            }
            if (assigned!=null) { Notice(Message("「{0}」仍在使用此配置，请先更换分工",LimitText(SessionTitle(assigned),14)));return; }
            var remove=Press("移除",delegate {
                clients.Remove(client);
                checkingSummary="已移除客户端配置，未卸载本机程序。";
                SaveSoon();Redraw();Manage();
            },true);
            Dialog("移除配置",Body(Message("确定从中枢移除「{0}」吗？本机程序和历史任务记录会保留。",client.Name),14,Secondary,23),
                RightOf(Row(Press("取消",delegate { ClientDetails(client); }),Space(remove,8))),451);
        }
        TextBox clientFilter;
        TextBlock installedCounter, summaryLabel;
        StackPanel checkActions;
        ScrollViewer checkScroll;
        Button filterInstalled,filterAll,stopChecking;
        bool installedOnly;
        string lastClientQuery="";
        double clientOffset;

        void Manage()
        {
            var panel=Stack();
            var setup=Press("新建客户端",delegate { EditClient(null,-1); },false,"plus",33);
            var end=Press("完成",CloseOverlay,true,null,33);
            var access=Press("登录与模型",AccessManager,false,"shield",33);
            var foot=Pair(LeftOf(Row(setup,Space(access,8))),Row(Press("调整分工",delegate { Assign(0); },false,"swap",33),Space(end,9)));
            var actions=checkActions=Row();
            string[] names={"一键检查安装","检查连通性","检查可用性"};
            string[] icons={"search","graph","bolt"};
            for (int index=0;index<3;index++) {
                int step=index;
                var button=Press(names[step],delegate { BeginChecks(step,null); },step==0,icons[step],34);
                actions.Children.Add(Space(button,0,0,8));
            }
            installedCounter=Label("",12.5,Muted);
            stopChecking=Press("停止检查",delegate { if (checking!=null) checking.Cancel(); },false,null,31);
            panel.Children.Add(Pair(actions,Overlay(installedCounter,stopChecking)));
            panel.Children.Add(Space(Body("安装检查覆盖全部客户端。连通性和可用性检查当前列表，可用性测试可能消耗额度。",12.5,Muted,19),0,8,0,11));

            var search=clientFilter=new TextBox { Text=lastClientQuery,MaxLength=72 };
            var field=Field(search,"搜索客户端或命令","search");
            var box=field.Children[0] as Border;
            if (box!=null) { box.Height=33;box.Padding=Gap(10,0,31,0); }
            search.FontSize=13;
            var clear=RightOf(Space(ActionIcon("close","清除客户端搜索",delegate { search.Clear();search.Focus(); },24,14,Muted),0,0,5));
            clear.Visibility=search.Text==""?Visibility.Collapsed:Visibility.Visible;
            filterAll=Btn(null,delegate { installedOnly=false;clientOffset=0;RenderChecks(); },29,77,null,9);
            filterInstalled=Btn(null,delegate { installedOnly=true;clientOffset=0;RenderChecks(); },29,108,null,9);
            AutomationProperties.SetName(filterAll,"全部客户端");
            AutomationProperties.SetName(filterInstalled,"仅已安装");
            var filters=Box(Tint,11,null,Row(filterAll,filterInstalled));
            filters.Padding=new Thickness(2);
            panel.Children.Add(Pair(Overlay(field,clear),Space(filters,12)));
            search.TextChanged+=delegate {
                lastClientQuery=search.Text;
                clear.Visibility=search.Text==""?Visibility.Collapsed:Visibility.Visible;
                clientOffset=0;RenderChecks();
            };
            var labels=Columns(-1,109,110,117,62);
            string[] heads={"客户端","安装状态","连通性","可用性","操作"};
            for (int position=0;position<heads.Length;position++) Put(labels,Label(heads[position],12,Muted,true),position);
            panel.Children.Add(Space(labels,13,12,15,7));
            checkScroll=Scroll(Stack());
            checkScroll.Height=Math.Max(158,Math.Min(470,WindowHeight-380));
            panel.Children.Add(checkScroll);
            checkScroll.ScrollChanged+=delegate(object sender,ScrollChangedEventArgs args) {
                if (sender==checkScroll) clientOffset=checkScroll.VerticalOffset;
            };
            summaryLabel=Label("",12.5,Secondary);
            panel.Children.Add(Space(summaryLabel,1,8));
            Dialog("客户端管理",panel,foot,languageColumn==0?754:802);
            clientPanel=panel;
            RenderChecks();
        }

        bool FilterMatch(Client item)
        {
            string filter=lastClientQuery.Trim();
            return (!installedOnly || item.Health.Install.Found) &&
                (filter=="" || item.Name.IndexOf(filter,StringComparison.OrdinalIgnoreCase)>=0 || FindType(item.Kind).Matches(filter));
        }
        static IEnumerable<Client> AvailableFirst(IEnumerable<Client> profiles)
        {
            return profiles.OrderByDescending(profile=>profile.Health.Install.Ready).ThenByDescending(profile=>profile.Health.Install.Found);
        }
        static FrameworkElement CheckCell(string text,int state,string hint)
        {
            string ink=state==1?Passed:state==-1?ProblemInk:state==2?LinkText:Muted;
            var mark=state==0?(FrameworkElement)Dot(Faint,5):Icon(state==1?"check":state==-1?"info":"clock",15,ink,2.1);
            var cell=LeftOf(Row(Space(mark,0,0,5),Label(text,12.5,ink,state!=0)));
            return Tip(cell,hint);
        }
        static string BriefIssue(string note)
        {
            if (note.Contains("后台未登录")) return "后台未登录";
            if (note.Contains("未能完成这轮回复") || note.Contains("没有返回有效结果")) return "回复失败";
            if (note.Contains("网关请求失败")) return "网关异常";
            if (note.Contains("强度")) return "强度不符";
            if (note.Contains("版本未识别")) return "版本异常";
            if (note.Contains("模型不可用")) return "模型异常";
            if (note.Contains("授权")) return "缺少授权";
            if (note.Contains("未选择模型")) return "需选模型";
            if (note.Contains("超时") || note.Contains("秒内")) return "超时";
            if (note.Contains("额度")) return "额度受限";
            if (note.Contains("网络")) return "网络异常";
            return "不可用";
        }
        void RenderChecks()
        {
            if (clientPanel==null) return;
            int count=clients.Count(item=>item.Health.Install.Found);
            var filtered=AvailableFirst(clients.Where(FilterMatch)).ToArray();
            installedCounter.Text=Message("{0} / {1} 已安装",count,clients.Count);
            installedCounter.Visibility=checking==null?Visibility.Visible:Visibility.Collapsed;
            stopChecking.Visibility=checking==null?Visibility.Collapsed:Visibility.Visible;
            filterAll.Content=Label(Translate("全部")+" "+clients.Count,12,installedOnly?Muted:TextInk,!installedOnly);
            filterInstalled.Content=Label(Translate("已安装")+" "+count,12,installedOnly?TextInk:Muted,installedOnly);
            filterAll.Background=Paint(installedOnly?null:Raised);
            filterInstalled.Background=Paint(installedOnly?Raised:null);
            for (int index=0;index<checkActions.Children.Count;index++)
                checkActions.Children[index].IsEnabled=checking==null && (index==0 || filtered.Any(item=>item.Health.Install.Ready));
            var list=Stack();
            foreach (var client in filtered) {
                var info=client.Health;
                bool found=info.Install.Found;
                bool busy=probing.Contains(client.Id);
                string shown=FindType(client.Kind).Subtitle;
                string version=info.Version;
                if (version.StartsWith("codex-cli ",StringComparison.OrdinalIgnoreCase)) version=version.Substring(10);
                string line=Translate(shown)+(version!=""?"   "+version:"");
                string label=client.Name=="DSH" && client.Kind=="dsh"?"DeepSeek Harness":client.Name;
                var identity=Prefix(Space(Logo(client.Kind,24),0,0,10),Stack(RawLabel(label,14,TextInk,true),Space(Label(line,11.5,Muted),0,1)));
                identity.VerticalAlignment=VerticalAlignment.Center;
                var grid=Columns(-1,109,110,117,62);
                Put(grid,Space(identity,0,0,6));
                Put(grid,CheckCell(found?"已安装":client.Override==""?"未找到":"路径无效",found?1:client.Override==""?0:-1,found?info.Install.Product:info.Install.Problem),1);
                int linkState=!found?0:!info.Install.Ready?-1:info.Link;
                string link=!found?"—":!info.Install.Ready?"缺少入口":info.Link==1?"已连通":info.Link==-1?"未连通":info.Link==2?"检查中":"待检查";
                Put(grid,CheckCell(link,linkState,!info.Install.Ready?info.Install.Problem:info.LinkNote),2);
                string answer=!found?"—":!info.Install.Ready?"已跳过":info.Usable==1?"可用":info.Usable==-1?BriefIssue(info.AnswerNote):info.Usable==2?"测试中":
                    info.Link<0?"已跳过":"待检查";
                Put(grid,CheckCell(answer,info.Usable,info.AnswerNote),3);
                var details=Btn(Label("详情",13,LinkText,true),delegate { ClientDetails(client); },30,58,null,8);
                AutomationProperties.SetName(details,client.Name+" "+Translate("详情"));
                details.IsEnabled=!busy;
                Put(grid,LeftOf(details),4);
                var item=Box(Subtle,12,BorderLine,grid);
                item.Padding=Gap(12,6,6,6);
                item.MinHeight=52;
                list.Children.Add(Space(item,0,0,7,5));
            }
            if (filtered.Length==0) {
                list.Children.Add(Space(CenterOf(Label("没有匹配的客户端",14,Muted)),0,36));
                list.Children.Add(Space(CenterOf(Press("显示全部",delegate {
                    installedOnly=false;clientFilter.Clear();clientOffset=0;RenderChecks();
                },false,null,30)),0,12));
            }
            double offset=clientOffset;
            checkScroll.Content=list;
            checkScroll.ScrollToVerticalOffset(offset);
            summaryLabel.Text=(lastClientQuery.Trim()!="" && checking==null?Message("匹配 {0} 项",filtered.Length)+"   ·   ":"")+Translate(checkingSummary);
            Tip(summaryLabel,summaryLabel.Text);
        }

        Button TogglePreferenceForDsh(bool enabled,Action click)
        {
            var button=Press(enabled?"已开启":"已关闭",click,enabled,null,30);
            AutomationProperties.SetName(button,"由 DSH 使用已保存的授权");
            return button;
        }
        void EditClient(Client client,int role, TeamDraft draft=null)
        {
            string kind=client==null?"codex":client.Kind;
            var name=new TextBox { Text=client==null?"":client.Name, MaxLength=26 };
            var path=new TextBox { Text=client==null?"":client.Override, MaxLength=1024 };
            var desktop=new TextBox { Text=client==null?"":client.DesktopPath, MaxLength=1024 };
            var chooseDesktop=Press("浏览",delegate {
                string expected=DesktopFiles(kind);
                var dialog=new OpenFileDialog { Title=Translate("选择桌面程序"), Filter=Translate("桌面应用")+"|"+expected, CheckFileExists=true };
                if (dialog.ShowDialog(this)==true) desktop.Text=dialog.FileName;
            },false,null,36);
            AutomationProperties.SetName(chooseDesktop,"浏览桌面程序");
            var gui=Stack(Space(Label("桌面程序",13.5,TextInk,true),0,12,0,6),
                Pair(Field(desktop,"留空自动识别桌面程序"),Space(chooseDesktop,9)));
            var pathLabel=Label("程序路径",13.5,TextInk,true);
            bool useLogin=client==null || client.UseDshLogin;
            var loginField=Stack();
            Action updateLogin=null;
            updateLogin=delegate {
                loginField.Children.Clear();
                var toggle=TogglePreferenceForDsh(useLogin,delegate { useLogin=!useLogin;updateLogin(); });
                loginField.Children.Add(Space(Pair(Label("由 DSH 使用已保存的授权",13.5,TextInk,true),toggle),0,14));
                loginField.Children.Add(Space(Body("启用后，DSH 后台可使用已保存的账号或 API 授权。只对本次启动生效，中枢不读取密钥。",12.5,Muted,19),0,5));
            };
            updateLogin();
            var kinds=Btn(null,null,42,0,Surface,12,StrongLine);
            kinds.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            kinds.Padding=Inset(12,0);
            AutomationProperties.SetName(kinds,"选择客户端类型");
            var hint=Body("",12.5,Muted,20);
            Action highlight=delegate {
                var entry=FindType(kind);
                var mark=Prefix(Space(Logo(kind,21),0,0,9),Label(entry.Name,13.5,TextInk,true));
                kinds.Content=client==null?(UIElement)Pair(mark,Icon("down",15,Muted)):Pair(mark,Label(entry.Subtitle,12,Muted));
                hint.Text=Translate(entry.Guide);
                gui.Visibility=HasDesktopChoice(kind)?Visibility.Visible:Visibility.Collapsed;
                pathLabel.Text=Translate(HasDesktopChoice(kind)?"后台命令（可选）":"程序路径");
                loginField.Visibility=kind=="dsh"?Visibility.Visible:Visibility.Collapsed;
                AutomationProperties.SetItemStatus(kinds,entry.Name);
            };
            if (client==null) kinds.Click+=delegate {
                ChooseClientType(kind,delegate(ClientType type) {
                    if (kind!=type.Key) {
                        if (name.Text.Trim()=="" || name.Text==FindType(kind).Name+" · "+Translate("副本"))
                            name.Text=type.Name+" · "+Translate("副本");
                        kind=type.Key;path.Clear();desktop.Clear();highlight();
                    }
                });
            };
            else kinds.IsHitTestVisible=kinds.Focusable=false;
            highlight();
            var browse=Press("浏览",delegate {
                var picker=new OpenFileDialog { Title=Message("选择 {0} 的本机入口",FindType(kind).Name),
                    Filter=kind=="zcode"?Translate("ZCode 程序")+"|*.exe;*.cjs":kind=="codex" || kind=="dsh"?Translate("客户端程序")+"|*.exe":
                        Translate("客户端命令")+"|*.exe;*.cmd;*.js;*.cjs;*.mjs;*.ts;*.ps1|"+Translate("所有文件")+"|*.*",CheckFileExists=true };
                if (picker.ShowDialog(this)==true) path.Text=picker.FileName;
            },false,null,38);
            var content=Stack(Space(Label("客户端类型",13.5,TextInk,true),0,0,0,8),kinds,Space(hint,0,6),
                Space(Label("客户端名称",13.5,TextInk,true),0,14,0,7),Field(name,"例如 Codex · 代码审查"),
                gui,Space(pathLabel,0,12,0,6),Pair(Field(path,"留空自动检测安装位置"),Space(browse,9)),
                loginField,Space(Body("保存后可在详情中设置默认模型和思考强度。请仅选择可信程序，登录和授权由客户端管理。",12.5,Muted,20),0,10));
            Action back=delegate { if (draft!=null) ShowTeamDraft(draft);else if (role<0) Manage();else Assign(role); };
            Action save=delegate {
                string title=name.Text.Trim(),customPath=path.Text.Trim().Trim('"');
                string desktopFile=HasDesktopChoice(kind)?desktop.Text.Trim().Trim('"'):"";
                if (title=="" || title.Contains("@") || title.Contains("\n")) { Notice("请输入不含 @ 的客户端名称");return; }
                if ((draft==null?clients:draft.Pool).Any(item=>item!=client && item.Name.Equals(title,StringComparison.OrdinalIgnoreCase))) {
                    Notice("已有同名客户端，请为它设置另一个名称");return;
                }
                if (customPath!="" && Locate(customPath)=="") { Notice("请选择有效的本机程序文件");return; }
                if (customPath!="" || desktopFile!="") {
                    var check=Detect(new Client("",kind,title){ Override=customPath,DesktopPath=desktopFile });
                    if (!check.Found) { Notice(LimitText(check.Problem,53));return; }
                }
                var chosen=client??new Client(Guid.NewGuid().ToString("N"),kind,title);
                chosen.DesktopPath=desktopFile;
                chosen.UseDshLogin=kind!="dsh" || useLogin;
                chosen.Name=title;chosen.Override=customPath;
                chosen.Health=new CheckState();RecordInstallation(chosen,Detect(chosen));
                if (draft!=null) {
                    draft.Pool.Add(chosen);
                    AddDraftMember(draft,role,chosen);return;
                }
                if (role>=0) {
                    EditRole(new Member(role,chosen),delegate(Member person) {
                        if (client==null) clients.Add(chosen);
                        UpdateTeam(active.Team.Concat(new[]{person}));Redraw();
                    },delegate { Assign(role); });
                    return;
                }
                if (client==null) clients.Add(chosen);
                checkingSummary=Message("已保存「{0}」的配置，请重新检查连通性和可用性。",chosen.Name);
                SaveSoon();Redraw();
                if (role<0) Manage();else Notice(Message("已添加 {0}",title));
            };
            Dialog(client==null?"新建客户端":"配置客户端",content,RightOf(Row(Press("取消",back),Space(Press("保存",save,true),10))),500,name);
        }
        void ClientDetails(Client client)
        {
            var info=client.Health;
            var content=Stack();
            var type=FindType(client.Kind);
            content.Children.Add(Space(Row(Logo(client.Kind,32),Space(RawLabel(client.Name,16,TextInk,true),10),Space(Label(info.Version,12,Muted),10)),0,0,0,13));
            content.Children.Add(Space(Body(type.Guide,12.5,Secondary,20),0,0,0,12));
            var modelSettings=Press("模型与强度",delegate { EditDefaultModel(client); },false,"sliders",31);
            modelSettings.IsEnabled=info.Install.Ready && checking==null && !sessions.Any(session=>session.Run!=null && session.Team.Any(member=>member.App==client));
            content.Children.Add(Space(Pair(Label(OptionsLabel(client),13,TextInk,true),modelSettings),0,0,0,11));
            content.Children.Add(Label("本机安装",13,Secondary,true));
            string install=info.Install.Found?info.Install.Product:info.Install.Problem;
            content.Children.Add(Space(Body(install,13,Muted,21),0,5,0,13));
            if (info.Install.Found && info.Install.Problem!="")
                content.Children.Add(Space(Body(info.Install.Problem,13,ProblemInk,21),0,0,0,10));
            string entry=info.Install.Entry!=""?info.Install.Entry:info.Install.Program;
            if (entry!="" && !SameFolder(entry,info.Install.Product)) content.Children.Add(Space(Body(Translate("后台入口")+"  "+entry,12.5,Muted,19),0,0,0,13));
            content.Children.Add(Pair(Label("后台连通性",13,Secondary,true),Label(info.Link==1 && info.LinkElapsed>0?info.LinkElapsed+" ms":"",12,Muted)));
            content.Children.Add(Space(Body(info.LinkNote!=""?info.LinkNote:"尚未检查后台接口。",13.5,info.Link<0?ProblemInk:Muted,22),0,5,0,13));
            content.Children.Add(Label("实际可用性",13,Secondary,true));
            var last=LatestCheck(client);
            string detail=info.AnswerNote!=""?info.AnswerNote:last==null?"尚未发起真实测试。":
                Translate("上次实测")+"  "+new DateTime(last.When,DateTimeKind.Utc).ToLocalTime().ToString("M/d HH:mm")+"  ·  "+Translate(last.Reason);
            content.Children.Add(Space(Body(detail,13.5,info.Usable<0?ProblemInk:Muted,22),0,5,0,8));
            if (info.Checked!="") content.Children.Add(Space(Label(info.Checked+"   ·   "+info.Elapsed+" ms",12,Muted),0,0,0,6));
            string tip="可用性测试只发送随机校验短句，可能消耗客户端额度。";
            bool canLogin=CanSignIn(client) && info.Install.Ready;
            var group=GroupFor(client);
            if (canLogin && (group==AccessGroup.Login || group==AccessGroup.Model))
                tip=LoginTip(client);
            if (client.Kind=="zcode" && info.AnswerNote.Contains("未选择模型"))
                tip="请在 ZCode 为后台入口选择模型。如果桌面端已选择，请确认 ZCode CLI 的 /model 设置，再单独复测。";
            if (client.Kind=="dsh" && info.AnswerNote.Contains("授权"))
                tip=client.UseDshLogin?"打开 DSH → 设置 → 模型，登录 DeepSeek 账号或配置 API 密钥，先在 DSH 发送一句话，成功后回这里复测。":"可在「配置」中允许 DSH 使用已保存的授权，再单独复测。";
            if (canLogin) {
                var login=Press(SetupLabel(client),delegate { OpenSignIn(client); },false,null,32);
                login.ToolTip=Translate(LoginTip(client));
                login.IsEnabled=modelSettings.IsEnabled;
                content.Children.Add(Space(Pair(Body(tip,12.5,Muted,20),Space(login,12)),0,8));
            } else content.Children.Add(Space(Body(tip,12.5,Muted,20),0,8));
            if (!IsBuiltin(client)) {
                var remove=LeftOf(Press("移除此配置",delegate { RemoveProfile(client); },false,"trash",31));
                remove.IsEnabled=checking==null;
                content.Children.Add(Space(remove,0,15));
            }
            var link=Press("检查连通性",delegate { Manage(); BeginChecks(1,client); });
            var answer=Press("检查可用性",delegate { Manage(); BeginChecks(2,client); },true);
            var edit=Press("配置",delegate { EditClient(client,-1); },false,"gear");
            link.IsEnabled=answer.IsEnabled=edit.IsEnabled=checking==null && !sessions.Any(session=>session.Run!=null && session.Team.Any(member=>member.App==client));
            var footer=Pair(LeftOf(Row(Press("返回",Manage),Space(edit,8))),Row(link,Space(answer,8)));
            Dialog("客户端详情",content,footer,575);
        }

        async void BeginChecks(int step,Client only)
        {
            if (checking!=null || closing) return;
            var selected=only!=null?new [] { only }:step==0?clients.ToArray():clients.Where(item=>FilterMatch(item) && item.Health.Install.Ready).ToArray();
            if (selected.Length==0) { Notice("没有可检查的后台入口，请先检查安装");return; }
            if (sessions.Any(session=>session.Run!=null && session.Team.Any(member=>selected.Contains(member.App)))) {
                Notice("所选客户端正在处理任务，请在任务结束后检查");return;
            }
            var source=checking=new CancellationTokenSource();
            checkingStep=step;
            string area=IOPath.Combine(IOPath.GetTempPath(),"AgentHub-probe",Guid.NewGuid().ToString("N"));
            string[] names={"安装检查","连通性检查","可用性检查"};
            try {
                if (step>0) Directory.CreateDirectory(area);
                checkingSummary=Translate(names[step])+" · "+Translate("进行中…");
                foreach (var client in selected) probing.Add(client.Id);
                RenderChecks();
                for (int start=0;start<selected.Length && !source.IsCancellationRequested;start+=3)
                    await Task.WhenAll(selected.Skip(start).Take(3).Select(client=>CheckOne(client,step,area,source.Token)));
                int success=selected.Count(client=>step==0?client.Health.Install.Found:step==1?client.Health.Link==1:client.Health.Usable==1);
                string reason=selected.Length==1?(step==1?selected[0].Health.LinkNote:step==2?selected[0].Health.AnswerNote:""):"";
                checkingSummary=source.IsCancellationRequested?"检查已停止":Message("{0:HH:mm:ss}   {1}   {2} / {3} 通过   {4}",DateTime.Now,Translate(names[step]),success,selected.Length,
                    reason.Length>0?Translate(reason):success<selected.Length?Translate("点击详情查看处理方法"):"");
            } catch (Exception ex) {
                checkingSummary=Translate("检查失败")+"  "+Translate(SafeNote(ex.GetBaseException().Message));
            } finally {
                probing.Clear();
                checking=null;source.Dispose();
                RenderChecks();
                if (accessPanel!=null) RefreshAccessPanel();
                CheckForShutdown();
                if (clientPanel==null && accessPanel==null && IsVisible && !closing) {
                    RefreshActivity(active);
                    Notice(LimitText(checkingSummary,48));
                }
                try { if (Directory.Exists(area)) Directory.Delete(area,false); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        async Task CheckOne(Client client,int step,string area,CancellationToken token)
        {
            try {
                var install=await Task.Run(()=>Detect(client));
                RecordInstallation(client,install);
                var health=client.Health;
                if (step==0 || token.IsCancellationRequested) return;
                if (step==2) { health.Usable=0; health.AnswerNote="";health.Checked=""; }
                if (!install.Ready) {
                    health.Link=-1;health.LinkNote=install.Problem;health.Usable=0;health.AnswerNote="";return;
                }
                string directory=IOPath.Combine(area,Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(directory);
                try {
                    health.Link=2;health.LinkNote="正在验证后台接口…";RenderChecks();
                    var link=await ProbeEntry(client,install,directory,token);
                    health.Link=link.Cancelled?0:link.Ok?1:-1;
                    health.LinkNote=link.Ok?"后台已响应，已核对任务接口和版本。":link.Fault;
                    health.Version=link.Ok?link.Text:"";health.LinkElapsed=link.Elapsed;
                    if (!link.Ok) { health.Usable=0;health.AnswerNote="";health.Checked="";return; }
                    if (step==1 || token.IsCancellationRequested) return;
                    health.Usable=2;
                    RenderChecks();
                    var result=await ProbeAnswer(client,directory,token);
                    if (!result.Cancelled) {
                        TrackModel(client,client,result,"客户端已正确返回本次随机校验短码。");
                        RememberAccess(client,result.Ok,result.Fault,DateTime.UtcNow.Ticks);
                    }
                    else RestoreModelStatus(client);
                } finally {
                    try { Directory.Delete(directory,false); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
            } catch (Exception ex) {
                var health=client.Health;
                if (health.Link==2 || (health.Link==0 && step>0)) health.Link=-1;
                if (health.Usable==2 || (step==2 && health.Link==1)) health.Usable=-1;
                if (health.Link==1) health.AnswerNote=SafeNote(ex.Message);
                else health.LinkNote=SafeNote(ex.Message);
            } finally {
                probing.Remove(client.Id);
                if (checking!=null && checkingStep==step) {
                    checkingSummary=Message("已检查 {0}，剩余 {1} 项",client.Name,probing.Count);
                    RenderChecks();
                }
            }
        }
    }
}
