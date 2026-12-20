using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using IOPath=System.IO.Path;

namespace AgentHub
{
    internal partial class Desk
    {
        sealed class AccessView
        {
            public AccessBatch Batch;
            public Session Session;
            public string Message="";
            public StackPanel List;
            public TextBlock Summary;
            public Button Confirm,Back,Change;
        }
        CancellationTokenSource folderChecking;
        AccessView accessView;
        void CancelFolderCheck()
        {
            accessView=null;
            if (folderChecking!=null) folderChecking.Cancel();
        }
        static ProcessStartInfo FolderConsole(Client client,Installation install,string path)
        {
            if (!install.Ready || !File.Exists(install.Program)) throw new IOException("请先检查后台入口。");
            var command=new ProcessStartInfo {
                FileName=install.Program,WorkingDirectory=path,UseShellExecute=true,WindowStyle=ProcessWindowStyle.Normal
            };
            if (install.DesktopDsh) {
                command.FileName=IOPath.Combine(IOPath.GetDirectoryName(install.Program),@"resources\runtime\cli\bin\dsh.cmd");
                if (!File.Exists(command.FileName)) throw new IOException("未找到 DSH 交互命令。");
                command.Arguments="tui";
            } else {
                string arguments=install.Entry==""?"":QuoteArg(install.Entry)+" ";
                if (client.Kind=="codex") arguments+="--cd "+QuoteArg(path);
                if (client.Kind=="zcode") arguments+="tui --cwd "+QuoteArg(path);
                if (client.Kind=="dsh") arguments+="tui";
                command.Arguments=arguments.Trim();
            }
            return command;
        }
        void OpenFolderConsole(AccessView view,AccessItem item)
        {
            if (view!=accessView || folderChecking!=null) return;
            try {
                var batch=view.Batch;
                string issue;
                if (!ReadyFolder(batch.Requested,batch.Automatic,true,out issue)) { Notice(issue);return; }
                using (var target=new BoundFolder(batch.Requested)) {
                    if ((batch.FolderId!="" && !target.Matches(batch.Path,batch.FolderId)) ||
                        (batch.FolderId=="" && !SameFolder(target.Path,batch.Requested))) {
                        Notice("目录已变化，请重新选择工作文件夹");return;
                    }
                    var client=Detect(item.App);
                    if (!client.Ready) { Notice("请先检查客户端安装和后台入口");return; }
                    var start=FolderConsole(item.App,client,target.Path);
                    using (var process=Process.Start(start)) { }
                    item.State=0;item.Checked="";item.Note="";
                    view.Batch.Expires=DateTime.MinValue;
                    view.Message=Message("在 {0} 中核对并确认该目录后，再回来重新检查。",item.App.Name);
                    RenderAccess(view);
                }
            } catch (Exception) { Notice("未能打开客户端。请在客户端中手动打开并确认工作文件夹。"); }
        }
        void ShowFolderAccess()
        {
            if (folderChecking!=null || checking!=null) { Notice("请等当前检查结束");return; }
            if (active.Run!=null || !ValidateWorkspace()) return;
            if (active.Directory=="") { Notice("临时文件夹会在每轮发送时单独创建");return; }
            var batch=new AccessBatch(active);
            try {
                if (Directory.Exists(batch.Requested)) {
                    using (var resolved=new BoundFolder(batch.Requested)) {
                        batch.Path=resolved.Path;batch.FolderId=resolved.Id;
                        if (!CanWriteHere(resolved.Path)) { Notice("请选择本地项目子目录");return; }
                    }
                }
            } catch (Exception error) { Notice(SafeNote(error.Message));return; }
            var view=new AccessView { Session=active,Batch=batch,List=Stack(),Summary=Body("",12.5,Muted,19) };
            var path=Body(batch.Path==""?batch.Requested:batch.Path,13.5,TextInk,21);
            var location=Box(Subtle,12,BorderLine,Prefix(Space(Icon("folder",17,Secondary),0,0,10),path));
            location.Padding=Inset(13,10);
            string help="这是独立的读写测试，发送任务时不会执行。测试会创建并清理临时文件，可能消耗客户端额度。";
            var content=Stack(location,Space(Body(help,12.5,Secondary,20),0,9),Space(view.List,0,14),
                Space(view.Summary,0,6));
            view.Confirm=Press(Translate("权限检查"),delegate {
                if (folderChecking!=null) return;
                if (view.Batch.ReadyFor(view.Session)) { CloseOverlay();return; }
                VerifyFolder(view);
            },true);
            view.Back=Press("取消",delegate {
                if (folderChecking!=null) folderChecking.Cancel();
                else CloseOverlay();
            });
            var change=view.Change=Press("更换文件夹",delegate { if (folderChecking==null) WorkspaceOptions(); },false,"folder",32);
            var footer=Pair(LeftOf(change),Row(view.Back,Space(view.Confirm,8)));
            Dialog(Translate("权限检查"),content,footer,606);
            accessView=view;
            VerifyFolder(view);
        }
        void RenderAccess(AccessView view)
        {
            if (view!=accessView || closing) return;
            var batch=view.Batch;
            bool busy=folderChecking!=null;
            int passed=batch.Items.Count(item=>item.State==1);
            int failed=batch.Items.Count(item=>item.State==-1);
            view.List.Children.Clear();
            foreach (var item in batch.Items) {
                string status=item.State==1?Translate(item.Status):item.State==-1?Translate("未通过"):item.State==2?Translate("检查中…"):Translate("待检查");
                var statusText=Label(status,12.5,item.State==1?Passed:item.State==-1?ProblemInk:Muted,true);
                bool login=item.State==-1 && CanSignIn(item.App) && item.Note.Contains("后台未登录");
                var open=Press(login?"去登录":"去确认",delegate {
                    if (login) {
                        var profile=view.Session.Team.FirstOrDefault(person=>person.App.Id==item.App.Id);
                        if (profile!=null) OpenSignIn(profile.App);
                    } else OpenFolderConsole(view,item);
                },false,null,29);
                open.Padding=Inset(10,0);open.IsEnabled=!busy;
                AutomationProperties.SetName(open,Message(login?"登录 {0} 后台":"在 {0} 中确认文件夹",item.App.Name));
                if (item.State!=-1 || busy || TextOnly(item.App.Kind,item.Write)) open.Visibility=Visibility.Collapsed;
                string permission=Translate(item.Write?"读写":"只读")+(item.CwdConfirmed?" · "+Translate("目录一致"):"");
                var identity=Stack(RawLabel(item.App.Name,13.5,TextInk,true),
                    Space(Label(RoleTitle(item.Role)+" · "+permission+" · "+OptionsLabel(item.App),12,Muted),0,2));
                var header=Pair(Prefix(Space(Logo(item.App.Kind,24),0,0,10),identity),Row(statusText,Space(open,12)));
                var body=Stack(header);
                if (item.State==-1) body.Children.Add(Space(Body(item.Note,12.5,ProblemInk,19),0,6));
                var row=Box(Subtle,12,BorderLine,body);
                row.Padding=Inset(12,9);view.List.Children.Add(Space(row,0,0,0,6));
            }
            bool complete=passed==batch.Items.Count && batch.Expires>DateTime.UtcNow;
            string confirm=complete?"完成":"重新检查";
            view.Confirm.Content=Label(confirm,13.5,OnAccent,true);
            AutomationProperties.SetName(view.Confirm,Translate(confirm));
            view.Confirm.IsEnabled=view.Change.IsEnabled=!busy;
            view.Confirm.Visibility=view.Change.Visibility=busy?Visibility.Collapsed:Visibility.Visible;
            string cancel=busy?"停止检查":"关闭";
            view.Back.Visibility=complete && !busy?Visibility.Collapsed:Visibility.Visible;
            view.Back.Content=Label(cancel,13.5,Secondary,true);
            AutomationProperties.SetName(view.Back,Translate(cancel));
            view.Summary.Text=view.Message!=""?Translate(view.Message):busy?Translate("权限检查")+"  "+passed+" / "+batch.Items.Count+"  ·  "+Translate("不发送草稿"):
                failed>0?Message("有 {0} 个客户端未通过。可查看原因或重新检查。",failed):
                complete?Translate("本次权限检查通过，所有成员均可按所选方式访问目录。"):
                Translate("可重新检查，或更换工作文件夹。");
            view.Summary.Foreground=Paint(failed>0?ProblemInk:complete?Passed:Secondary);
        }
        async void VerifyFolder(AccessView view)
        {
            if (folderChecking!=null || view!=accessView || active!=view.Session || !view.Batch.SameTeam(active)) return;
            var source=folderChecking=new CancellationTokenSource();
            var batch=view.Batch;
            view.Message="";
            foreach (var pending in batch.Items.Where(item=>item.State!=1)) {
                pending.State=0;pending.Note="";
            }
            RenderAccess(view);
            try {
                string issue;
                if (!ReadyFolder(batch.Requested,batch.Automatic,true,out issue)) { view.Message=issue;return; }
                using (var root=new BoundFolder(batch.Requested)) {
                    if ((batch.FolderId!="" && !root.Matches(batch.Path,batch.FolderId)) ||
                        (batch.FolderId=="" && !SameFolder(batch.Requested,root.Path)) || !CanWriteHere(root.Path)) {
                        view.Message="实际目录已变化，请关闭窗口并重新选择工作文件夹。";return;
                    }
                    batch.Path=root.Path;batch.FolderId=root.Id;
                    await CheckAccessBatch(batch,source.Token,delegate { RenderAccess(view); });
                    source.Token.ThrowIfCancellationRequested();
                    if (view!=accessView || active!=view.Session || closing) return;
                    if (!batch.ReadyFor(active) && batch.Items.All(item=>item.State==1)) view.Message="工作目录或团队配置已变化，请重新检查。";
                }
            } catch (OperationCanceledException) { view.Message="已停止检查，暂未发送任务。"; }
              catch (Exception error) { view.Message=Translate("检查未完成。")+SentenceGap+Translate(SafeNote(error.GetBaseException().Message)); }
            finally {
                if (source.IsCancellationRequested) {
                    batch.Expires=DateTime.MinValue;
                    view.Message="权限检查已停止，未发送任务。";
                }
                folderChecking=null;source.Dispose();
                if (view==accessView && !closing) RenderAccess(view);
                CheckForShutdown();
            }
        }
    }
}
