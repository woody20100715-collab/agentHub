using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Media;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using IOPath=System.IO.Path;

namespace AgentHub
{
    internal partial class Desk
    {
        enum AlertKind { Completion, Permission, Question, ClientMessage }

        static bool CaptureUserRequest(Stage step,RunResult result)
        {
            if (result.Cancelled) return false;
            if (!result.Ok) {
                if (IsFolderError(result.Fault)) step.Attention=AlertKind.Permission;
                return false;
            } else {
                string reply=result.Text.Trim();
                int split=reply.IndexOf('\n');
                if (reply=="[[HUB:PERMISSION]]") {
                    step.Fault="客户端拒绝访问或需要额外权限。";step.Output="";
                    step.State=StageState.Failed;step.Attention=AlertKind.Permission;return true;
                }
                if (split<0) return false;
                switch (reply.Substring(0,split).Trim()) {
                    case "[[HUB:PERMISSION]]":step.Attention=AlertKind.Permission;break;
                    case "[[HUB:QUESTION]]":step.Attention=AlertKind.Question;break;
                    case "[[HUB:FEEDBACK]]":step.Attention=AlertKind.ClientMessage;break;
                    default:return false;
                }
                step.Fault=reply.Substring(split+1).Trim();
                step.Output="";
            }
            step.State=step.Attention==AlertKind.Permission?StageState.Failed:StageState.NeedsInput;
            return true;
        }
        void NotifyTurn(Session session,Turn turn)
        {
            if (turn.State==StageState.Finished) {
                RequestDesktopAlert(session,AlertKind.Completion,"本轮协作已完成","点击返回对话，查看任务结果。");
            } else if (turn.State==StageState.Failed && turn.Steps.Any(step=>step.Attention==AlertKind.Permission)) {
                RequestDesktopAlert(session,AlertKind.Permission,"工作目录访问失败","客户端无法完成本轮操作。点击查看出错的成员和原因。");
            } else if (turn.State==StageState.NeedsInput) {
                foreach (var kind in turn.Steps.Where(step=>step.Attention.HasValue).Select(step=>step.Attention.Value).Distinct()) {
                    if (kind==AlertKind.Permission)
                        RequestDesktopAlert(session,kind,"请核对操作权限","客户端需要权限才能继续。点击查看请求。");
                    else if (kind==AlertKind.Question)
                        RequestDesktopAlert(session,kind,"有客户端向你提问","点击返回对话，补充任务所需的信息。");
                    else RequestDesktopAlert(session,kind,"客户端正在征求你的意见","点击返回对话，查看并回复反馈请求。");
                }
            } else if (turn.State==StageState.Failed) {
                RequestDesktopAlert(session,AlertKind.ClientMessage,"任务执行失败","点击返回对话，查看失败原因和已完成的步骤。");
            }
        }

        sealed class DesktopAlert
        {
            public Session Conversation;
            public string Title, Message;
            public AlertTone Tone;
            public AlertKind Kind;
            public bool Played;
        }

        static bool ShouldNotify(NotificationOptions options,AlertKind kind,bool focused)
        {
            switch (kind) {
                case AlertKind.Completion:
                    return options.Completion==CompletionMode.Always ||
                        (options.Completion==CompletionMode.Unfocused && !focused);
                case AlertKind.Permission:return options.Permissions;
                case AlertKind.Question:return options.Questions;
                case AlertKind.ClientMessage:return options.ClientMessages;
                default:return false;
            }
        }
        void RequestDesktopAlert(Session session,AlertKind kind,string title,string message)
        {
            if (closing || (!IsVisible && !KeepTrayIcon) || !sessions.Contains(session)) return;
            if (!ShouldNotify(notificationOptions,kind,IsVisible && IsActive && WindowState!=WindowState.Minimized)) return;
            desktopQueue.Enqueue(new DesktopAlert {
                Conversation=session,Kind=kind,Title="agentHub · "+Translate(title),Message=Translate(message),Tone=notificationOptions.Tone
            });
            ShowNextAlert();
        }

        [DllImport("winmm.dll",CharSet=CharSet.Unicode)]
        static extern bool PlaySound(string sound,IntPtr module,uint flags);

        static void PreviewTone(AlertTone tone)
        {
            if (tone==AlertTone.Silent) {
                PlaySound(null,IntPtr.Zero,0);
                return;
            }
            string name=tone==AlertTone.Ding?"ding.wav":tone==AlertTone.Chimes?"chimes.wav":tone==AlertTone.Chord?"chord.wav":"notify.wav";
            string path=IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"Media",name);
            if (!File.Exists(path) || !PlaySound(path,IntPtr.Zero,0x00020003)) SystemSounds.Asterisk.Play();
        }

        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct NotifyData
        {
            public int Size;
            public IntPtr Window;
            public uint Id,Flags,Callback;
            public IntPtr Icon;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)]
            public string Tip;
            public uint State,StateMask;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)]
            public string Text;
            public uint Version;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=64)]
            public string Title;
            public uint InfoFlags;
            public Guid Guid;
            public IntPtr BalloonIcon;
        }
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,EntryPoint="Shell_NotifyIconW",ExactSpelling=true)]
        static extern bool ShellNotify(uint operation,ref NotifyData data);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr handle,int message,IntPtr param,IntPtr extra);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern IntPtr LoadIcon(IntPtr module,IntPtr name);

        const int NotificationCallback=0x8000+193;
        const uint AddTrayIcon=0,ModifyTrayIcon=1,RemoveTrayIcon=2,SetTrayVersion=4;
        const uint SendEvents=1,ShowIcon=2,ShowTooltip=4,ShowBalloon=16;
        const uint UserIcon=4,NoSound=16,LargeIcon=32,RespectQuietTime=128;
        const int BalloonShow=0x402,BalloonHide=0x403,BalloonTimeout=0x404,BalloonClick=0x405;
        const int IconSelect=0x400,IconKeySelect=0x401,LeftButtonUp=0x202;
        readonly Queue<DesktopAlert> desktopQueue=new Queue<DesktopAlert>();
        readonly DispatcherTimer notificationExpiry=new DispatcherTimer { Interval=TimeSpan.FromSeconds(35) };
        DesktopAlert visibleAlert;
        NotifyData tray;
        bool trayActive,modernEvents;
        uint alertSequence;

        void PrepareNotifications()
        {
            notificationExpiry.Tick+=delegate { EndDesktopAlert(); };
            Closed+=delegate { desktopQueue.Clear();EndDesktopAlert();RemoveTray(); };
        }
        void ShowNextAlert()
        {
            if (closing || visibleAlert!=null || nativeSource==null || nativeSource.IsDisposed) return;
            while (desktopQueue.Count>0) {
                var alert=desktopQueue.Dequeue();
                if (alert.Conversation.Archived || !sessions.Contains(alert.Conversation) ||
                    !ShouldNotify(notificationOptions,alert.Kind,IsVisible && IsActive && WindowState!=WindowState.Minimized)) continue;
                alert.Tone=notificationOptions.Tone;
                visibleAlert=alert;
                if (EnsureTrayIcon()) {
                    var data=tray;
                    data.Flags=ShowBalloon;
                    data.Version=0;
                    data.Title=alert.Title;
                    data.Text=alert.Message;
                    data.BalloonIcon=SendMessage(data.Window,0x007F,new IntPtr(1),IntPtr.Zero);
                    data.InfoFlags=UserIcon|RespectQuietTime|(data.BalloonIcon==IntPtr.Zero?0u:LargeIcon)|
                        (alert.Tone==AlertTone.Default?0u:NoSound);
                    if (ShellNotify(ModifyTrayIcon,ref data)) {
                        notificationExpiry.Start();
                        return;
                    }
                }
                Notice(alert.Title);
                EndDesktopAlert();
                return;
            }
        }
        void EndDesktopAlert()
        {
            notificationExpiry.Stop();
            visibleAlert=null;
            if (!KeepTrayIcon) RemoveTray();
            if (!closing && desktopQueue.Count>0) Dispatcher.BeginInvoke(new Action(ShowNextAlert));
        }
        void HandleNotificationCallback(IntPtr wparam,IntPtr lparam)
        {
            var item=visibleAlert;
            if (!trayActive || closing) return;
            long data=lparam.ToInt64();
            uint id=modernEvents?(uint)((data>>16)&65535):(uint)wparam.ToInt64();
            if (tray.Id!=id) return;
            int action=(int)(data&65535);
            if (action==TrayContext || (!modernEvents && action==RightButtonUp)) {
                Dispatcher.BeginInvoke(new Action(delegate { ShowTrayMenu(wparam); }));
                return;
            }
            if (action==IconSelect || action==IconKeySelect || action==LeftButtonDoubleClick ||
                (!modernEvents && action==LeftButtonUp)) {
                Dispatcher.BeginInvoke(new Action(RestoreWindow));
                return;
            }
            if (item==null) return;
            if (action==BalloonShow) {
                if (!item.Played && item.Tone!=AlertTone.Default && item.Tone!=AlertTone.Silent &&
                    notificationOptions.Tone==item.Tone) PreviewTone(item.Tone);
                item.Played=true;
                return;
            }
            bool select=action==BalloonClick;
            if (select || action==BalloonHide || action==BalloonTimeout) {
                EndDesktopAlert();
                if (select) Dispatcher.BeginInvoke(new Action(delegate { OpenAlertConversation(item.Conversation); }));
            }
        }
        void OpenAlertConversation(Session session)
        {
            if (closing) return;
            RestoreWindow();
            if (!sessions.Contains(session)) { Notice("这条对话已删除");return; }
            if (modalLayer.IsVisible) { Notice(Message("请先处理弹窗，再查看「{0}」",LimitText(SessionTitle(session),17)));return; }
            if (session.Archived) { OpenPreferences("已归档的聊天");return; }
            if (showingPreferences) ReturnHome();
            Pick(session);
            FocusInput();
        }
    }
}
