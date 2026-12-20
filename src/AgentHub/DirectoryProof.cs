using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace AgentHub
{
    internal partial class Desk
    {
        sealed class ProofRow
        {
            public Client Client;
            public TextBlock Status,Details;
            public bool Passed;
        }
        sealed class ProofPanel
        {
            public readonly List<ProofRow> Rows=new List<ProofRow>();
            public string Selected,Path,Identity;
            public Button Test,Stop;
            public TextBlock Summary;
        }
        ProofPanel proofPanel;
        void CancelProof()
        {
            if (proofPanel==null) return;
            proofPanel=null;
            if (folderChecking!=null) folderChecking.Cancel();
        }
        void ShowDirectoryProof()
        {
            if (checking!=null || folderChecking!=null || active.Run!=null) { Notice("请等当前任务或检查结束");return; }
            string issue;
            if (active.Directory=="" || !ReadyFolder(active.Directory,active.AutomaticFolder,true,out issue)) {
                Notice("请先选择可用的本地项目文件夹");return;
            }
            var panel=new ProofPanel {Selected=active.Directory};
            try {
                using (var binding=new BoundFolder(active.Directory)) {
                    if (!CanWriteHere(binding.Path)) { Notice("请先选择本地项目子目录");return; }
                    panel.Path=binding.Path;panel.Identity=binding.Id;
                }
            } catch (Exception error) { Notice(SafeNote(error.Message));return; }
            var path=Body(panel.Path,13.5,TextInk,21);
            var browse=Press("打开目录",delegate { ExploreWorkPath(panel.Path,panel.Identity); },false,null,30);
            browse.Padding=Inset(11,0);
            var location=Box(Subtle,12,BorderLine,Pair(Prefix(Space(Icon("folder",17,Secondary),0,0,10),path),Space(browse,10)));
            location.Padding=Gap(13,11,10,11);
            var stack=Stack(location);
            stack.Children.Add(Space(Body("两个客户端分别通过本地回调试写临时文件，中枢核对位置后清理。不会发送当前草稿或附件。",12.5,Secondary,20),0,10,0,14));
            foreach (string kind in new[]{"claude-desktop","workbuddy"}) {
                var members=active.Team.Where(person=>person.App.Kind==kind).Select(person=>person.Resolve()).ToList();
                if (members.Count==0) members.Add(clients.First(app=>app.Id==kind).Copy());
                foreach (var client in members) {
                    var row=new ProofRow {Client=client,Status=Label("等待中",12.5,Muted,true),Details=Body("",12.5,Muted,19)};
                    panel.Rows.Add(row);
                    var mark=Pair(RawLabel(client.Name,14,TextInk,true),row.Status);
                    var info=Stack(mark,Space(row.Details,0,3));
                    var card=Box(Subtle,12,BorderLine,Prefix(Space(Logo(kind,25),0,0,11),info));
                    card.Padding=Inset(14,11);
                    stack.Children.Add(Space(card,0,0,0,7));
                }
            }
            panel.Summary=Body("",12.5,Secondary,19);
            stack.Children.Add(Space(panel.Summary,0,5));
            stack.Children.Add(Space(Body("此结果仅确认后台目录和本地试写。登录状态与正式任务中的文件写入会单独显示。",12,Muted,18),0,5));
            panel.Test=Press("重新验证",delegate { StartProof(panel); },false,"reload",32);
            panel.Stop=Press("停止验证",delegate {
                if (folderChecking!=null) folderChecking.Cancel();
                else CloseOverlay();
            },true);
            Dialog("验证写入目录",stack,Pair(LeftOf(panel.Test),panel.Stop),590);
            proofPanel=panel;
            StartProof(panel);
        }
        async Task VerifyProofRow(ProofPanel panel,ProofRow row,CancellationToken token)
        {
            bool entered=false;
            try {
                await activeCalls.WaitAsync(token);entered=true;
                token.ThrowIfCancellationRequested();
                row.Status.Text=Translate("正在试写");
                row.Details.Text=Translate("正在等待客户端回报工作目录…");
                var result=await ProveLocalFolder(row.Client,panel.Path,token);
                token.ThrowIfCancellationRequested();
                if (proofPanel!=panel || closing) return;
                row.Passed=result.Ok && result.CwdConfirmed && BoundFolder.Current(panel.Selected,panel.Path,panel.Identity);
                row.Status.Text=Translate(row.Passed?"本地试写通过":"未通过");
                row.Status.Foreground=Paint(row.Passed?Passed:ProblemInk);
                row.Details.Text=Translate(row.Passed?"目录一致 · 已核对并清理试写文件":
                    result.Fault==""?"目录已变化，请重新选择。":result.Fault);
            } catch (OperationCanceledException) {
                row.Status.Text=Translate("已停止");row.Details.Text=Translate("没有完成本次验证。");
            } catch (Exception error) {
                row.Status.Text=Translate("未通过");row.Status.Foreground=Paint(ProblemInk);
                row.Details.Text=Translate(SafeNote(error.GetBaseException().Message));
            } finally { if (entered) activeCalls.Release(); }
        }
        async void StartProof(ProofPanel panel)
        {
            if (proofPanel!=panel || closing || folderChecking!=null) return;
            var source=folderChecking=new CancellationTokenSource();
            panel.Test.IsEnabled=false;
            panel.Stop.Content=Label("停止验证",13,OnAccent,true);
            AutomationProperties.SetName(panel.Stop,Translate("停止验证"));
            panel.Summary.Text=Translate("正在核对客户端目录…");panel.Summary.Foreground=Paint(Secondary);
            foreach (var row in panel.Rows) {
                row.Passed=false;row.Status.Text=Translate("等待中");row.Status.Foreground=Paint(Muted);
                row.Details.Text="";
            }
            try {
                using (var directory=new BoundFolder(panel.Selected)) {
                    if (!directory.Matches(panel.Path,panel.Identity)) throw new IOException("工作目录已变化，请重新选择。");
                    await Task.WhenAll(panel.Rows.Select(row=>VerifyProofRow(panel,row,source.Token)));
                    source.Token.ThrowIfCancellationRequested();
                    if (proofPanel!=panel || closing) return;
                    int passed=panel.Rows.Count(item=>item.Passed);
                    panel.Summary.Text=DateTime.Now.ToString("HH:mm:ss")+"   "+Message("{0} / {1} 个客户端通过本地试写",passed,panel.Rows.Count);
                    panel.Summary.Foreground=Paint(passed==panel.Rows.Count?Passed:ProblemInk);
                }
            } catch (OperationCanceledException) { panel.Summary.Text=Translate("本次验证已停止。"); }
              catch (Exception error) { panel.Summary.Text=Translate(SafeNote(error.GetBaseException().Message)); }
            finally {
                if (folderChecking==source) folderChecking=null;
                source.Dispose();
                panel.Test.IsEnabled=true;
                panel.Stop.Content=Label("完成",13,OnAccent,true);
                AutomationProperties.SetName(panel.Stop,Translate("完成"));
                CheckForShutdown();
            }
        }
    }
}
