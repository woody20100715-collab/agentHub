using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using IOPath=System.IO.Path;

namespace AgentHub
{
    internal partial class Desk
    {
        sealed class AccessItem
        {
            public readonly Client App;
            public readonly int Role;
            public readonly bool Write;
            public string Identity="",Note="",Checked="";
            public DateTime LastVerified=DateTime.MinValue;
            public bool CwdConfirmed=false;
            public int State=0;
            public AccessItem(Member member)
            {
                App=member.Resolve().Copy();Role=member.Role;Write=Role==1;
            }
            public bool Matches(Client client,int role)
            {
                return Role==role && App.Id==client.Id && App.Kind==client.Kind &&
                    App.Override==client.Override && App.DesktopPath==client.DesktopPath && App.UseDshLogin==client.UseDshLogin &&
                    OptionKey(App)==OptionKey(client);
            }
            public string Status { get { return Write?"读写已验证":"读取已验证"; } }
        }

        sealed class AccessBatch
        {
            public readonly string Requested;
            public readonly bool Automatic;
            public readonly List<AccessItem> Items;
            public string Path="",FolderId="";
            public DateTime Expires=DateTime.MinValue;
            public bool Temporary { get { return Requested=="" && !Automatic; } }
            public AccessBatch(Session session)
            {
                Requested=session.Directory;Automatic=session.AutomaticFolder;
                Items=session.Team.Select(member=>new AccessItem(member)).ToList();
            }
            public bool SameTeam(Session session)
            {
                return Requested==session.Directory && Automatic==session.AutomaticFolder &&
                    Items.Count==session.Team.Length && session.Team.All(person=>Find(person.Resolve(),person.Role)!=null);
            }
            public AccessItem Find(Client app,int role)
            {
                return Items.FirstOrDefault(item=>item.Matches(app,role));
            }
            public bool ReadyFor(Session session)
            {
                return Expires>DateTime.UtcNow && SameTeam(session) && Items.Count>0 && Items.All(item=>item.State==1) &&
                    !Temporary && BoundFolder.Current(Requested,Path,FolderId);
            }
        }

        static string ReadTicketFile(string path,string root)
        {
            string relative;
            if (!BoundFolder.CheckFile(path,root,out relative) || !SameFolder(relative,IOPath.GetFileName(path)))
                throw new IOException("校验文件位置已变化，无法确认目录权限。");
            using (var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)) {
                if (stream.Length>512) throw new IOException("校验回执内容异常。");
                using (var reader=new StreamReader(stream,Encoding.UTF8,true)) return reader.ReadToEnd().Trim();
            }
        }
        static void WriteTicketFile(string path,string value)
        {
            using (var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.Read))
            using (var output=new StreamWriter(file,new UTF8Encoding(false))) output.WriteLine(value);
        }
        static bool SweepTicket(string path,string root,string id)
        {
            if (path=="" || !File.Exists(path)) return true;
            try {
                string relative;
                if (!BoundFolder.Current(root,root,id) || !BoundFolder.CheckFile(path,root,out relative) ||
                    !SameFolder(relative,IOPath.GetFileName(path))) return false;
                File.Delete(path);
                return !File.Exists(path);
            } catch (Exception) { return false; }
        }

        static async Task<RunResult> TestFolder(AccessItem item,AccessBatch batch,CancellationToken token)
        {
            if (TextOnly(item.App.Kind,item.Write))
                return new RunResult { Fault="此调用模式仅支持文本，不能核实文件访问。请换用支持文件工具的成员，或使用临时文件夹纯对话。" };
            if (!BoundFolder.Current(batch.Temporary?batch.Path:batch.Requested,batch.Path,batch.FolderId))
                return new RunResult { Fault=WrongWorkspace };
            var installation=await Task.Run(()=>Detect(item.App)).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (!installation.Ready) return new RunResult { Fault=installation.Problem };
            item.Identity=installation.Identity;
            string probe="agenthub-check-"+Guid.NewGuid().ToString("N")+".txt";
            string receipt="agenthub-reply-"+Guid.NewGuid().ToString("N")+".txt";
            string marker="HUB_OK_"+Guid.NewGuid().ToString("N").Substring(0,20).ToUpperInvariant();
            string input=IOPath.Combine(batch.Path,probe),output=IOPath.Combine(batch.Path,receipt);
            bool ownsInput=false,ownsOutput=false;
            var result=new RunResult();
            try {
                token.ThrowIfCancellationRequested();
                WriteTicketFile(input,marker);ownsInput=true;
                if (item.Write) { WriteTicketFile(output,"");ownsOutput=true; }
                string prompt="Check access to your current working directory. Read the single line in "+probe+
                    " using this relative filename only. Do not change directories, search, list files, use the network, or access any other files. "+
                    (item.Write?"The only other allowed file is "+receipt+" in this directory. Replace its empty contents with exactly the line you read. Do not change anything else. ":
                    "Do not create or modify any file. ")+
                    "Reply with just the line you read, without formatting. If you cannot access it, reply only FAILED.";
                result=await InvokeClient(item.App,batch.Path,prompt,item.Write,token,120,null,null,item.Identity).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (result.Ok) {
                    bool matched=item.Write?ReadTicketFile(output,batch.Path)==marker:
                        result.Text.Trim().Trim('★','"','\'','*','\u0060').Trim()==marker;
                    if (!matched || ReadTicketFile(input,batch.Path)!=marker) {
                        result.Ok=false;result.Fault=item.Write?"未收到正确的写入回执。请确认客户端信任此目录并允许编辑。":
                            "未读到指定文件的校验内容。请确认客户端信任此目录且可读取文件。";
                    }
                }
                result.Text="";
            } catch (OperationCanceledException) { result.Cancelled=true;result.Ok=false;result.Fault="已取消"; }
              catch (UnauthorizedAccessException) { result.Ok=false;result.Fault="中枢无法在此目录创建或读取校验文件，请检查 Windows 文件夹权限。"; }
              catch (IOException error) { result.Ok=false;result.Fault="文件核验失败。"+SafeNote(error.Message); }
            finally {
                bool cleaned=(!ownsInput || SweepTicket(input,batch.Path,batch.FolderId)) &
                    (!ownsOutput || SweepTicket(output,batch.Path,batch.FolderId));
                if (!cleaned) {
                    result.Ok=false;result.Fault="未能清理本次校验文件，请检查工作文件夹。"+probe+(ownsOutput?"、"+receipt:"");
                }
            }
            return result;
        }

        async Task CheckMemberAccess(AccessItem item,AccessBatch batch,CancellationToken token,Action update)
        {
            bool entered=false;
            try {
                await activeCalls.WaitAsync(token);entered=true;
                token.ThrowIfCancellationRequested();
                item.State=2;item.Note=Translate("正在验证");update();
                var result=await TestFolder(item,batch,token);
                item.CwdConfirmed=result.CwdConfirmed;
                item.State=result.Cancelled?0:result.Ok?1:-1;
                item.LastVerified=result.Ok?DateTime.UtcNow:DateTime.MinValue;
                item.Note=result.Ok?item.Status:result.Fault;
                item.Checked=DateTime.Now.ToString("HH:mm:ss");
            } catch (OperationCanceledException) { item.State=0;item.Note=Translate("已取消"); }
              catch (Exception error) { item.State=-1;item.Note=SafeNote(error.GetBaseException().Message); }
            finally { if (entered) activeCalls.Release();update(); }
        }
        async Task CheckAccessBatch(AccessBatch batch,CancellationToken token,Action update)
        {
            batch.Expires=DateTime.MinValue;
            foreach (var item in batch.Items) {
                if (item.State==1 && item.LastVerified>DateTime.UtcNow.AddMinutes(-5) &&
                    Detect(item.App).Identity==item.Identity) continue;
                item.State=0;item.Note="";item.Checked="";
            }
            var needed=batch.Items.Where(item=>item.State!=1).ToArray();
            await Task.WhenAll(needed.Select(item=>CheckMemberAccess(item,batch,token,update)));
            token.ThrowIfCancellationRequested();
            foreach (var item in batch.Items.Where(entry=>entry.State==1 && entry.LastVerified<=DateTime.UtcNow.AddMinutes(-5))) {
                item.State=-1;item.Note=Translate("此成员的核验结果已过期，请重试。");
            }
            if (batch.Items.Count>0 && batch.Items.All(item=>item.State==1)) batch.Expires=batch.Items.Min(item=>item.LastVerified).AddMinutes(5);
        }
    }
}
