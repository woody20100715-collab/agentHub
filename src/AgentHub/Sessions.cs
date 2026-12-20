using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;

namespace AgentHub
{
    internal partial class Desk
    {
        sealed class Attachment
        {
            public string Name="", Size="", Location="";
            public long Length, Modified;
            public bool CopyForRun;
            public Attachment Copy() { return (Attachment)MemberwiseClone(); }
        }

        // Preserve the original File field for older single-attachment histories.
        class AttachmentSet
        {
            public Attachment File;
            public Attachment[] MoreFiles;
            [ScriptIgnore] public IEnumerable<Attachment> Files {
                get {
                    if (File!=null) yield return File;
                    if (MoreFiles!=null) foreach (var file in MoreFiles) yield return file;
                }
            }
            public void SetFiles(IEnumerable<Attachment> selected)
            {
                var files=selected.ToArray();
                File=files.FirstOrDefault();
                MoreFiles=files.Length>1?files.Skip(1).ToArray():null;
            }
        }
        sealed class Member
        {
            public int Role;
            public Client App;
            public string ModelId,Strength,Provider;
            public Member() {}
            public Member(int role,Client app) { Role=role; App=app; }
            public Member CopyTo(int role)
            {
                return new Member(role,App) { ModelId=ModelId,Strength=Strength,Provider=Provider };
            }
            public Client Resolve()
            {
                var selected=App.Copy();
                if (ModelId!=null) {
                    selected.Selection=ModelId;
                    selected.Effort=Strength??"";
                    selected.Provider=Provider??"";
                }
                if (UsesProfile()) selected.Health=App.Health;
                else {
                    var profile=App.Health;
                    var health=selected.Health;
                    health.Install=profile.Install;health.Link=profile.Link;health.Version=profile.Version;
                    health.LinkNote=profile.LinkNote;health.LinkElapsed=profile.LinkElapsed;
                    CheckedOption test;
                    if (profile.Tests.TryGetValue(OptionKey(selected),out test)) {
                        health.Usable=test.Usable;health.AnswerNote=test.Note;health.Elapsed=test.Elapsed;
                        health.Checked=test.Checked;
                    }
                }
                return selected;
            }
            public bool UsesProfile()
            {
                return ModelId==null || (ModelId==App.Selection && (Strength??"")==App.Effort && (Provider??"")==App.Provider);
            }
        }
        enum StageState { Waiting, Working, Finished, Failed, Stopped, Skipped, NeedsInput }
        sealed class Stage
        {
            public string Action="", Output="", Fault="", Assignment="";
            public string WorkPath="",AccessNote="";
            public bool CwdConfirmed=false;
            public List<string> VerifiedFiles=new List<string>();
            public List<string> WorkFiles=new List<string>();
            public Dictionary<string,long> FileRevisions=new Dictionary<string,long>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string,FileLineCounts> LineCounts=new Dictionary<string,FileLineCounts>(StringComparer.OrdinalIgnoreCase);
            public string FileNote="";
            public Client App;
            public int Role;
            public StageState State;
            public AlertKind? Attention;
            public long Elapsed;
            public List<string> Activity=new List<string>();
            public bool ShowActivity=false;
            public double ActivityHeight=0;
            [ScriptIgnore] public readonly ProcessPosition ChatPosition=new ProcessPosition();
            [ScriptIgnore] public readonly ProcessPosition DetailPosition=new ProcessPosition();
            string clientText="";
            [ScriptIgnore] public System.Text.StringBuilder LiveText;
            public string ClientText {
                get { return LiveText==null?clientText:LiveText.ToString(); }
                set { clientText=value??""; }
            }
            [ScriptIgnore] public int ClientTextLength { get { return LiveText==null?clientText.Length:LiveText.Length; } }
            public string ClientTextFrom(int offset)
            {
                return LiveText==null?clientText.Substring(offset):LiveText.ToString(offset,LiveText.Length-offset);
            }
            [ScriptIgnore] public DateTime Started;
            public Stage() {}
            public Stage(string action,Member member)
            {
                Action=action; Role=member.Role; App=member.Resolve().Copy();
            }
        }
        sealed class Turn : AttachmentSet
        {
            public string Prompt="", Time="", Directory="", Fault="", Answer="";
            public string WorkPath="",FolderId="";
            [ScriptIgnore] public string Context="";
            public bool Expanded=true, Writable, AutomaticFolder, TemporaryOutput;
            public bool PendingContext,SeparateWorkspace;
            public List<Stage> Steps=new List<Stage>();
            public StageState State;
            [ScriptIgnore] public bool Running { get { return State==StageState.Working; } }
        }
        sealed class Session : AttachmentSet
        {
            public string Name="新建对话", Draft="", Directory="";
            public Member[] Team;
            public bool Manual,AutomaticFolder;
            public long Updated=DateTime.Now.Ticks;
            public long ArchivedAtUtc;
            [ScriptIgnore] public bool Archived { get { return ArchivedAtUtc>0; } }
            public List<Turn> Items=new List<Turn>();
            [ScriptIgnore] public CancellationTokenSource Run;
            [ScriptIgnore] public readonly Dictionary<int,Point> Positions=new Dictionary<int,Point>();
            [ScriptIgnore] public double Zoom=1;
            [ScriptIgnore] public Vector Pan;
            [ScriptIgnore] public readonly TabState Tabs=new TabState();
            public Session() {}
            public Session(Member[] team) { Team=team.Select(item=>item.CopyTo(item.Role)).ToArray(); }
            [ScriptIgnore] public Turn Latest { get { return Items.LastOrDefault(); } }
            [ScriptIgnore] public string Group {
                get {
                    int age=(DateTime.Today-new DateTime(Updated).Date).Days;
                    return age<=0?"今天":age==1?"昨天":age<=7?"过去 7 天":"更早";
                }
            }
        }

        readonly List<Client> clients=DefaultProfiles();
        readonly List<Session> sessions=new List<Session>();
        readonly string[] roles={ "决策", "执行", "监督" };
        readonly int[] minimum={ 1,1,0 };
        readonly string[] roleColors={ TextInk, TextInk, TextInk };
        readonly string[] roleFills={ SelectedFill,SelectedFill,SelectedFill };
        readonly string[] roleIcons={ "bulb","bolt","shield" };
        readonly string[] roleHelp={ "分析目标，确定方案与优先级", "按方案处理任务，返回结果", "检查结果，核对任务要求" };
        Session active;
        IEnumerable<Session> VisibleChats { get { return sessions.Where(chat=>!chat.Archived); } }
        void EnsureActiveChat()
        {
            if (active!=null && !active.Archived && sessions.Contains(active)) return;
            active=VisibleChats.FirstOrDefault();
            if (active!=null) return;
            active=CreateChat(Defaults());
            sessions.Insert(0,active);
        }
        static bool MatchesChat(Session chat,string phrase)
        {
            if (phrase.Length==0) return true;
            Func<string,bool> match=text=>!String.IsNullOrEmpty(text) && text.IndexOf(phrase,StringComparison.CurrentCultureIgnoreCase)>=0;
            return match(SessionTitle(chat)) || match(chat.Draft) || chat.Files.Any(file=>match(file.Name)) ||
                chat.Items.Any(turn=>match(turn.Prompt) || match(turn.Answer) || match(turn.Fault) || turn.Files.Any(file=>match(file.Name)));
        }
        bool showGraph=true, sidebarHidden, enterSends=true, displayModel=true, reducedMotion;
        int RoleCount(int role) { return active.Team.Count(member=>member.Role==role); }
        int ContactRole(Client client)
        {
            var member=active.Team.FirstOrDefault(item=>item.App==client);
            return member==null?-1:member.Role;
        }
        Member[] Defaults() { return new [] { new Member(0,clients[0]),new Member(1,clients[1]) }; }

        bool TeamLocked()
        {
            if (active.Run==null) return false;
            Notice("任务正在运行，停止或完成后可以调整分工");
            return true;
        }
        bool ValidTeam(Member[] team)
        {
            return team!=null && team.All(person=>person!=null && person.Role>=0 && person.Role<roles.Length && clients.Contains(person.App)) &&
                team.Select(person=>person.App.Id).Distinct().Count()==team.Length &&
                Enumerable.Range(0,roles.Length).All(role=>team.Count(person=>person.Role==role)>=minimum[role]);
        }
        void UpdateTeam(IEnumerable<Member> proposed,bool manual=true)
        {
            if (TeamLocked()) return;
            var next=proposed.OrderBy(person=>person.Role).ToArray();
            if (!ValidTeam(next)) {
                Notice("请保留决策者和执行者，一个配置只能分配一次");
                return;
            }
            if (!active.Team.Select(member=>member.Role).SequenceEqual(next.Select(member=>member.Role))) {
                active.Positions.Clear();active.Zoom=1;active.Pan=new Vector();
            }
            active.Team=next;
            active.Manual=manual;
            SaveSoon();
        }
        void ReplaceClient(Member current,Client chosen)
        {
            if (!active.Team.Contains(current) || ContactRole(chosen)==current.Role) return;
            var previous=active.Team.FirstOrDefault(item=>item.App==chosen);
            UpdateTeam(active.Team.Select(member=>member==current?(previous==null?new Member(current.Role,chosen):previous.CopyTo(current.Role)):
                member.App==chosen?current.CopyTo(member.Role):member));
        }
        void Include(int role,Client chosen)
        {
            if (ContactRole(chosen)>=0) return;
            UpdateTeam(active.Team.Concat(new [] { new Member(role,chosen) }));
        }
        void Exclude(Member current)
        {
            if (RoleCount(current.Role)<=minimum[current.Role]) return;
            UpdateTeam(active.Team.Where(member=>member!=current));
        }
        void NewSession()
        {
            if (dictation!=null) CancelVoice();
            CloseOverlay();
            if (!EmptyChat(active) || !UsingDefault(active)) {
                var next=CreateChat(active.Team);
                next.Manual=active.Manual;
                active=next;
                sessions.Insert(0,active);
            }
            SaveSoon();Redraw();FocusInput();
        }
        void Pick(Session conversation)
        {
            if (conversation.Archived || !sessions.Contains(conversation)) return;
            CloseOverlay();
            if (active!=conversation && EmptyChat(active) && UsingDefault(active) && !active.Manual && active.Tabs.Open.Count==0) sessions.Remove(active);
            active=conversation;
            SaveSoon();Redraw();
        }
        void Submit()
        {
            if (dictation!=null) { StopVoice();return; }
            if (active.Run!=null) { Notice("请等本轮完成，或先停止任务");return; }
            string value=active.Draft.Trim();
            if (value.Length==0 && active.File==null) { FocusInput(); Notice("请先输入任务或添加附件"); return; }
            if (!ValidTeam(active.Team)) { Assign(0);return; }
            if (checking!=null && active.Team.Any(person=>probing.Contains(person.App.Id))) {
                Notice("正在检查所选客户端，请稍候");return;
            }
            if (!ValidateWorkspace()) return;
            if (!ValidateMentions(value)) return;
            var unavailable=active.Team.Select(member=>member.Resolve()).Where(client=>client.Health.Link<0 || client.Health.Usable<0).ToArray();
            if (unavailable.Length>0) { ShowUnavailable(unavailable);return; }
            StartTurn(value);
        }
        void StartTurn(string value)
        {
            if (active.Run!=null) return;
            if (active.Items.Count==0 && active.Name=="新建对话") {
                string title=value.Length==0?active.File.Name:value.Split('\n')[0].Trim();
                var info=new StringInfo(title);
                active.Name=info.LengthInTextElements>17?info.SubstringByTextElements(0,17)+"…":title;
            }
            var turn=new Turn {
                Prompt=value, Time=DateTime.Now.ToString("HH:mm"), File=active.File, MoreFiles=active.MoreFiles, State=StageState.Working,
                Directory=active.Directory, AutomaticFolder=active.AutomaticFolder, Writable=true
            };
            var leaders=active.Team.Where(member=>member.Role==0).ToList();
            var workers=active.Team.Where(member=>member.Role==1).ToList();
            var reviewers=active.Team.Where(member=>member.Role==2).ToList();
            turn.Steps.AddRange(leaders.Skip(1).Select(member=>new Stage("建议",member)));
            turn.Steps.Add(new Stage("决策",leaders[0]));
            turn.Steps.AddRange(workers.Select(member=>new Stage("执行",member)));
            turn.Steps.AddRange(reviewers.Select(member=>new Stage("监督",member)));
            if (workers.Count>1 || reviewers.Count>0) turn.Steps.Add(new Stage("汇总",leaders[0]));
            if (active.Latest!=null) active.Latest.Expanded=false;
            active.Items.Add(turn);
            active.Updated=DateTime.Now.Ticks;
            sessions.Remove(active); sessions.Insert(0,active);
            active.File=null;active.MoreFiles=null;active.Draft="";
            active.Run=new CancellationTokenSource();
            SaveSoon();Redraw();FocusInput();
            RunTurn(active,turn,active.Run);
        }
        void RestoreTask(Turn turn)
        {
            if (active.Run!=null) { Notice("请先停止当前任务");return; }
            if (active.Draft!="" || active.File!=null) { Notice("请先处理输入框里的草稿");return; }
            active.Draft=turn.Prompt;
            if (turn.State==StageState.NeedsInput && turn.Steps.Any(step=>step.Attention.HasValue && step.Attention!=AlertKind.Permission))
                active.Draft+=(turn.Prompt==""?"":"\r\n\r\n")+Translate("我的补充")+"\r\n";
            active.Directory=turn.Directory;
            active.AutomaticFolder=turn.AutomaticFolder && SameFolder(turn.Directory,documentsWorkspace);
            active.SetFiles(turn.Files.Select(file=>file.Copy()));
            SaveSoon();Redraw();FocusInput();
            if (turn.State!=StageState.NeedsInput) Notice("已恢复到输入框，确认分工后可再次发送");
        }
        void StopRun()
        {
            if (active.Run==null) return;
            active.Run.Cancel();
            Notice("正在停止本轮任务…");
        }
        static string StateName(StageState state)
        {
            switch(state) {
                case StageState.Working: return "进行中";
                case StageState.Finished: return "已完成";
                case StageState.Failed: return "失败";
                case StageState.Stopped: return "已停止";
                case StageState.Skipped: return "未执行";
                case StageState.NeedsInput: return "待处理";
                default: return "等待中";
            }
        }
        static string StageInk(StageState state)
        {
            return state==StageState.Failed || state==StageState.NeedsInput?ProblemInk:state==StageState.Working?Accent:state==StageState.Finished?Secondary:Muted;
        }
        Stage LatestStep(Member member)
        {
            if (active.Latest==null) return null;
            var steps=active.Latest.Steps.Where(step=>step.Role==member.Role && step.App.Id==member.App.Id).ToArray();
            return steps.LastOrDefault(step=>step.State!=StageState.Waiting && step.State!=StageState.Skipped) ?? steps.FirstOrDefault();
        }
    }
}
