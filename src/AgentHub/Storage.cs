using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Threading;
using IOPath=System.IO.Path;

namespace AgentHub
{
    internal partial class Desk
    {
        sealed class Store
        {
            public int Format=1, Selected, Theme;
            public bool SendOnEnter, ShowModel, ReduceMotion, Graph, HideSidebar;
            public List<Client> Profiles;
            public List<Session> Chats;
            public NotificationOptions Notifications=new NotificationOptions();
            public Dictionary<string,StoredShortcut> Shortcuts;
            public string PreferredFolder, VoiceLanguage,ExportFolder,AppLanguage;
            public bool VoicePreload=true,LaunchEnabled=true;
            public bool CloseToTray=true;
            public int PhotoTransparency=DefaultPhotoTransparency;
        }
        readonly DispatcherTimer saveTimer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(490) };
        string statePath="",loadWarning="";
        bool closing, reportedWriteError, finishScheduled;
        Task lastSave=Task.FromResult(0);
        static JavaScriptSerializer Serializer()
        {
            return new JavaScriptSerializer { MaxJsonLength=64*1024*1024, RecursionLimit=50 };
        }
        static byte[] Protect(byte[] plain)
        {
            return ProtectedData.Protect(plain,null,DataProtectionScope.CurrentUser);
        }
        static byte[] Unprotect(byte[] encrypted)
        {
            return ProtectedData.Unprotect(encrypted,null,DataProtectionScope.CurrentUser);
        }
        void LoadLocalState(string folder)
        {
            saveTimer.Tick+=delegate { SaveNow(); };
            if (!String.IsNullOrEmpty(folder)) {
                statePath=IOPath.Combine(folder,"hub-v1.dat");
                if (File.Exists(statePath)) {
                    try {
                        var data=Serializer().Deserialize<Store>(Encoding.UTF8.GetString(Unprotect(File.ReadAllBytes(statePath))));
                        if (data==null || data.Format!=1 || data.Chats==null) throw new InvalidDataException();
                        data.Profiles=MergeCatalog(data.Profiles);
                        var lookup=data.Profiles.ToDictionary(item=>item.Id);
                        preferredFolder=data.PreferredFolder??"";
                        exportFolder=data.ExportFolder??"";
                        voiceLanguage=String.IsNullOrEmpty(data.VoiceLanguage)?"auto":data.VoiceLanguage;
                        interfaceLanguage=NormalizeInterfaceLanguage(data.AppLanguage);
                        voicePreload=data.VoicePreload;
                        launchEnabled=data.LaunchEnabled;
                        closeToTray=data.CloseToTray;
                        photoTransparency=Math.Max(0,Math.Min(100,data.PhotoTransparency));
                        foreach (var chat in data.Chats) {
                            RestoreWorkspace(chat,data.PreferredFolder==null);
                            foreach (var member in chat.Team) member.App=lookup[member.App.Id];
                            chat.Team=chat.Team.OrderBy(member=>member.Role).ToArray();
                            if (chat.Updated<=0 || chat.Updated>DateTime.MaxValue.Ticks) chat.Updated=DateTime.Now.Ticks;
                            if (chat.ArchivedAtUtc<0 || chat.ArchivedAtUtc>DateTime.MaxValue.Ticks) chat.ArchivedAtUtc=0;
                            foreach (var turn in chat.Items.Where(item=>item.Running)) {
                                turn.State=StageState.Stopped;
                                turn.Fault="上次运行已中断，未自动重试。请先核对已完成的步骤。";
                                foreach (var stage in turn.Steps) {
                                    if (stage.State==StageState.Working) stage.State=StageState.Stopped;
                                    if (stage.State==StageState.Waiting) stage.State=StageState.Skipped;
                                }
                            }
                        }
                        clients.Clear();clients.AddRange(data.Profiles);
                        sessions.AddRange(data.Chats);
                        foreach (var chat in sessions)
                            if (!ValidTeam(chat.Team)) { chat.Team=Defaults();chat.Manual=false; }
                        if (sessions.Count>0) active=sessions[Math.Max(0,Math.Min(data.Selected,sessions.Count-1))];
                        themeMode=data.Theme==1 || data.Theme==2?data.Theme:0;
                        darkTheme=themeMode==0?ReadWindowsTheme():themeMode==2;
                        enterSends=data.SendOnEnter; displayModel=data.ShowModel; reducedMotion=data.ReduceMotion;
                        showGraph=data.Graph;sidebarHidden=data.HideSidebar;
                        notificationOptions=data.Notifications??new NotificationOptions();
                        notificationOptions.Validate();
                        LoadShortcuts(data.Shortcuts);
                    } catch (Exception) {
                        sessions.Clear();active=null;preferredFolder="";
                        loadWarning="未能读取本地记录。为保留原文件，本次不会覆盖它。";
                        statePath="";
                    }
                }
            }
            EnsureActiveChat();
        }
        void SaveSoon()
        {
            if (closing || statePath=="") return;
            saveTimer.Stop();saveTimer.Start();
        }
        void SaveNow()
        {
            saveTimer.Stop();
            if (statePath=="" || active==null) return;
            if (writingImport) { SaveSoon();return; }
            try { QueueStateSave(sessions,active,true); }
            catch (Exception) { SaveWarning(); }
        }
        Task<bool> QueueStateSave(List<Session> chats,Session selected,bool notify)
        {
            var store=new Store {
                Profiles=clients,Chats=chats,Selected=chats.IndexOf(selected),Theme=themeMode,Notifications=notificationOptions,
                Shortcuts=SaveShortcuts(),LaunchEnabled=launchEnabled,CloseToTray=closeToTray,
                PhotoTransparency=photoTransparency,
                PreferredFolder=preferredFolder,ExportFolder=exportFolder,VoiceLanguage=voiceLanguage,AppLanguage=interfaceLanguage,VoicePreload=voicePreload,
                SendOnEnter=enterSends,ShowModel=displayModel,ReduceMotion=reducedMotion,Graph=showGraph,HideSidebar=sidebarHidden
            };
            string plain=Serializer().Serialize(store);
            string destination=statePath;
            var pending=lastSave.ContinueWith(delegate(Task previous) {
                try {
                    byte[] protectedState=Protect(new UTF8Encoding(false).GetBytes(plain));
                    string temp=destination+"."+Guid.NewGuid().ToString("N")+".tmp";
                    Directory.CreateDirectory(IOPath.GetDirectoryName(destination));
                    try {
                        File.WriteAllBytes(temp,protectedState);
                        if (File.Exists(destination)) File.Replace(temp,destination,null);
                        else File.Move(temp,destination);
                    } finally {
                        if (File.Exists(temp)) File.Delete(temp);
                    }
                    return true;
                } catch (Exception) {
                    if (notify && !Dispatcher.HasShutdownStarted) Dispatcher.BeginInvoke(new Action(SaveWarning));
                    return false;
                }
            },TaskScheduler.Default);
            lastSave=pending;
            return pending;
        }
        void SaveWarning()
        {
            if (reportedWriteError) return;
            reportedWriteError=true;
            Notice("无法保存本地记录，请检查磁盘空间和写入权限");
        }
        void OnDeskClosing(object sender,CancelEventArgs args)
        {
            if (KeepTrayIcon && !exitRequested) {
                args.Cancel=true;
                HideToTray();
                return;
            }
            hidePending=false;
            StopOpening();
            if (!closing && !sessionEnding && !allowDiscardFiles && sessions.Any(chat=>chat.Tabs.Dirty)) {
                args.Cancel=true;
                Dispatcher.BeginInvoke(new Action(delegate {
                    if (closing) return;
                    RestoreWindow();
                    CheckUnsavedFiles();
                }));
                return;
            }
            if (photoBusy) { args.Cancel=true;closeAfterPhoto=true;return; }
            if (transferBusy) { args.Cancel=true;closeAfterTransfer=true;return; }
            closing=true;
            ShutDownVoice();
            CancelProof();
            CancelFolderCheck();
            CancelModels();
            saveTimer.Stop();
            if (checking!=null || folderChecking!=null || sessions.Any(session=>session.Run!=null)) {
                args.Cancel=true;
                if (checking!=null) checking.Cancel();
                foreach (var session in sessions) if (session.Run!=null) session.Run.Cancel();
                IsEnabled=false;
                Notice("正在停止后台任务并保存…");
                return;
            }
            SaveNow();
            lastSave.GetAwaiter().GetResult();
            DetachTabs();
            foreach (var book in fileBooks.Values) book.Flush();
        }
        void CheckForShutdown()
        {
            if (closing && !finishScheduled && checking==null && folderChecking==null && !sessions.Any(session=>session.Run!=null)) {
                finishScheduled=true;
                Dispatcher.BeginInvoke(new Action(Close));
            }
        }
    }
}
