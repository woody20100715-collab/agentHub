using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;

namespace AgentHub
{
    internal partial class Desk
    {
        bool trayEnabled,closeToTray=true,hidePending,exitRequested,sessionEnding;
        readonly DispatcherTimer trayRetry=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(600) };
        int remainingAttempts;
        int taskbarCreated;
        WindowState previousState=WindowState.Normal;
        const int MenuOpen=1,MenuExit=2;
        const int TrayContext=0x7B,RightButtonUp=0x205,LeftButtonDoubleClick=0x203;
        const uint ForceTip=0x80;

        [StructLayout(LayoutKind.Sequential)]
        struct TrayLocation { public int Left,Top; }
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern int RegisterWindowMessage(string message);
        [DllImport("user32.dll")]
        static extern bool GetCursorPos(out TrayLocation point);
        [DllImport("user32.dll")]
        static extern IntPtr CreatePopupMenu();
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern bool AppendMenu(IntPtr menu,uint flags,UIntPtr command,string text);
        [DllImport("user32.dll")]
        static extern bool DestroyMenu(IntPtr menu);
        [DllImport("user32.dll")]
        static extern int TrackPopupMenuEx(IntPtr menu,uint flags,int left,int top,IntPtr owner,IntPtr parameters);
        [DllImport("user32.dll")]
        static extern bool SetForegroundWindow(IntPtr handle);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern bool PostMessage(IntPtr handle,int message,IntPtr first,IntPtr second);

        void EnableTray()
        {
            if (trayEnabled) return;
            trayEnabled=true;
            taskbarCreated=RegisterWindowMessage("TaskbarCreated");
            StateChanged+=delegate {
                if (WindowState!=WindowState.Minimized) previousState=WindowState;
            };
            trayRetry.Tick+=delegate {
                if (!KeepTrayIcon || trayActive || EnsureTrayIcon() || --remainingAttempts==0) trayRetry.Stop();
            };
            Loaded+=delegate { Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(RegisterTray)); };
            Closed+=delegate { trayRetry.Stop(); };
        }
        bool KeepTrayIcon { get { return trayEnabled && closeToTray && !closing && !sessionEnding; } }
        void RegisterTray()
        {
            if (!KeepTrayIcon || trayActive || EnsureTrayIcon()) return;
            remainingAttempts=5;
            trayRetry.Start();
        }
        void UpdateTrayPreference()
        {
            closeToTray=!closeToTray;
            if (KeepTrayIcon) RegisterTray();
            else if (visibleAlert==null) RemoveTray();
        }
        bool EnsureTrayIcon()
        {
            if (nativeSource==null || nativeSource.IsDisposed || closing || sessionEnding) return false;
            var handle=nativeSource.Handle;
            var icon=SendMessage(handle,0x007F,new IntPtr(2),IntPtr.Zero);
            if (icon==IntPtr.Zero) icon=SendMessage(handle,0x007F,new IntPtr(1),IntPtr.Zero);
            if (icon==IntPtr.Zero) icon=LoadIcon(IntPtr.Zero,new IntPtr(32512));
            var data=new NotifyData {
                Size=Marshal.SizeOf(typeof(NotifyData)),Window=handle,Id=tray.Id,
                Flags=ShowIcon|SendEvents|ShowTooltip|ForceTip,Callback=NotificationCallback,
                Icon=icon,Tip="agentHub",Text="",Title=""
            };
            if (trayActive && ShellNotify(ModifyTrayIcon,ref data)) {
                tray=data;
                return true;
            }
            alertSequence=alertSequence%65534+1;
            data.Id=alertSequence;
            trayActive=ShellNotify(AddTrayIcon,ref data);
            if (!trayActive) return false;
            tray=data;
            data.Version=4;
            modernEvents=ShellNotify(SetTrayVersion,ref data);
            return true;
        }
        void RemoveTray()
        {
            if (!trayActive) return;
            ShellNotify(RemoveTrayIcon,ref tray);
            trayActive=false;
        }
        void TaskbarRestored()
        {
            trayActive=false;
            if (!KeepTrayIcon || Dispatcher.HasShutdownStarted) return;
            Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate {
                RegisterTray();
                if (KeepTrayIcon && !trayActive && !IsVisible) RestoreWindow();
            }));
        }
        void HideToTray()
        {
            if (hidePending || !IsVisible) return;
            hidePending=true;
            Dispatcher.BeginInvoke(DispatcherPriority.Normal,new Action(delegate {
                if (!hidePending) return;
                hidePending=false;
                if (!KeepTrayIcon || exitRequested) return;
                if (!EnsureTrayIcon()) {
                    Notice("托盘图标暂时不可用，窗口将保持打开");
                    return;
                }
                if (menuLayer!=null) CloseOverlay();
                if (dictation!=null) {
                    dictation.Send=false;
                    StopVoice();
                }
                SaveNow();
                Hide();
            }));
        }
        void RestoreWindow()
        {
            if (closing || sessionEnding || Dispatcher.HasShutdownStarted) return;
            hidePending=false;
            if (!IsVisible) Show();
            if (WindowState==WindowState.Minimized) WindowState=previousState;
            Activate();
            if (nativeSource!=null && !nativeSource.IsDisposed) SetForegroundWindow(nativeSource.Handle);
        }
        void ExitApplication()
        {
            if (closing || exitRequested) return;
            hidePending=false;
            exitRequested=true;
            try { Close(); }
            finally { exitRequested=false; }
        }
        void TrayCommand(int command)
        {
            if (command==MenuOpen) RestoreWindow();
            else if (command==MenuExit) ExitApplication();
        }
        void ShowTrayMenu(IntPtr position)
        {
            if (!trayActive || closing) return;
            TrayLocation point;
            if (modernEvents && position.ToInt64()!=-1) {
                point.Left=(short)(position.ToInt64()&0xffff);
                point.Top=(short)((position.ToInt64()>>16)&0xffff);
            } else if (!GetCursorPos(out point)) return;
            IntPtr menu=CreatePopupMenu();
            if (menu==IntPtr.Zero) return;
            int command;
            var handle=tray.Window;
            try {
                AppendMenu(menu,0,new UIntPtr(MenuOpen),Translate("显示主窗口"));
                AppendMenu(menu,0x0800,UIntPtr.Zero,null);
                AppendMenu(menu,0,new UIntPtr(MenuExit),Translate("退出"));
                SetForegroundWindow(handle);
                command=TrackPopupMenuEx(menu,0x0100|0x0002|0x0020|0x0008,point.Left,point.Top,handle,IntPtr.Zero);
                PostMessage(handle,0,IntPtr.Zero,IntPtr.Zero);
            } finally { DestroyMenu(menu); }
            if (command!=0) Dispatcher.BeginInvoke(new Action(delegate { TrayCommand(command); }));
        }
    }
}
