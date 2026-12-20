using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;
using IOPath = System.IO.Path;

namespace AgentHub
{
    internal partial class Desk
    {
        sealed class Installation
        {
            public string Product="", Program="", Entry="", ProviderFile="", Problem="", Identity="";
            public bool DesktopDsh;
            public string InterfaceHelp="",Version="";
            public bool Found { get { return Product.Length>0 && File.Exists(Product); } }
            public bool Ready { get { return Found && Program.Length>0 && Problem.Length==0; } }
        }
        sealed class CheckState
        {
            public readonly Dictionary<string,CheckedOption> Tests=new Dictionary<string,CheckedOption>();
            public Installation Install=new Installation();
            public int Link, Usable;
            public string Version="", LinkNote="", AnswerNote="", Checked="";
            public long Elapsed,LinkElapsed;
        }
        sealed class Client
        {
            public string Id,Kind,Name,Selection="",Override="",DesktopPath="",Effort="",Provider="";
            public bool UseDshLogin=true;
            [ScriptIgnore] public CheckState Health=new CheckState();
            [ScriptIgnore] public string Model { get { return String.IsNullOrWhiteSpace(Selection)?"客户端默认":Selection; } }
            public Client() { }
            public Client(string id,string kind,string name) { Id=id;Kind=kind;Name=name; }
            public Client Copy()
            {
                return new Client(Id,Kind,Name){ Selection=Selection,Override=Override,DesktopPath=DesktopPath,UseDshLogin=UseDshLogin,Effort=Effort,Provider=Provider };
            }
        }
        static string Locate(string file)
        {
            if (String.IsNullOrWhiteSpace(file)) return "";
            try {
                string path=Environment.ExpandEnvironmentVariables(file.Trim().Trim('"'));
                if (!IOPath.IsPathRooted(path) || path.StartsWith(@"\\") || !File.Exists(path)) return "";
                return IOPath.GetFullPath(path);
            } catch (Exception) { return ""; }
        }
        static string FirstFile(params string[] paths)
        {
            foreach (var path in paths) {
                var candidate=Locate(path);
                if (candidate!="") return candidate;
            }
            return "";
        }
        static string OnPath(string file)
        {
            foreach (var folder in (Environment.GetEnvironmentVariable("PATH")??"").Split(';')) {
                if (String.IsNullOrWhiteSpace(folder)) continue;
                try {
                    string match=Locate(IOPath.Combine(folder.Trim().Trim('"'),file));
                    if (match.Length!=0) return match;
                } catch (ArgumentException) { }
            }
            return "";
        }
        static string RegisteredProgram(string name,params string[] alternatives)
        {
            string[] names=alternatives.Length==0?new[]{name+".exe"}:alternatives;
            foreach (var root in new [] {Registry.CurrentUser,Registry.LocalMachine}) {
                try {
                    foreach (var file in names)
                    using (var entry=root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths\"+file)) {
                        string candidate=entry==null?"":Locate(entry.GetValue("") as string);
                        if (candidate!="" && IOPath.GetFileName(candidate).Equals(file,StringComparison.OrdinalIgnoreCase)) return candidate;
                    }
                    using (var uninstall=root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall")) {
                        if (uninstall==null) continue;
                        foreach (var key in uninstall.GetSubKeyNames()) {
                            using (var item=uninstall.OpenSubKey(key)) {
                                if (item==null) continue;
                                var display=(item.GetValue("DisplayName") as string)??"";
                                if (!display.Equals(name,StringComparison.OrdinalIgnoreCase) &&
                                    !display.StartsWith(name+" ",StringComparison.OrdinalIgnoreCase)) continue;
                                string folder=(item.GetValue("InstallLocation") as string)??"";
                                string icon=(item.GetValue("DisplayIcon") as string)??"";
                                string iconPath=Regex.Replace(icon.Trim(),@",-?\d+$","").Trim('"');
                                foreach (var directory in new[]{folder.Trim('"'),IOPath.GetDirectoryName(iconPath)}) {
                                    if (String.IsNullOrWhiteSpace(directory) || !IsDrivePath(directory)) continue;
                                    foreach (var file in names) {
                                        string path=Locate(IOPath.Combine(directory,file));
                                        if (path!="") return path;
                                    }
                                }
                            }
                        }
                    }
                } catch (Exception) { }
            }
            return "";
        }
        static string RunningCodex()
        {
            foreach (var process in Process.GetProcessesByName("codex")) {
                using (process) {
                    try {
                        var path=process.MainModule.FileName;
                        if (path.EndsWith(@"\resources\codex.exe",StringComparison.OrdinalIgnoreCase)) return path;
                    } catch (Exception) { }
                }
            }
            return "";
        }
        static string StoreCodex()
        {
            try {
                using(var root=Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages")) {
                    if (root==null) return "";
                    foreach (string key in root.GetSubKeyNames().Where(name=>name.StartsWith("OpenAI.Codex_",StringComparison.OrdinalIgnoreCase)).OrderByDescending(name=>name)) {
                        using (var package=root.OpenSubKey(key)) {
                            if (package==null) continue;
                            string location=package.GetValue("PackageRootFolder") as string;
                            if (String.IsNullOrEmpty(location)) continue;
                            string exe=Locate(IOPath.Combine(location,@"app\resources\codex.exe"));
                            if (exe!="") return exe;
                        }
                    }
                }
            } catch (Exception) { }
            return "";
        }
        static Installation Detect(Client client)
        {
            var info=new Installation();
            string programs=IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs");
            string programFiles=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string roaming=Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string manual=Locate(client.Override);
            if (!String.IsNullOrWhiteSpace(client.Override) && manual=="") {
                info.Problem="指定路径不存在，请重新选择客户端或恢复自动检测。";
                return info;
            }
            var type=FindType(client.Kind);
            if (type==null) {
                info.Problem="当前版本暂不支持该客户端。";
                return info;
            }
            if (manual!="" && (client.Kind=="codex" || client.Kind=="dsh" || client.Kind=="zcode")) {
                string[] allowed=client.Kind=="codex"?new[] {"codex.exe"}:
                    client.Kind=="dsh"?new[] {"DeepSeek Harness.exe","dsh.exe"}:new[] {"ZCode.exe","zcode.cjs"};
                if (!allowed.Contains(IOPath.GetFileName(manual),StringComparer.OrdinalIgnoreCase)) {
                    info.Problem="路径与客户端不匹配，请选择 "+String.Join(" 或 ",allowed)+"。";
                    return info;
                }
            }
            try {
                if (client.Kind=="codex") {
                    string npm=IOPath.Combine(roaming,@"npm\node_modules\@openai\codex\node_modules\@openai\codex-win32-x64\vendor\x86_64-pc-windows-msvc");
                    string detected=manual;
                    if (detected=="") detected=Locate(RunningCodex());
                    if (detected=="") detected=FirstFile(StoreCodex(),OnPath("codex.exe"),
                        IOPath.Combine(npm,@"bin\codex.exe"),IOPath.Combine(npm,@"codex\codex.exe"),
                        IOPath.Combine(programs,@"Codex\resources\codex.exe"));
                    if (detected=="") detected=RegisteredProgram("Codex");
                    if (detected.EndsWith(@"\Codex.exe",StringComparison.OrdinalIgnoreCase) &&
                        File.Exists(IOPath.Combine(IOPath.GetDirectoryName(detected),@"resources\codex.exe")))
                        detected=IOPath.Combine(IOPath.GetDirectoryName(detected),@"resources\codex.exe");
                    info.Program=info.Product=detected;
                } else if (client.Kind=="dsh") {
                    string exe=manual!=""?manual:FirstFile(IOPath.Combine(programs,@"DeepSeek Harness\DeepSeek Harness.exe"),
                        IOPath.Combine(programFiles,@"DeepSeek Harness\DeepSeek Harness.exe"),OnPath("dsh.exe"));
                    if (exe=="") exe=RegisteredProgram("DeepSeek Harness");
                    info.Program=info.Product=exe;
                    if (exe!="" && IOPath.GetFileName(exe).Equals("DeepSeek Harness.exe",StringComparison.OrdinalIgnoreCase)) {
                        string resources=IOPath.Combine(IOPath.GetDirectoryName(exe),"resources");
                        info.Entry=IOPath.Combine(resources,@"app.asar\dsh\node_modules\@deepseek-ai\dsh-desktop-host\lib\cli.js");
                        info.DesktopDsh=true;
                        if (!File.Exists(IOPath.Combine(resources,@"runtime\cli\bin\dsh.cmd")) ||
                            !File.Exists(IOPath.Combine(resources,"app.asar")))
                            info.Problem="找到了 DSH，但没有找到随客户端安装的后台命令。";
                    }
                } else if (client.Kind=="zcode") {
                    string main=manual!=""?manual:FirstFile(IOPath.Combine(programs,@"ZCode\ZCode.exe"),
                        IOPath.Combine(programFiles,@"ZCode\ZCode.exe"),OnPath("zcode.exe"));
                    if (main=="") main=RegisteredProgram("ZCode");
                    info.Product=main;
                    if (main!="") {
                        bool script=main.EndsWith(".cjs",StringComparison.OrdinalIgnoreCase);
                        string assets=script?IOPath.GetDirectoryName(IOPath.GetDirectoryName(main)):IOPath.Combine(IOPath.GetDirectoryName(main),"resources");
                        string entry=script?main:IOPath.Combine(assets,@"glm\zcode.cjs");
                        if (File.Exists(entry)) {
                            info.Entry=entry;
                            info.Program=FirstFile(IOPath.Combine(assets,@"glm\node-runtime\node.exe"),
                                IOPath.Combine(programFiles,@"nodejs\node.exe"),OnPath("node.exe"));
                            info.ProviderFile=Locate(IOPath.Combine(assets,@"config\provider\zcode-builtin.json"));
                            if (info.Program=="") info.Problem="ZCode 已安装，缺少运行其后台入口的 Node.js。";
                        } else if (File.Exists(IOPath.Combine(assets,"app.asar"))) {
                            info.Problem="ZCode 已安装，未找到随附的 zcode.cjs 后台入口。";
                        } else info.Program=main;
                    }
                } else IdentifyClient(type,manual,info,client.DesktopPath);
                if (info.Program!="" && !info.Program.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))
                    info.Problem="请选择对应客户端的可执行文件。";
                if (!info.Found && info.Problem=="") info.Problem="未找到客户端。安装后再检测，或在配置里手动指定路径。";
                if (info.Found)
                    info.Identity=info.Product+"|"+info.Program+"|"+info.Entry+"|"+info.Problem+"|"+
                        File.GetLastWriteTimeUtc(info.Product).Ticks+"|"+(File.Exists(info.Entry)?File.GetLastWriteTimeUtc(info.Entry).Ticks:0)+
                        "|"+(File.Exists(info.Program)?File.GetLastWriteTimeUtc(info.Program).Ticks:0);
            } catch (Exception) { info.Problem="无法读取安装目录，请检查客户端路径。"; }
            return info;
        }

        static void RecordInstallation(Client client,Installation info)
        {
            if (client.Health.Install.Identity!=info.Identity || !info.Ready) client.Health=new CheckState();
            else if (info.InterfaceHelp=="") {
                info.InterfaceHelp=client.Health.Install.InterfaceHelp;
                info.Version=client.Health.Install.Version;
            }
            client.Health.Install=info;
        }
        static string QuoteArg(string value)
        {
            if (value==null || value.IndexOf('\0')>=0) throw new ArgumentException("参数包含无效字符。");
            var result=new StringBuilder("\"");
            int slashCount=0;
            foreach (char current in value) {
                if (current=='\\') { slashCount++;continue; }
                if (current=='"') result.Append('\\',slashCount*2+1);
                else result.Append('\\',slashCount);
                slashCount=0;
                result.Append(current);
            }
            result.Append('\\',slashCount*2);
            return result.Append('"').ToString();
        }
        static string LimitText(string value,int limit)
        {
            if (value==null) return "";
            if (value.Length<=limit) return value;
            int cut=limit;
            if (cut>0 && Char.IsHighSurrogate(value[cut-1])) cut--;
            return value.Substring(0,cut)+"\n…（超出长度的内容已省略）";
        }
        static string SafeNote(string value)
        {
            value=Regex.Replace(value??"",@"\x1b\[[0-9;?]*[a-zA-Z]","").Trim();
            value=Regex.Replace(value,@"(?i)(?:bearer\s+|sk-|(?:api[_-]?key|token|password)\s*[:=]\s*)[^\s,;]+","[已隐藏]");
            value=Regex.Replace(value,@"(?i)\b[a-z0-9_-]{36,}\b","[已隐藏]");
            return LimitText(value,420);
        }
        static bool IsFolderError(string message)
        {
            return !String.IsNullOrEmpty(message) && (message.Contains("工作目录与权限") ||
                message.Contains("无法访问工作文件夹") || message.Contains("未信任该文件夹"));
        }
        static string UserError(string raw)
        {
            string lower=(raw??"").ToLowerInvariant();
            if (lower.Contains("no default model selected") || lower.Contains("no model is configured") ||
                lower.Contains("no models available") || lower.Contains("no model configured"))
                return "未选择模型。请在客户端选择服务和模型，完成登录后复测。";
            if (lower.Contains("no authentication information found") || lower.Contains("please set an auth method") ||
                lower.Contains("not authenticated") || lower.Contains("please log in") || lower.Contains("please login") ||
                lower.Contains("please sign in") || lower.Contains("not signed in") || lower.Contains("login first"))
                return "后台未登录。请在此客户端的命令行完成登录后复测。";
            if (lower.Contains("prompt turn ended with reason: failed"))
                return "客户端未能完成这轮回复，请检查所选模型、额度和服务状态后复测。";
            if (lower.Contains("not inside a trusted") || lower.Contains("not a trusted") || lower.Contains("untrusted workspace") ||
                lower.Contains("not trusted") || lower.Contains("workspace trust") || lower.Contains("trust this folder") ||
                lower.Contains("trust this directory") || lower.Contains("untrusted directory") ||
                lower.Contains("未信任") || lower.Contains("不受信任"))
                return "客户端尚未信任该文件夹。请在客户端中确认目录或更换工作文件夹。";
            if (lower.Contains("eacces") || lower.Contains("eperm") || lower.Contains("outside the workspace") ||
                lower.Contains("outside of the workspace") || lower.Contains("outside the working directory") ||
                lower.Contains("read-only file system") || lower.Contains("write access denied") ||
                lower.Contains("access denied") || lower.Contains("拒绝访问") || lower.Contains("无权访问") ||
                lower.Contains("没有写入权限") || lower.Contains("无权限访问") || lower.Contains("权限不足"))
                return "客户端拒绝了文件访问，请核对工作目录与权限。";
            if (lower.Contains("gateway returned an error") || lower.Contains("model access or quota"))
                return "网关请求失败。请核对所选模型的访问权限和服务额度。";
            if (lower.Contains("authentication required") || lower.Contains("not logged in") || lower.Contains("please run /login") ||
                lower.Contains("please use /login") || lower.Contains("please sign in"))
                return "后台未登录。请在此客户端的命令行完成登录后复测。";
            if (lower.Contains("client_version_unavailable") || lower.Contains("cannot read the codex desktop version"))
                return "版本未识别。当前服务未能识别 Codex 后台版本，请核对客户端更新和服务对命令行的支持。";
            if (lower.Contains("unsupported_client") || lower.Contains("client_not_allowed"))
                return "当前服务不支持这一客户端入口，请核对服务配置。";
            if (lower.Contains("missing_credential") && (lower.Contains("llm-deepseek") || lower.Contains("deepseek-official")))
                return "缺少授权。请到 DSH 的「设置 → 模型」中登录或配置服务，然后复测。";
            if (lower.Contains("missing_credential") || lower.Contains("no api key") || lower.Contains("missing api key"))
                return "缺少授权。请在客户端的模型设置中配置可用服务，再检查可用性。";
            if (lower.Contains("select a model") || lower.Contains("model not selected") || lower.Contains("未选择模型"))
                return "未选择模型。请在客户端中选择可用模型，再检查可用性。";
            if (Regex.IsMatch(lower,@"\b(?:http(?:/\d(?:\.\d)?)?|status(?: code)?|error|response|code)[ ""':=]+401\b|\b401 unauthorized\b") || lower.Contains("unauthorized") || lower.Contains("not logged in") || lower.Contains("login required") || lower.Contains("请登录"))
                return "授权未生效，请在该客户端完成登录或授权。";
            if (Regex.IsMatch(lower,@"\b(?:http(?:/\d(?:\.\d)?)?|status(?: code)?|error|response|code)[ ""':=]+429\b|\b429 too many\b") || lower.Contains("quota") || lower.Contains("rate limit") || lower.Contains("insufficient balance"))
                return "额度不足或请求受限，请在客户端查看额度。";
            if (lower.Contains("provider config")) return "客户端未找到服务配置，请检查安装路径或修复安装。";
            if (lower.Contains("permission denied") || lower.Contains("access is denied")) return "客户端拒绝访问，请核对工作目录与权限。";
            if (lower.Contains("approval required") || lower.Contains("requires approval") || lower.Contains("permission required") ||
                lower.Contains("requires user approval") || lower.Contains("需要批准")) return "客户端需要批准，请核对工作目录与权限。";
            if (lower.Contains("timed out") || lower.Contains("timeout")) return "请求超时，请检查网络或稍后重试。";
            if (lower.Contains("connection refused") || lower.Contains("enotfound") || lower.Contains("connect error") || lower.Contains("network error"))
                return "客户端无法连接服务，请检查网络和客户端配置。";
            if (lower.Contains("model_not_found") || lower.Contains("model is not supported")) return "模型不可用。请检查当前客户端的模型选择。";
            if (lower.Contains("unknown option") || lower.Contains("unexpected argument") || lower.Contains("unrecognized option"))
                return "当前版本不支持所需的后台选项，请更新客户端或检查入口。";
            if (lower.Contains("server error") || lower.Contains("bad gateway") || lower.Contains("service unavailable"))
                return "客户端服务暂时不可用，请稍后重试。";
            if (lower.Contains("cannot find module") || lower.Contains("module_not_found") ||
                lower.Contains("cannot find package") || lower.Contains("package lifecycle is incomplete"))
                return "命令入口或依赖不完整，请修复客户端安装。";
            return "客户端没有返回有效结果，请在客户端检查登录、模型和服务状态。";
        }

        sealed class Launch
        {
            public List<string> Arguments=new List<string>();
            public string Program,Input="",Directory,ProviderFile="",LastMessage="";
            public bool Electron;
            public string DshOverlay="";
            public string Format="text", AgentPath="", AgentDefinition="", OverlayContent="";
            public Action<string> Report;
            public Action<string> DshOutput;
            public DesktopFolder Guard=null;
            public Dictionary<string,string> Variables=new Dictionary<string,string>();
        }
        sealed class RunResult
        {
            public bool CwdConfirmed=false;
            public List<string> VerifiedFiles=new List<string>();
            public bool Ok,Cancelled;
            public string Text="",Fault="";
            public long Elapsed;
        }
        static Launch BuildCommand(Client client,Installation install,string directory,string prompt,bool writable,bool version)
        {
            var start=new Launch { Program=install.Program,Directory=directory };
            var args=start.Arguments;
            if (client.Kind=="dsh" && install.DesktopDsh) {
                start.Electron=true;
                args.Add("--expose-internals");args.Add(install.Entry);
            }
            if (!install.DesktopDsh && install.Entry!="") {
                start.ProviderFile=install.ProviderFile;
                args.Add(install.Entry);
            }
            if (version) { args.Add("--version");start.Format="help";return start; }
            if (prompt==null) {
                start.Format="help";
                args.AddRange(FindType(client.Kind).HelpPath);
                args.Add("--help");
                return start;
            }
            if (client.Kind=="codex") {
                start.LastMessage=IOPath.Combine(IOPath.GetTempPath(),"agenthub-"+Guid.NewGuid().ToString("N")+".txt");
                args.Add("exec");
                if (HelpContains(install.InterfaceHelp,"--cd")) args.AddRange(new[]{"--cd",directory});
                if (HelpContains(install.InterfaceHelp,"--skip-git-repo-check")) args.Add("--skip-git-repo-check");
                args.AddRange(new [] {"--ephemeral","--color","never","--sandbox",
                    writable?"workspace-write":"read-only","--no-subagents","--output-last-message",start.LastMessage});
                if (!String.IsNullOrWhiteSpace(client.Selection)) { args.Add("--model");args.Add(client.Selection); }
                if (HelpContains(install.InterfaceHelp,"--json")) {
                    args.Add("--json");start.Format="codex-events";
                }
                args.Add("-");
                start.Input=prompt;
            } else if (client.Kind=="dsh") {
                args.AddRange(new [] { "--profile","headless" });
                if ((install.DesktopDsh && client.UseDshLogin) || client.Selection!="" || client.Effort!="") {
                    start.DshOverlay=IOPath.Combine(IOPath.GetTempPath(),"agenthub-dsh-"+Guid.NewGuid().ToString("N")+".yaml");
                    args.Add("--patch");args.Add(start.DshOverlay);
                }
                if (HelpContains(install.InterfaceHelp,"--json")) {
                    args.Add("--json");start.Format="dsh-events";
                }
                args.AddRange(new [] { "--permission-mode",writable?"workspace-write":"read-only","--approval-policy","never","-" });
                start.Input=prompt;
            } else if (client.Kind=="zcode") {
                args.AddRange(new [] { "--cwd",directory,"--no-color","--mode",writable?"guarded":"plan",
                    "--disallowed-tools",writable?"Agent,Task,BrowserUse":"Bash,Edit,Write,Agent,Task,BrowserUse",
                    "--prompt",prompt });
            } else ConfigureAdditionalClient(start,client,install,prompt,writable);
            return start;
        }
    }
}
