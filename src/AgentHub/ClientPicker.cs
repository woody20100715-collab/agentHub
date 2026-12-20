using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace AgentHub
{
    internal partial class Desk
    {
        sealed class TeamDraft
        {
            public readonly List<Member> Members;
            public readonly List<Client> Pool;
            public int Selected=1;
            public TeamDraft(IEnumerable<Member> team,IEnumerable<Client> available)
            {
                Members=team.ToList();
                Pool=available.ToList();
            }
            public int Count(int role) { return Members.Count(member=>member.Role==role); }
            public bool Available(Client client) { return !Members.Any(member=>member.App==client); }
            public Client Suggested(int role)
            {
                return Pool.Where(client=>Available(client) && client.Health.Install.Ready && client.Health.Link>=0 && client.Health.Usable>=0)
                    .OrderByDescending(item=>item.Health.Usable==1).FirstOrDefault();
            }
        }

        void AddClients()
        {
            if (TeamLocked()) return;
            ShowTeamDraft(new TeamDraft(active.Team,clients));
        }

        void ChangeDraft(TeamDraft draft,int role,bool increase)
        {
            draft.Selected=role;
            if (increase) {
                var next=draft.Suggested(role);
                if (next==null) { EditClient(null,role,draft);return; }
                AddDraftMember(draft,role,next);
                return;
            } else {
                if (draft.Count(role)<=minimum[role]) return;
                draft.Members.Remove(draft.Members.Last(member=>member.Role==role));
            }
            ShowTeamDraft(draft);
        }

        void AddDraftMember(TeamDraft draft,int role,Client client)
        {
            EditRole(new Member(role,client),delegate(Member person) {
                if (draft.Available(client)) draft.Members.Add(person);
                ShowTeamDraft(draft);
            },delegate { ShowTeamDraft(draft); });
        }
        FrameworkElement RoleControls(TeamDraft draft)
        {
            var row=Columns(-1,-1,-1);
            for (int index=0;index<roles.Length;index++) {
                int role=index;
                int count=draft.Count(role);
                bool marked=draft.Selected==role;
                string roleName=RoleTitle(role);
                var title=Btn(Row(Space(Icon(roleIcons[role],16,marked?TextInk:Secondary,1.85),0,0,5),
                    Label(roleName,13.5,marked?TextInk:Secondary,true)),delegate { draft.Selected=role;ShowTeamDraft(draft); },32,0,null,8);
                AutomationProperties.SetName(title,roleName);
                var amount=CenterOf(Label(count.ToString(),13.5,TextInk,true));
                amount.MinWidth=21;
                amount.TextAlignment=TextAlignment.Center;
                var less=ActionIcon("minus",Message("减少{0}",roleName),delegate { ChangeDraft(draft,role,false); },25,15,Secondary,Raised);
                less.IsEnabled=count>minimum[role];
                less.ToolTip=less.IsEnabled?Message("移除 {0}",draft.Members.Last(member=>member.Role==role).App.Name):
                    (minimum[role]==0?Translate("监督者可选"):Message("至少保留一名{0}",roleName));
                ToolTipService.SetShowOnDisabled(less,true);
                var more=ActionIcon("plus",Message("增加{0}",roleName),delegate { ChangeDraft(draft,role,true); },25,15,TextInk,Raised);
                var next=draft.Suggested(role);
                more.ToolTip=next==null?Message("新建{0}",roleName):Message("添加 {0} 为{1}",next.Name,roleName);
                var adjust=Box(Surface,13,BorderLine,Row(less,amount,more));
                adjust.Padding=new Thickness(2);
                var cell=Box(marked?SelectedFill:Subtle,14,marked?HoverLine:BorderLine,CenterOf(Row(title,Space(adjust,8))));
                cell.Height=53;
                Put(row,Space(cell,index==0?0:4,0,index==2?0:4),index);
            }
            return row;
        }

        void ShowTeamDraft(TeamDraft draft)
        {
            int role=draft.Selected;
            var people=draft.Members.Where(member=>member.Role==role).ToList();
            var free=AvailableFirst(draft.Pool.Where(draft.Available)).ToList();
            var list=Stack();
            string roleName=RoleTitle(role);
            var rule=minimum[role]==1?"至少 1 名":"可选";
            list.Children.Add(Space(Pair(Label(Message("已选{0}",roleName),14.5,TextInk,true),Label(rule,13,Muted)),0,0,0,10));
            foreach (var member in people) {
                bool canRemove=people.Count>minimum[role];
                var remove=ActionIcon("minus",Message("移除 {0}",member.App.Name),delegate {
                    if (draft.Count(role)<=minimum[role]) return;
                    draft.Members.Remove(member);
                    ShowTeamDraft(draft);
                },28,16,Secondary,Tint);
                remove.IsEnabled=canRemove;
                if (!canRemove) {
                    remove.ToolTip=Message("至少保留一名{0}",roleName);
                    ToolTipService.SetShowOnDisabled(remove,true);
                }
                var edit=Press("模型与强度",delegate {
                    EditRole(member,delegate(Member configured) {
                        int index=draft.Members.IndexOf(member);
                        if (index>=0) draft.Members[index]=configured;
                        ShowTeamDraft(draft);
                    },delegate { ShowTeamDraft(draft); });
                },false,"sliders",30);
                edit.Padding=Inset(10,0);
                AutomationProperties.SetName(edit,Message("设置 {0} 的模型与思考强度",member.App.Name));
                list.Children.Add(DraftClient(member.Resolve(),Row(edit,Space(remove,8))));
            }
            if (people.Count==0) {
                var empty=Box(Subtle,12,BorderLine,Row(Space(Icon("shield",17,Muted),0,0,10),Label("当前未启用监督，执行完成后直接返回结果。",13.5,Secondary)));
                empty.Padding=Inset(15,16);
                list.Children.Add(Space(empty,0,0,0,8));
            }
            list.Children.Add(Space(Label("未分配的客户端",14.5,TextInk,true),0,11,0,10));
            foreach (var client in free) {
                var add=Press("添加",delegate {
                    if (draft.Available(client)) AddDraftMember(draft,role,client);
                },false,"plus",30);
                add.IsEnabled=client.Health.Install.Ready;
                if (!add.IsEnabled) {
                    add.Content=Label("未就绪",12,Muted);
                    add.ToolTip=Translate(client.Health.Install.Problem);
                    ToolTipService.SetShowOnDisabled(add,true);
                }
                add.Padding=Inset(10,0);
                AutomationProperties.SetName(add,Message("添加 {0} 为{1}",client.Name,roleName));
                list.Children.Add(DraftClient(client,add));
            }
            if (free.Count==0)
                list.Children.Add(Space(Label("当前客户端均已分配，可新建客户端或移除已有成员。",13.5,Muted),0,6,0,8));
            var scroll=Scroll(list);
            scroll.Height=Math.Min(278,Math.Max(163,WindowHeight-330));
            var heading=Pair(Label("角色人数",14.5,TextInk,true),Label(Message("已选 {0} 个客户端",draft.Members.Count),13,Muted));
            var body=Stack(Space(heading,0,0,0,10),RoleControls(draft),Space(scroll,0,20));
            var create=Press("新建客户端",delegate { EditClient(null,role,draft); },false,"plus");
            var apply=Press("确认分工",delegate {
                foreach (var member in draft.Members)
                    if (!clients.Contains(member.App)) clients.Add(member.App);
                var sorted=draft.Members.OrderBy(member=>member.Role).ToArray();
                if (!active.Team.SequenceEqual(sorted)) UpdateTeam(sorted);
                Redraw();
            },true);
            var footer=Pair(LeftOf(create),Row(Press("取消",CloseOverlay),Space(apply,9)));
            Dialog("添加客户端",body,footer,languageColumn==0?608:711);
        }

        FrameworkElement DraftClient(Client client,FrameworkElement action)
        {
            var label=Stack(RawLabel(client.Name,14,TextInk,true),Space(Label(ClientCaption(client),12.5,Muted),0,1));
            label.VerticalAlignment=VerticalAlignment.Center;
            var info=Prefix(Space(Logo(client.Kind,28),0,0,11),label);
            var panel=Box(Raised,13,BorderLine,Pair(info,Space(action,12)));
            panel.Padding=Inset(14,0);
            panel.Height=58;
            return Space(panel,0,0,0,7);
        }
    }
}
