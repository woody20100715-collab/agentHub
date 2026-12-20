using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using IOPath=System.IO.Path;

namespace AgentHub
{
    internal partial class Desk
    {
        enum AccessGroup { All,Login,Model,Review,Passed }
        sealed class LastCheck
        {
            public long When;
            public string Identity,Option;
            public AccessGroup Group;
            public string Reason;
        }
        readonly Dictionary<string,LastCheck> clientChecks=new Dictionary<string,LastCheck>();
        bool loadedChecks;
        StackPanel accessPanel;
        AccessGroup selectedAccess;
        static readonly string[] accessNames={ "全部","待登录","待选模型","待复查","已通过" };
        string CheckPath {
            get { return statePath==""?"":IOPath.Combine(IOPath.GetDirectoryName(statePath),"client-checks-v1.dat"); }
        }
        void LoadClientChecks()
        {
            if (loadedChecks || CheckPath=="") return;
            loadedChecks=true;
            try {
                if (!File.Exists(CheckPath) || new FileInfo(CheckPath).Length>1024*1024) return;
                var saved=Serializer().Deserialize<Dictionary<string,LastCheck>>(Encoding.UTF8.GetString(Unprotect(File.ReadAllBytes(CheckPath))));
                if (saved==null) return;
                foreach (var item in saved) {
                    var record=item.Value;
                    if (record!=null && record.When>0 && record.When<=DateTime.MaxValue.Ticks &&
                        record.Group>=AccessGroup.Login && record.Group<=AccessGroup.Passed)
                        clientChecks[item.Key]=record;
                }
            } catch (Exception) { }
        }
        static AccessGroup AccessResult(Client client,bool success,string note)
        {
            if (success) return AccessGroup.Passed;
            note=note??"";
            bool needsLogin=note.Contains("后台未登录") || note.Contains("缺少授权") || note.Contains("授权未生效");
            if (note.Contains("未选择模型") || note.Contains("模型不可用") ||
                ((client.Kind=="pi" || client.Kind=="hermes" || client.Kind=="omp" || client.Kind=="openclaw") &&
                    (note.Contains("缺少授权") || note.Contains("配置模型")))) return AccessGroup.Model;
            if (needsLogin) return AccessGroup.Login;
            return AccessGroup.Review;
        }
        void RememberAccess(Client client,bool success,string note,long tested)
        {
            LoadClientChecks();
            var group=AccessResult(client,success,note);
            clientChecks[client.Id]=new LastCheck {
                When=tested,Identity=client.Health.Install.Identity,Option=OptionKey(client),Group=group,
                Reason=success?"短码校验通过":group==AccessGroup.Login?"需要后台登录":
                    group==AccessGroup.Model?"需配置模型":BriefIssue(note??"")
            };
            if (CheckPath=="") return;
            try {
                var payload=Protect(Encoding.UTF8.GetBytes(Serializer().Serialize(clientChecks)));
                Directory.CreateDirectory(IOPath.GetDirectoryName(CheckPath));
                string temporary=CheckPath+"."+Guid.NewGuid().ToString("N")+".tmp";
                try {
                    File.WriteAllBytes(temporary,payload);
                    if (File.Exists(CheckPath)) File.Replace(temporary,CheckPath,null);
                    else File.Move(temporary,CheckPath);
                } finally { if (File.Exists(temporary)) File.Delete(temporary); }
            } catch (Exception) { }
        }
        LastCheck LatestCheck(Client client)
        {
            LoadClientChecks();
            LastCheck item;
            return clientChecks.TryGetValue(client.Id,out item) && item.Identity==client.Health.Install.Identity &&
                item.Option==OptionKey(client)?item:null;
        }
        AccessGroup GroupFor(Client client)
        {
            var info=client.Health;
            if (!info.Install.Ready || info.Link<0) return AccessGroup.Review;
            if (info.Usable==1 || info.Usable==-1) return AccessResult(client,info.Usable==1,info.AnswerNote);
            var last=LatestCheck(client);
            return last==null?AccessGroup.Review:last.Group;
        }
        void AccessManager()
        {
            LoadClientChecks();
            var content=Stack();
            var back=Press("返回管理",Manage);
            var end=Press("完成",CloseOverlay,true);
            Dialog("登录与模型",content,Pair(LeftOf(back),end),languageColumn==0?732:815);
            accessPanel=content;
            selectedAccess=AccessGroup.All;
            RefreshAccessPanel();
        }
        void RefreshAccessPanel()
        {
            if (accessPanel==null) return;
            var panel=accessPanel;
            panel.Children.Clear();
            var items=clients.OrderBy(GroupFor).ToArray();
            var tabs=Row();
            for (int index=0;index<accessNames.Length;index++) {
                var filter=(AccessGroup)index;
                int count=filter==AccessGroup.All?items.Length:items.Count(item=>GroupFor(item)==filter);
                string caption=Translate(accessNames[index]);
                var tab=Btn(Label(caption+" "+count,12.5,filter==selectedAccess?TextInk:Secondary,filter==selectedAccess),
                    delegate {selectedAccess=filter;RefreshAccessPanel();},31,0,filter==selectedAccess?SelectedFill:null,10);
                tab.Padding=Inset(11,0);
                AutomationProperties.SetName(tab,caption);
                AutomationProperties.SetItemStatus(tab,count.ToString());
                tabs.Children.Add(Space(tab,0,0,3));
            }
            panel.Children.Add(tabs);
            panel.Children.Add(Space(Body("按上次短码实测分组。请在客户端窗口完成登录或选模型，再点「复测」。复测可能消耗额度。",
                12.5,Muted,19),0,12,0,11));
            var list=Stack();
            foreach (var item in items.Where(client=>selectedAccess==AccessGroup.All || GroupFor(client)==selectedAccess)) {
                var client=item;
                var health=client.Health;
                var last=LatestCheck(client);
                var group=GroupFor(client);
                bool testing=probing.Contains(client.Id);
                bool ready=health.Install.Ready;
                string status=testing?"复测中…":!ready?(health.Install.Found?"缺少后台入口":"未安装"):
                    health.Link<0?"未连通":health.Usable<0?BriefIssue(health.AnswerNote):
                    health.Usable==1?"短码校验通过":last==null?"尚未测试":last.Reason;
                string when=last==null?"":"  ·  "+new DateTime(last.When,DateTimeKind.Utc).ToLocalTime().ToString("M/d HH:mm");
                var name=RawLabel(client.Name,13.5,TextInk,true);
                var reason=Label(Translate(status)+when,12,group==AccessGroup.Passed?Passed:testing?LinkText:Muted);
                var identity=Prefix(Space(Logo(client.Kind,24),0,0,10),Stack(name,Space(reason,0,3)));
                var details=Btn(identity,delegate { ClientDetails(client); },49,0,null,10);
                details.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                details.Padding=Inset(6,0);
                AutomationProperties.SetName(details,Message("{0} 检查详情",client.Name));
                details.IsEnabled=!testing;
                string guide=!ready?health.Install.Problem:group==AccessGroup.Passed?"上次测试已收到正确回复。":
                    status=="超时"?"请求超时，请检查网络后复测。":
                    status=="回复失败"?"回复失败，请检查模型和服务状态。":
                    group==AccessGroup.Review?"请先复测，或点击名称查看详情。":
                    CanSignIn(client)?LoginTip(client):"在客户端中检查登录和模型设置。";
                FrameworkElement action;
                if (CanSignIn(client) && ready && group!=AccessGroup.Passed) {
                    var login=Press(SetupLabel(client),delegate { OpenSignIn(client); },false,null,30);
                    login.Padding=Inset(11,0);
                    login.ToolTip=Translate(LoginTip(client));
                    AutomationProperties.SetName(login,client.Name+" "+Translate(SetupLabel(client)));
                    action=login;
                } else {
                    var setupButton=Press(ready?"详情":"配置入口",delegate {
                        if (ready) ClientDetails(client);else EditClient(client,-1);
                    },false,null,30);
                    setupButton.Padding=Inset(11,0);
                    action=setupButton;
                }
                action.IsEnabled=!testing && !sessions.Any(chat=>chat.Run!=null && chat.Team.Any(member=>member.App==client));
                var retry=Btn(Label(testing?"停止":"复测",13,LinkText,true),delegate {
                    if (checking!=null) { if (testing) checking.Cancel();return; }
                    BeginChecks(2,client);
                    RefreshAccessPanel();
                },31,languageColumn==0?47:63,null,9);
                retry.IsEnabled=ready && (checking==null || testing);
                AutomationProperties.SetName(retry,client.Name+" "+Translate(testing?"停止":"复测"));
                var row=Columns(languageColumn==0?212:247,-1,0);
                Put(row,details);
                Put(row,Space(Body(guide,12.5,Secondary,18),0,0,10),1);
                Put(row,Row(action,Space(retry,6)),2);
                list.Children.Add(Space(row,0,5,6,5));
                list.Children.Add(Rule());
            }
            if (list.Children.Count==0) list.Children.Add(Space(CenterOf(Label("暂无此类客户端",14,Muted)),0,46));
            var scroll=Scroll(list);
            scroll.Height=Math.Max(153,Math.Min(482,WindowHeight-315));
            panel.Children.Add(scroll);
        }
    }
}
