using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using IOPath = System.IO.Path;

namespace AgentHub
{
    internal partial class Desk
    {
        sealed class TaskJob : SafeHandleZeroOrMinusOneIsInvalid
        {
            [StructLayout(LayoutKind.Sequential)]
            struct JobLimits
            {
                public long PerProcess,PerJob;
                public uint Flags;
                public UIntPtr MinSpace,MaxSpace;
                public uint Processes;
                public UIntPtr Affinity;
                public uint Priority,Schedule;
                public ulong ReadCalls,WriteCalls,OtherCalls,ReadBytes,WriteBytes,OtherBytes;
                public UIntPtr ProcessLimit,JobLimit,ProcessPeak,JobPeak;
            }
            [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
            static extern IntPtr CreateJobObject(IntPtr attributes,string name);
            [DllImport("kernel32.dll")]
            static extern bool AssignProcessToJobObject(IntPtr job,IntPtr process);
            [DllImport("kernel32.dll")]
            static extern bool SetInformationJobObject(IntPtr job,int infoClass,ref JobLimits info,int size);
            [DllImport("kernel32.dll")]
            static extern bool CloseHandle(IntPtr job);
            protected override bool ReleaseHandle() { return CloseHandle(handle); }
            public TaskJob():base(true) { SetHandle(CreateJobObject(IntPtr.Zero,null)); }
            public bool Attach(Process process)
            {
                if (IsInvalid) return false;
                var limits=new JobLimits { Flags=0x2000 };
                return SetInformationJobObject(handle,9,ref limits,Marshal.SizeOf(typeof(JobLimits))) &&
                    AssignProcessToJobObject(handle,process.Handle);
            }
        }

        static string ReadStream(StreamReader reader,bool last)
        {
            var collected=new StringBuilder();
            var block=new char[4096];
            int length;
            while ((length=reader.Read(block,0,block.Length))!=0) {
                if (last) {
                    collected.Append(block,0,length);
                    if (collected.Length>32000) collected.Remove(0,collected.Length-24000);
                } else if (collected.Length<262145)
                    collected.Append(block,0,Math.Min(length,262145-collected.Length));
            }
            return collected.ToString();
        }
        static async Task RunInput(Process process,string prompt)
        {
            using (var target=process.StandardInput.BaseStream) {
                if (String.IsNullOrEmpty(prompt)) return;
                byte[] content=new UTF8Encoding(false).GetBytes(prompt+"\n");
                await target.WriteAsync(content,0,content.Length).ConfigureAwait(false);
            }
        }
        static Task<RunResult> LaunchAsync(Launch start,CancellationToken cancel,int seconds)
        {
            return Task.Run(delegate { return ExecuteCommand(start,cancel,seconds); });
        }
        static void CleanEnvironment(ProcessStartInfo settings)
        {
            foreach (var transient in new [] {
                "CODEX_APP_TOOLS_PIPE_PATH","CODEX_MCP_PARENT_PID","CODEX_MCP_PARENT_BINDING","CODEX_TOOL_CALL_ID",
                "CODEX_THREAD_ID","CODEX_SESSION_ID","CODEX_INTERNAL_ORIGINATOR_OVERRIDE","CODEX_CI","CODEX_VERSION",
                "CODEX_PERMISSION_PROFILE","CODEX_TASK_WORKSPACE_VERIFYING_IDENTITY","ELECTRON_RUN_AS_NODE"
            }) settings.EnvironmentVariables.Remove(transient);
            settings.EnvironmentVariables["NO_COLOR"]="1";
        }
        static RunResult ExecuteCommand(Launch command,CancellationToken cancel,int seconds)
        {
            var timer=Stopwatch.StartNew();
            var result=new RunResult();
            try {
                if (cancel.IsCancellationRequested) { result.Cancelled=true;result.Fault="已取消";return result; }
                var settings=new ProcessStartInfo {
                    FileName=command.Program,WorkingDirectory=command.Directory,
                    UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,
                    RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
                    StandardOutputEncoding=new UTF8Encoding(false),StandardErrorEncoding=new UTF8Encoding(false),
                    Arguments=String.Join(" ",command.Arguments.Select(QuoteArg))
                };
                if (settings.Arguments.Length+settings.FileName.Length>31900) {
                    result.Fault="任务内容超过该客户端的命令行长度限制，请缩短内容或改用标准输入客户端。";
                    return result;
                }
                CleanEnvironment(settings);
                BindEnvironment(settings);
                if (command.DshOverlay!="") {
                    using (var file=new FileStream(command.DshOverlay,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    using (var writer=new StreamWriter(file,new UTF8Encoding(false))) {
                        writer.Write(command.OverlayContent);
                    }
                }
                foreach (var variable in command.Variables) settings.EnvironmentVariables[variable.Key]=variable.Value;
                if (command.AgentPath!="") {
                    using (var file=new FileStream(command.AgentPath,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    using (var writer=new StreamWriter(file,new UTF8Encoding(false))) writer.Write(command.AgentDefinition);
                }
                if (command.Electron) settings.EnvironmentVariables["ELECTRON_RUN_AS_NODE"]="1";
                if (command.ProviderFile!="") settings.EnvironmentVariables["ZCODE_BUILTIN_PROVIDER_CONFIG_FILE"]=command.ProviderFile;
                using (var process=new Process { StartInfo=settings })
                using (var job=new TaskJob()) {
                    if (!process.Start()) { result.Fault="无法启动客户端。";return result; }
                    bool joined=false;
                    try {
                        joined=job.Attach(process);
                        if (!joined && !process.HasExited) {
                            result.Fault="系统不允许跟踪此客户端进程，已停止调用。";
                            return result;
                        }
                        var events=new ClientEvents(command);
                        var output=Task.Factory.StartNew(()=>events.Read(process.StandardOutput),CancellationToken.None,
                            TaskCreationOptions.LongRunning,TaskScheduler.Default);
                        var error=Task.Factory.StartNew(()=>command.DshOutput==null?ReadStream(process.StandardError,true):
                            new DshDisplayReader(command.DshOutput).Read(process.StandardError),CancellationToken.None,
                            TaskCreationOptions.LongRunning,TaskScheduler.Default);
                        var input=RunInput(process,command.Input);
                        while (!process.WaitForExit(65)) {
                            if (command.Guard!=null && command.Guard.Fault!="") {
                                result.Fault=command.Guard.Fault;return result;
                            }
                            if (cancel.IsCancellationRequested || timer.Elapsed.TotalSeconds>seconds) {
                                result.Cancelled=cancel.IsCancellationRequested;
                                result.Fault=result.Cancelled?"已取消":"客户端在 "+seconds+" 秒内没有完成，已停止。";
                                return result;
                            }
                        }
                        if (joined) job.Dispose();
                        if (!Task.WaitAll(new Task[]{output,error},4000)) { result.Fault="客户端关闭后未能收齐输出。";return result; }
                        if (input.IsFaulted && input.Exception!=null && process.ExitCode==0 && String.IsNullOrWhiteSpace(output.Result)) {
                            result.Fault="客户端没有成功接收任务。";return result;
                        }
                        if (cancel.IsCancellationRequested) { result.Cancelled=true;result.Fault="已取消";return result; }
                        if (process.ExitCode!=0 || events.Problem!="") {
                            result.Fault=events.Problem!=""?events.Problem:UserError(error.Result+"\n"+output.Result);
                            return result;
                        }
                        string answer=output.Result.Trim();
                        if (command.Format=="help" && answer.Length==0) answer=error.Result.Trim();
                        if (!events.Structured && command.Format!="" && command.Format!="help") {
                            string fault;
                            answer=ClientAnswer(command.Format,answer,out fault);
                            if (fault!="") { result.Fault=fault;return result; }
                        }
                        if (command.LastMessage!="") {
                            if (!File.Exists(command.LastMessage)) {
                                result.Fault="Codex 未写出最终回复。"+UserError(error.Result);
                                return result;
                            }
                            if (new FileInfo(command.LastMessage).Length>1048576) {
                                result.Fault="客户端输出过长，请分批处理。";return result;
                            }
                            answer=File.ReadAllText(command.LastMessage,Encoding.UTF8).Trim();
                        }
                        if (answer.Length==0) { result.Fault=UserError(error.Result);return result; }
                        if (answer.Length>262144) { result.Fault="客户端输出过长，请分批处理。";return result; }
                        result.Text=answer;
                        result.Ok=true;
                        return result;
                    } finally {
                        try {
                            if (!process.HasExited) {
                                if (joined) job.Dispose();
                                else process.Kill();
                                process.WaitForExit(1800);
                            }
                        } catch (InvalidOperationException) { }
                        catch (Win32Exception) { }
                    }
                }
            } catch (Exception ex) {
                result.Fault="启动或收取结果失败。"+SafeNote(ex.GetBaseException().Message);
                return result;
            } finally {
                result.Elapsed=timer.ElapsedMilliseconds;
                if (command.AgentPath!="") {
                    try { File.Delete(command.AgentPath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
                if (command.DshOverlay!="") {
                    try { File.Delete(command.DshOverlay); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
                if (command.LastMessage!="") {
                    try { File.Delete(command.LastMessage); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
            }
        }
        static async Task<RunResult> InvokeClient(Client client,string directory,string prompt,bool writable,CancellationToken token,int seconds,Action<string> report=null,Action<string> dshOutput=null,string expectedInstall="",bool directoryTest=false,bool availabilityTest=false)
        {
            var installation=await Task.Run(()=>Detect(client)).ConfigureAwait(false);
            if (!installation.Ready) return new RunResult { Fault=installation.Problem };
            if (expectedInstall!="" && expectedInstall!=installation.Identity)
                return new RunResult { Fault="后台入口已变化，已停止派单。请检查客户端安装后重试。" };
            var prior=client.Health.Install;
            if (prior.Identity==installation.Identity && prior.InterfaceHelp!="") {
                installation.InterfaceHelp=prior.InterfaceHelp;
                installation.Version=prior.Version;
            } else {
                var compatible=await ProbeEntry(client,installation,directory,token).ConfigureAwait(false);
                if (!compatible.Ok) return compatible;
            }
            if (token.IsCancellationRequested) return new RunResult { Cancelled=true,Fault="已取消" };
            if (client.Kind=="zcode" && (HelpContains(installation.InterfaceHelp,"app-server") || client.Selection!="" || client.Effort!="")) {
                if (!HelpContains(installation.InterfaceHelp,"app-server"))
                    return new RunResult { Fault="该版本 ZCode 没有会话接口，无法应用指定的模型或强度。" };
                return await Task.Run(()=>ExecuteZSession(client,installation,directory,prompt,writable,token,seconds,report)).ConfigureAwait(false);
            }
            var launch=BuildCommand(client,installation,directory,prompt,writable,false);
            if (!SameFolder(launch.Directory,directory)) return new RunResult { Fault=WrongWorkspace };
            if (availabilityTest && !writable && client.Kind=="gemini" && HelpContains(installation.InterfaceHelp,"--skip-trust") &&
                Directory.Exists(directory) && !Directory.EnumerateFileSystemEntries(directory).Any())
                launch.Arguments.Insert(installation.Entry==""?0:1,"--skip-trust");
            string issue;
            if (!directoryTest && !ApplyOptions(client,installation,launch,out issue)) return new RunResult { Fault=issue };
            launch.Report=report;
            if (NeedsDesktop(client.Kind)) {
                if (launch.Format!="claude-events" || !HelpContains(installation.InterfaceHelp,"--settings") ||
                    !HelpContains(installation.InterfaceHelp,"--add-dir")) {
                    return new RunResult {Fault="此版本不支持工作目录回报及文件路径核对，请更新后台客户端。"};
                }
                return await RunWithDirectory(client,launch,writable,directoryTest,token,seconds).ConfigureAwait(false);
            }
            if (client.Kind=="dsh" && dshOutput!=null) {
                launch.Arguments.Remove("--json");
                launch.Format="text";
                launch.DshOutput=dshOutput;
            }
            return await LaunchAsync(launch,token,seconds).ConfigureAwait(false);
        }
        static async Task<RunResult> ProbeEntry(Client client,Installation install,string directory,CancellationToken token)
        {
            if (!install.Ready) return new RunResult { Fault=install.Problem };
            var version=await LaunchAsync(BuildCommand(client,install,directory,null,false,true),token,15).ConfigureAwait(false);
            if (!version.Ok) return version;
            var help=await LaunchAsync(BuildCommand(client,install,directory,null,false,false),token,20).ConfigureAwait(false);
            if (!help.Ok) return help;
            var type=FindType(client.Kind);
            if (!SupportsInterface(type,help.Text)) {
                string missing=String.Join("、",type.RequiredOptions.Where(flag=>!HelpContains(help.Text,flag)));
                return new RunResult { Fault="程序有响应，但缺少后台参数 "+missing+"。请确认命令入口或更新客户端。" };
            }
            version.Text=SafeNote(version.Text).Split('\n')[0].Trim();
            if (version.Text.Length>46) version.Text=version.Text.Substring(0,45)+"…";
            install.InterfaceHelp=help.Text;install.Version=version.Text;
            version.Elapsed+=help.Elapsed;
            return version;
        }
        static string ProbeMessage(string marker)
        {
            return "This is a one-line connection test. Do not invoke any tool, read files, or modify anything. Return exactly "+marker+" and no other text.";
        }
        static async Task<RunResult> ProbeAnswer(Client client,string directory,CancellationToken token)
        {
            string marker="HUB_OK_"+Guid.NewGuid().ToString("N").Substring(0,8).ToUpperInvariant();
            var response=await InvokeClient(client,directory,ProbeMessage(marker),false,token,90,availabilityTest:true).ConfigureAwait(false);
            if (response.Ok && !response.Text.Trim().Trim('★','"','\'','*','\u0060').Trim().Equals(marker,StringComparison.Ordinal)) {
                response.Ok=false;
                response.Fault="已收到输出，但没有匹配本次校验短码。请查看该客户端的回复格式或服务状态。";
            }
            return response;
        }
    }
}
