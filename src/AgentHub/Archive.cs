using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace AgentHub
{
    internal partial class Desk
    {
        TextBox archiveQuery;

        static bool HasArchiveContent(Session chat)
        {
            return chat.Items.Count>0 || chat.File!=null || !String.IsNullOrWhiteSpace(chat.Draft);
        }

        void ArchiveChat(Session chat)
        {
            if (chat.Tabs.Dirty) { Notice("请先保存或放弃当前编辑");return; }
            if (chat.Archived || !sessions.Contains(chat)) return;
            if (chat.Run!=null) { Notice("请等任务完成或停止后再归档");return; }
            if (dictation!=null && dictation.Owner==chat) { Notice("请先结束听写再归档");return; }
            if (!HasArchiveContent(chat)) { Notice("空对话无法归档");return; }
            bool current=active==chat;
            chat.ArchivedAtUtc=DateTime.UtcNow.Ticks;
            EnsureActiveChat();
            var replacement=active;
            SaveSoon();
            Redraw();
            ActionNotice("对话已归档","撤销",delegate {
                if (!chat.Archived || !sessions.Contains(chat)) return;
                chat.ArchivedAtUtc=0;
                SaveSoon();
                if (current && active==replacement && dictation==null) Pick(chat);
                else Redraw();
            });
        }
        void OpenRestoredChat(Session chat)
        {
            if (!sessions.Contains(chat) || chat.Archived) return;
            if (showingPreferences) ReturnHome();
            Pick(chat);
            FocusInput();
        }
        void RestoreChat(Session chat,Action refresh)
        {
            if (!chat.Archived || !sessions.Contains(chat)) return;
            chat.ArchivedAtUtc=0;
            SaveSoon();
            if (refresh==null) { OpenRestoredChat(chat);return; }
            refresh();
            ActionNotice("已取消归档","打开对话",delegate { OpenRestoredChat(chat); });
        }
        static string ArchiveTime(Session chat)
        {
            var local=new DateTime(chat.ArchivedAtUtc,DateTimeKind.Utc).ToLocalTime();
            var culture=CultureInfo.GetCultureInfo(EffectiveInterfaceLanguage());
            if (local.Date==DateTime.Today || local.Date==DateTime.Today.AddDays(-1))
                return Translate(local.Date==DateTime.Today?"今天":"昨天")+" "+local.ToString("HH:mm",culture);
            bool sameYear=local.Year==DateTime.Today.Year;
            string pattern=languageColumn==1?(sameYear?"MMM d HH:mm":"MMM d, yyyy"):
                languageColumn==3?(sameYear?"M월 d일 HH:mm":"yyyy년 M월 d일"):(sameYear?"M月d日 HH:mm":"yyyy年M月d日");
            return local.ToString(pattern,culture);
        }
        static string ArchiveTitle(Session chat)
        {
            if (chat.Name!="新建对话" || chat.Items.Count!=0) return chat.Name;
            if (!String.IsNullOrWhiteSpace(chat.Draft)) {
                string firstLine=chat.Draft.Trim().Split('\r','\n')[0];
                var line=new StringInfo(firstLine);
                return line.LengthInTextElements>50?line.SubstringByTextElements(0,50)+"…":firstLine;
            }
            return chat.File==null?chat.Name:chat.File.Name;
        }
        static string ArchiveDetails(Session chat)
        {
            string status=chat.Items.Count>0?Message("{0} 轮对话",chat.Items.Count):"";
            if (chat.File!=null || !String.IsNullOrEmpty(chat.Draft))
                status+=(status==""?"":" · ")+Translate("有草稿");
            return Message("{0} 归档",ArchiveTime(chat))+(status==""?"":"  ·  "+status);
        }
        void PreviewArchivedChat(Session chat)
        {
            var body=Stack(Label(ArchiveDetails(chat),12.5,Muted));
            Action<string,string,AttachmentSet> add=delegate(string who,string text,AttachmentSet attachments) {
                body.Children.Add(Space(Label(who,13,Secondary,true),0,18,0,4));
                if (!String.IsNullOrEmpty(text)) body.Children.Add(SelectableText(text,14,TextInk,22));
                if (attachments!=null) foreach (var file in attachments.Files)
                    body.Children.Add(Space(RawLabel(file.Name,13,Muted),0,3));
            };
            foreach (var turn in chat.Items) {
                add("你",turn.Prompt,turn);
                if (!String.IsNullOrEmpty(turn.Answer)) add("agentHub",ReplyPreview(turn.Answer),null);
                if (!String.IsNullOrEmpty(turn.Fault)) add("任务提示",turn.Fault,null);
            }
            if (!String.IsNullOrEmpty(chat.Draft) || chat.File!=null) add("未发送的草稿",chat.Draft,chat);
            else if (chat.Items.Count==0) body.Children.Add(Space(Label("这条对话还没有消息",14,Muted),0,20));
            var open=Press("取消归档并打开",delegate { RestoreChat(chat,null); },true);
            var close=Press("关闭",CloseOverlay);
            var export=Press("导出对话",delegate { CloseOverlay();ExportChats(chat); },false,"outbox");
            export.IsEnabled=HasArchiveContent(chat);
            Dialog(ArchiveTitle(chat),body,Pair(LeftOf(export),Row(close,Space(open,9))),Math.Min(634,WindowWidth-48),null,true);
        }
        FrameworkElement ArchivedRow(Session chat,Action refresh)
        {
            string title=ArchiveTitle(chat);
            var text=Stack(RawLabel(title,13.5,TextInk,true),Space(Label(ArchiveDetails(chat),12.5,Muted),0,4));
            var preview=Btn(Prefix(Space(Icon("chat",17,Secondary),0,0,12),text),
                delegate { PreviewArchivedChat(chat); },56,0,null,12);
            preview.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            preview.Padding=Inset(9,0);
            AutomationProperties.SetName(preview,Message("查看归档对话 {0}",title));
            preview.ToolTip=Translate("查看聊天记录");
            var restore=Press("取消归档",delegate { RestoreChat(chat,refresh); },false,null,31);
            var remove=ActionIcon("trash","删除对话",delegate {
                DeleteDialog(chat,delegate { refresh();Notice("对话已删除"); });
            },31,16,Muted);
            AutomationProperties.SetHelpText(restore,title);
            AutomationProperties.SetHelpText(remove,title);
            return Stack(Space(Pair(Space(preview,0,0,12),Row(restore,Space(remove,8))),0,6,0,6),Rule());
        }
        static FrameworkElement ArchiveEmpty(bool searching)
        {
            var symbol=Box(Tint,25,null,Icon(searching?"search":"archive",23,Secondary,1.7));
            symbol.Width=symbol.Height=50;
            var title=Label(searching?"没有匹配的聊天":"还没有归档的聊天",15,TextInk,true);
            var hint=Label(searching?"换个关键词，或清空搜索条件。":"点击有内容的对话旁的「…」，选择「归档」。",13,Muted);
            return Space(CenterOf(Stack(CenterOf(symbol),Space(CenterOf(title),0,14),Space(CenterOf(hint),0,6))),0,64);
        }
        void ArchivePreferences(StackPanel panel)
        {
            panel.Children.Add(Subtitle("归档后，聊天会从侧栏隐藏。取消归档即可恢复。"));
            var query=archiveQuery=new TextBox { MaxLength=100 };
            var search=Field(query,"搜索标题、消息或草稿","search");
            query.Padding=Gap(0,0,26);
            var clear=ActionIcon("close","清空归档搜索",delegate { query.Clear();query.Focus(); },25,15,Muted);
            search.Children.Add(RightOf(Space(clear,0,0,8)));
            var count=Label("",13,Muted);
            var tools=Pair(search,Space(count,16));
            panel.Children.Add(Space(tools,0,23,0,13));
            var list=Stack();
            panel.Children.Add(list);
            int visible=30;
            Session first=null;
            Action refresh=null;
            refresh=delegate {
                var all=sessions.Where(chat=>chat.Archived).OrderByDescending(chat=>chat.ArchivedAtUtc).ToArray();
                string phrase=query.Text.Trim();
                var matches=all.Where(chat=>MatchesChat(chat,phrase)).ToArray();
                first=matches.FirstOrDefault();
                list.Children.Clear();
                tools.Visibility=all.Length==0?Visibility.Collapsed:Visibility.Visible;
                clear.Visibility=query.Text.Length==0?Visibility.Collapsed:Visibility.Visible;
                count.Text=phrase==""?Message("共 {0} 条记录",all.Length):Message("{0} / {1} 条记录",matches.Length,all.Length);
                if (matches.Length==0) { list.Children.Add(ArchiveEmpty(all.Length>0));return; }
                list.Children.Add(Rule());
                foreach (var item in matches.Take(visible)) list.Children.Add(ArchivedRow(item,refresh));
                if (matches.Length>visible)
                    list.Children.Add(Space(CenterOf(Press("显示更多",delegate { visible+=30;refresh(); },false,null,32)),0,14));
            };
            query.TextChanged+=delegate { visible=30;refresh(); };
            query.PreviewKeyDown+=delegate(object sender,KeyEventArgs args) {
                if (args.Key==Key.Enter && first!=null) { args.Handled=true;PreviewArchivedChat(first); }
            };
            refresh();
        }
    }
}
