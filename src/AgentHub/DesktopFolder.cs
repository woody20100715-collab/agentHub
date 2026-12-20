using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Map=System.Collections.Generic.Dictionary<string,object>;
using IOPath=System.IO.Path;

namespace AgentHub
{
    internal partial class Desk
    {
        static async Task<RunResult> RunWithDirectory(Client client,Launch launch,bool writable,bool test,CancellationToken token,int seconds)
        {
            try {
                using (var guard=new DesktopFolder(launch.Directory,writable,test)) {
                    guard.Install(launch);
                    var result=await LaunchAsync(launch,token,seconds).ConfigureAwait(false);
                    try { guard.Finish(result); }
                    catch (Exception ex) { result.Ok=false;result.Text="";result.Fault="未能核实目录回执。"+SafeNote(ex.Message); }
                    finally {
                        if (test && !guard.CleanProof()) {
                            result.Ok=false;result.Text="";result.Fault="试写文件未能清理，请核对工作目录。";
                        }
                    }
                    return result;
                }
            } catch (OperationCanceledException) { return new RunResult {Cancelled=true,Fault="已取消"}; }
            catch (Exception ex) { return new RunResult {Fault=client.Name+" 目录核对失败。"+SafeNote(ex.GetBaseException().Message)}; }
        }
        static Task<RunResult> ProveLocalFolder(Client client,string root,CancellationToken token)
        {
            if (!NeedsDesktop(client.Kind)) throw new InvalidOperationException("仅适用于 Claude Desktop 和 WorkBuddy。");
            return InvokeClient(client,root,"Local working directory test. Do not call tools or change any file. Reply OK.",false,token,35,null,null,"",true);
        }
        // A separate instance of this executable is called by the client's own command hook.
        // Only the event name, working directories, tool and target path cross the local pipe.
        sealed class DesktopFolder : IDisposable
        {
            public const string InvalidTarget="写入路径超出选定文件夹或无法安全定位。请核对工作目录与权限。";
            public const string MissingProof="未收到可核对的写入记录，请查看工作目录。";
            const string Callback="AGENTHUB_DIRECTORY_PIPE";
            const string Complete="AGENTHUB_DIRECTORY_DONE";
            const string Rejected="AGENTHUB_DIRECTORY_DENIED";
            readonly object sync=new object();
            readonly string name="AgentHub.Directory."+Guid.NewGuid().ToString("N");
            readonly string root,identity;
            readonly bool writable,probe;
            readonly Dictionary<string,string> requested=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            readonly HashSet<string> returned=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            readonly HashSet<string> seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            readonly string nonce=Guid.NewGuid().ToString("N");
            NamedPipeServerStream server;
            Task listener;
            volatile bool closing;
            public volatile string Fault="";
            public volatile bool ClientConfirmed,HookConfirmed;
            bool issued;
            string Receipt { get { return IOPath.Combine(root,"agenthub-directory-"+nonce+".tmp"); } }

            public DesktopFolder(string directory,bool canWrite,bool test)
            {
                writable=canWrite;probe=test;
                using (var binding=new BoundFolder(directory)) {
                    root=binding.Path;identity=binding.Id;
                }
            }

            public void Install(Launch launch)
            {
                string application=typeof(Desk).Assembly.Location;
                if (!File.Exists(application)) throw new IOException("未找到中枢程序，无法启用文件路径核对。");
                string shell="'"+application.Replace('\\','/').Replace("'","'\\''")+"' --hub-folder-event";
                var call=new {type="command",command=shell,timeout=12};
                var hooks=new Map {{"UserPromptSubmit",new[]{new {hooks=new[]{call}}}}};
                if (!probe) {
                    hooks["PreToolUse"]=new[]{new {matcher=".*",hooks=new[]{call}}};
                    hooks["PostToolUse"]=new[]{new {matcher="Write|Edit|MultiEdit|Create|WriteFile|EditFile",hooks=new[]{call}}};
                }
                launch.Variables[Callback]=name;
                int before=launch.Arguments.IndexOf("--output-format");
                if (before<0) throw new IOException("后台未提供必要的事件格式。");
                launch.Arguments.InsertRange(before,new[]{"--settings",Serializer().Serialize(new {hooks=hooks})});
                if (probe) {
                    int at=launch.Arguments.IndexOf("--tools");
                    launch.Arguments[at+1]="";
                }
                launch.Guard=this;
                var security=new PipeSecurity();
                security.SetAccessRuleProtection(true,false);
                security.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User,PipeAccessRights.FullControl,AccessControlType.Allow));
                server=new NamedPipeServerStream(name,PipeDirection.InOut,1,PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous,4096,4096,security);
                listener=Listen();
            }

            static int Reject(string reason)
            {
                try {
                    using (var writer=new StreamWriter(Console.OpenStandardError(),new UTF8Encoding(false))) writer.WriteLine(reason);
                } catch (Exception) { }
                return 2;
            }
            public static int HandleEvent()
            {
                try {
                    string id=Environment.GetEnvironmentVariable(Callback);
                    if (String.IsNullOrEmpty(id) || !System.Text.RegularExpressions.Regex.IsMatch(id,@"\AAgentHub\.Directory\.[a-f0-9]{32}\z"))
                        return Reject(Rejected);
                    var data=new StringBuilder();
                    using (var reader=new StreamReader(Console.OpenStandardInput(),new UTF8Encoding(false,true))) {
                        var buffer=new char[4096];
                        int count;
                        while ((count=reader.Read(buffer,0,buffer.Length))!=0) {
                            if (data.Length+count>16777216) return Reject(Rejected);
                            data.Append(buffer,0,count);
                        }
                    }
                    var record=Serializer().DeserializeObject(data.ToString()) as Map;
                    string kind=TextField(record,"hook_event_name"),cwd=TextField(record,"cwd");
                    string tool=TextField(record,"tool_name");
                    string target=Target(ObjectField(record,"tool_input"));
                    var message=new {kind=kind,cwd=cwd,process=Directory.GetCurrentDirectory(),tool=tool,target=target};
                    using (var pipe=new NamedPipeClientStream(".",id,PipeDirection.InOut,PipeOptions.None,TokenImpersonationLevel.Identification)) {
                        pipe.Connect(4500);
                        byte[] request=Encoding.UTF8.GetBytes(Serializer().Serialize(message)+"\n");
                        if (request.Length>60000) return Reject(Rejected);
                        pipe.Write(request,0,request.Length);pipe.Flush();
                        string reply=new StreamReader(pipe,Encoding.UTF8).ReadLine();
                        if (reply=="allow") return 0;
                        if (kind=="UserPromptSubmit" && reply!=null && reply.StartsWith("test:",StringComparison.Ordinal)) {
                            string key=reply.Substring(5);
                            Guid guid;
                            if (!Guid.TryParseExact(key,"N",out guid)) return Reject(Rejected);
                            // Intentionally use only a relative name. The hub checks the resulting file by handle.
                            string proof="agenthub-directory-"+key+".tmp";
                            using (var file=new FileStream(proof,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                            using (var writer=new StreamWriter(file,new UTF8Encoding(false))) writer.Write(key);
                            return Reject(Complete);
                        }
                        return Reject(Rejected);
                    }
                } catch (Exception) { return Reject(Rejected); }
            }

            async Task Listen()
            {
                while (!closing) {
                    try {
                        await server.WaitForConnectionAsync().ConfigureAwait(false);
                        var input=new StreamReader(server,Encoding.UTF8,false,2048,true);
                        var line=await input.ReadLineAsync().ConfigureAwait(false);
                        string answer="deny";
                        if (line!=null && line.Length<=60000) {
                            var info=Serializer().DeserializeObject(line) as Map;
                            lock (sync) answer=Before(TextField(info,"kind"),TextField(info,"cwd"),TextField(info,"process"),
                                TextField(info,"tool"),TextField(info,"target"));
                        }
                        byte[] bytes=Encoding.UTF8.GetBytes(answer+"\n");
                        await server.WriteAsync(bytes,0,bytes.Length).ConfigureAwait(false);
                        server.WaitForPipeDrain();
                    } catch (Exception) { if (!closing) Fault="客户端的目录回调未完成，已停止派单。"; }
                    finally { try { if (!closing && server.IsConnected) server.Disconnect(); } catch (Exception) { } }
                    if (Fault!="") return;
                }
            }

            public static string Target(Map input)
            {
                if (input==null) return "";
                string result="";
                foreach (string key in new[]{"file_path","filePath","path","notebook_path","notebookPath","target_file"}) {
                    string current=TextField(input,key);
                    if (current=="") continue;
                    if (result!="" && result!=current) return "";
                    result=current;
                }
                return result;
            }
            public static bool IsWrite(string tool)
            {
                return new[]{"Write","Edit","Create","MultiEdit","WriteFile","EditFile"}.Contains(tool,StringComparer.OrdinalIgnoreCase);
            }
            static bool IsRead(string tool)
            {
                return new[]{"Read","Glob","Grep","ReadFile","LS","ToolSearch","TodoWrite","TodoRead"}.Contains(tool,StringComparer.OrdinalIgnoreCase);
            }
            string Deny(string problem) { Fault=problem;return "deny"; }
            public bool Confirm(string directory)
            {
                lock (sync) {
                    if (!BoundFolder.Current(directory,root,identity)) { Fault=WrongWorkspace;return false; }
                    ClientConfirmed=true;return true;
                }
            }
            string Before(string kind,string cwd,string working,string tool,string path)
            {
                if (Fault!="") return "deny";
                if (!BoundFolder.Current(cwd,root,identity) || !BoundFolder.Current(working,root,identity))
                    return Deny(WrongWorkspace);
                if (kind=="UserPromptSubmit") {
                    HookConfirmed=true;
                    if (!probe) return "allow";
                    if (issued) return "deny";
                    issued=true;
                    return "test:"+nonce;
                }
                if (probe || !HookConfirmed) return Deny(WrongWorkspace);
                if (kind=="PreToolUse" && IsRead(tool)) return "allow";
                if (!writable || !IsWrite(tool)) return Deny("工具超出本轮允许范围，请核对工作目录与权限。");
                string relative;
                if (!BoundFolder.OutputPath(root,path,out relative)) return Deny(InvalidTarget);
                if (kind=="PreToolUse") {
                    if (requested.Count>=1024) return Deny("本轮变更文件过多，请分批提交。");
                    if (!requested.ContainsKey(relative)) requested[relative]=BoundFolder.FileStamp(root,relative);
                    return "allow";
                }
                if (kind=="PostToolUse" && requested.ContainsKey(relative)) {
                    returned.Add(relative);
                    return "allow";
                }
                return Deny(InvalidTarget);
            }
            public void ObserveTool(string tool,string target)
            {
                if (!IsWrite(tool)) return;
                lock(sync) {
                    string relative;
                    if (!writable || !BoundFolder.OutputPath(root,target,out relative)) { Fault=InvalidTarget;return; }
                    seen.Add(relative);
                }
            }
            public void Finish(RunResult result)
            {
                lock (sync) {
                    result.CwdConfirmed=ClientConfirmed && HookConfirmed;
                    if (result.Cancelled) return;
                    if (Fault!="") { Fail(result,Fault);return; }
                    if (!result.Ok) return;
                    if (!result.CwdConfirmed || !BoundFolder.Current(root,root,identity)) {
                        Fail(result,"未能确认客户端的工作目录，已停止派单。请核对工作目录与权限。");return;
                    }
                    if (probe) {
                        if (!issued || !result.Text.Contains(Complete) || ReadTicketFile(Receipt,root)!=nonce) {
                            Fail(result,"未收到客户端在当前文件夹中的本地试写文件。");return;
                        }
                        result.Text="本地试写通过";return;
                    }
                    if (seen.Any(file=>!requested.ContainsKey(file))) { Fail(result,MissingProof);return; }
                    foreach (var pair in requested) {
                        string after=BoundFolder.FileStamp(root,pair.Key);
                        if (!returned.Contains(pair.Key) || after=="" || after==pair.Value) {
                            Fail(result,MissingProof);return;
                        }
                        result.VerifiedFiles.Add(pair.Key);
                    }
                }
            }
            static void Fail(RunResult result,string message) { result.Ok=false;result.Text="";result.Fault=message; }
            public void Dispose()
            {
                closing=true;
                if (server!=null) server.Dispose();
                try { if (listener!=null) listener.Wait(500); } catch (Exception) { }
            }
            public bool CleanProof()
            {
                return !issued || SweepTicket(Receipt,root,identity);
            }
        }
    }
}
