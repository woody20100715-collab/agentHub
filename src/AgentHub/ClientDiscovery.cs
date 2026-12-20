using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using Microsoft.Win32;
using IOPath=System.IO.Path;

namespace AgentHub
{
    internal partial class Desk
    {
        static string HomePath(string path)
        {
            return IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),path);
        }
        static string LocalPath(string path)
        {
            return IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),path);
        }
        static string AppDataPath(string path)
        {
            return IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),path);
        }
        static string ProgramPath(string path)
        {
            return IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),path);
        }
        static string ClientTools(string kind)
        {
            try {
                string marker=LocalPath(@"AgentHub\clients-root.txt");
                string root=File.Exists(marker) && new FileInfo(marker).Length<4096?
                    File.ReadAllText(marker).Trim():LocalPath(@"AgentHub\clients");
                if (!IsDrivePath(root) || !OnLocalDrive(root)) return "";
                return IOPath.Combine(IOPath.GetFullPath(root),kind);
            } catch (Exception) { return ""; }
        }
        static string LocalToolEntry(ClientType type)
        {
            string folder=ClientTools(type.Key);
            if (folder=="" || !Directory.Exists(folder)) return "";
            foreach (var command in type.Commands) {
                string path=Locate(IOPath.Combine(folder,command+".exe"));
                if (path!="" && !IsDesktopProgram(path)) return path;
            }
            if (type.Key=="hermes") return FirstFile(IOPath.Combine(folder,@"venv\Scripts\hermes.exe"),
                IOPath.Combine(folder,@".venv\Scripts\hermes.exe"),IOPath.Combine(folder,@"Scripts\hermes.exe"));
            return PackageIn(IOPath.Combine(folder,"node_modules"),type);
        }
        static string DesktopFiles(string kind)
        {
            switch (kind) {
                case "opencode":return "opencode-desktop.exe;OpenCode.exe";
                case "minimax":return "MiniMax Code.exe";
                case "kimi":return "Kimi Code.exe";
                case "claude-desktop":return "Claude.exe";
                case "workbuddy":return "WorkBuddy.exe";
                case "antigravity":return "Antigravity.exe";
                default:return "";
            }
        }
        static bool HasDesktopChoice(string kind)
        {
            return NeedsDesktop(kind) || kind=="opencode" || kind=="minimax" || kind=="kimi";
        }
        static bool MatchesDesktop(string kind,string path)
        {
            if (String.IsNullOrEmpty(path)) return false;
            string name=IOPath.GetFileName(path);
            if (!DesktopFiles(kind).Split(';').Contains(name,StringComparer.OrdinalIgnoreCase)) return false;
            if (kind=="opencode" && name.Equals("OpenCode.exe",StringComparison.OrdinalIgnoreCase))
                return IsDesktopProgram(path) || File.Exists(IOPath.Combine(IOPath.GetDirectoryName(path),"opencode-cli.exe"));
            return kind!="claude-desktop" || IsDesktopProgram(path) ||
                path.IndexOf("AnthropicClaude",StringComparison.OrdinalIgnoreCase)>=0;
        }
        static string OptionalDesktop(string kind,string name,params string[] folders)
        {
            var names=DesktopFiles(kind).Split(';');
            foreach (string folder in folders) {
                foreach (string directory in new[]{LocalPath(IOPath.Combine("Programs",folder)),LocalPath(folder),ProgramPath(folder)}) {
                    foreach (string file in names) {
                        string candidate=Locate(IOPath.Combine(directory,file));
                        if (MatchesDesktop(kind,candidate)) return candidate;
                    }
                }
            }
            var installed=RegisteredProgram(name,names);
            if (MatchesDesktop(kind,installed)) return installed;
            foreach (string file in names) {
                string current=RunningDesktop(IOPath.GetFileNameWithoutExtension(file));
                if (MatchesDesktop(kind,current)) return current;
            }
            return "";
        }
        static string NodeRuntime(string folder,bool bun)
        {
            return bun?FirstFile(IOPath.Combine(folder,"bun.exe"),HomePath(@".bun\bin\bun.exe"),OnPath("bun.exe")):
                FirstFile(IOPath.Combine(folder,"node.exe"),ProgramPath(@"nodejs\node.exe"),OnPath("node.exe"));
        }
        static string PackageEntry(string folder,ClientType type,string expected=null)
        {
            try {
                var manifest=IOPath.Combine(folder,"package.json");
                if (!File.Exists(manifest) || new FileInfo(manifest).Length>1024*1024) return "";
                var obj=new JavaScriptSerializer().DeserializeObject(File.ReadAllText(manifest)) as Dictionary<string,object>;
                object name,bin;
                if (obj==null || !obj.TryGetValue("name",out name) || !type.Packages.Contains(name as string) ||
                    !obj.TryGetValue("bin",out bin)) return "";
                var bins=bin as Dictionary<string,object>;
                foreach (var command in type.Commands) {
                    object value=bin;
                    if (bins!=null && !bins.TryGetValue(command,out value)) continue;
                    string relative=value as string;
                    if (String.IsNullOrWhiteSpace(relative) || IOPath.IsPathRooted(relative)) continue;
                    var result=Locate(IOPath.Combine(folder,relative.Replace('/','\\')));
                    if (result!="" && InFolder(result,folder) && IsCliFile(result) &&
                        (expected==null || SameFolder(expected,result))) return result;
                }
            } catch (Exception) { }
            return "";
        }
        static bool IsCliFile(string path)
        {
            return new[]{".exe",".mjs",".js",".cjs"}.Contains(IOPath.GetExtension(path),StringComparer.OrdinalIgnoreCase) ||
                IOPath.GetExtension(path)=="" || path.EndsWith(".ts",StringComparison.OrdinalIgnoreCase);
        }
        static string PackageIn(string root,ClientType type)
        {
            foreach (var package in type.Packages) {
                string bin=PackageEntry(IOPath.Combine(root,package.Replace('/','\\')),type);
                if (bin!="") return bin;
            }
            return "";
        }
        static string PackageNear(string folder,ClientType type)
        {
            if (type.Packages.Length==0) return "";
            foreach (var root in new[]{IOPath.Combine(folder,"node_modules"),IOPath.Combine(folder,@"..\node_modules"),
                IOPath.Combine(folder,@"..\lib\node_modules"),IOPath.Combine(folder,@"..\install\global\node_modules")}) {
                var entry=PackageIn(root,type);
                if (entry!="") return entry;
            }
            return "";
        }
        static string DirectPackageFile(string path,ClientType type)
        {
            var parent=IOPath.GetDirectoryName(path);
            for (int level=0;level<6 && !String.IsNullOrEmpty(parent);level++) {
                string program=PackageEntry(parent,type,path);
                if (SameFolder(program,path)) return program;
                parent=IOPath.GetDirectoryName(parent);
            }
            return "";
        }
        static bool IsDesktopProgram(string path)
        {
            if (String.IsNullOrEmpty(path)) return false;
            var root=IOPath.GetDirectoryName(path);
            return File.Exists(IOPath.Combine(root,@"resources\app.asar")) ||
                   File.Exists(IOPath.Combine(root,@"resources.pak"));
        }
        static string StoreApplication(string prefix,string exe)
        {
            try {
                using(var root=Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages")) {
                    if (root==null) return "";
                    foreach (var key in root.GetSubKeyNames().Where(name=>name.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))) {
                        using (var item=root.OpenSubKey(key)) {
                            string path=item==null?null:item.GetValue("PackageRootFolder") as string;
                            if (String.IsNullOrWhiteSpace(path)) continue;
                            var candidate=FirstFile(IOPath.Combine(path,"app",exe),IOPath.Combine(path,exe));
                            if (candidate!="") return candidate;
                        }
                    }
                }
            } catch (Exception) { }
            return "";
        }

        static string RunningDesktop(string name)
        {
            foreach (var process in System.Diagnostics.Process.GetProcessesByName(name)) {
                using (process) {
                    try {
                        string path=Locate(process.MainModule.FileName);
                        if (path!="" && (IsDesktopProgram(path) || name=="opencode-desktop")) return path;
                    } catch (Exception) { }
                }
            }
            return "";
        }
        static IEnumerable<string> VersionFolders(string directory)
        {
            try {
                if (!Directory.Exists(directory)) return new string[0];
                return Directory.GetDirectories(directory).Where(path=>System.Text.RegularExpressions.Regex.IsMatch(
                    IOPath.GetFileName(path),@"^[0-9]+(?:\.[0-9]+){1,3}(?:-[0-9a-zA-Z.-]+)?$"))
                    .OrderByDescending(path=> {
                        Version parsed;
                        return Version.TryParse(IOPath.GetFileName(path).Split('-')[0],out parsed)?parsed:new Version();
                    }).ThenByDescending(path=>Directory.GetLastWriteTimeUtc(path)).ToArray();
            } catch (Exception) { return new string[0]; }
        }
        static string ClaudeDesktopCommand()
        {
            foreach (var root in new [] { LocalPath("Claude-3p"),LocalPath("Claude"),AppDataPath("Claude-3p"),AppDataPath("Claude") }) {
                foreach (string release in VersionFolders(IOPath.Combine(root,"claude-code"))) {
                    try {
                        string direct=Locate(IOPath.Combine(release,"claude.exe"));
                        if (direct!="" && !IsDesktopProgram(direct)) return direct;
                        foreach (string build in Directory.GetDirectories(release).OrderByDescending(Directory.GetLastWriteTimeUtc)) {
                            if (!System.Text.RegularExpressions.Regex.IsMatch(IOPath.GetFileName(build),@"^[a-fA-F0-9]{6,64}$")) continue;
                            string cli=Locate(IOPath.Combine(build,"claude.exe"));
                            if (cli!="" && !IsDesktopProgram(cli)) return cli;
                        }
                    } catch (Exception) { }
                }
            }
            return "";
        }
        static string WorkBuddyCommand(string desktop)
        {
            string root=IOPath.GetDirectoryName(desktop);
            foreach (string release in VersionFolders(IOPath.Combine(root,"versions")).Concat(new[]{root})) {
                string entry=Locate(IOPath.Combine(release,@"resources\app.asar.unpacked\cli\dist\codebuddy-lite-wb.mjs"));
                if (entry!="") return entry;
            }
            return "";
        }
        static string WorkBuddyRuntime()
        {
            foreach (var root in VersionFolders(HomePath(@".workbuddy\binaries\node\versions"))) {
                var runtime=Locate(IOPath.Combine(root,"node.exe"));
                if (runtime!="") return runtime;
            }
            return "";
        }
        static string DesktopLocation(string kind)
        {
            switch(kind) {
                case "claude-desktop":
                    string claude=FirstFile(LocalPath(@"AnthropicClaude\Claude.exe"),LocalPath(@"Programs\Claude\Claude.exe"),
                        LocalPath(@"Claude\Claude.exe"),ProgramPath(@"Claude\Claude.exe"),StoreApplication("Claude_","Claude.exe"),
                        StoreApplication("Anthropic.Claude","Claude.exe"));
                    if (claude=="") claude=RunningDesktop("claude");
                    if (claude=="") claude=RegisteredProgram("Claude");
                    return claude!="" && (IsDesktopProgram(claude) || claude.IndexOf("AnthropicClaude",StringComparison.OrdinalIgnoreCase)>=0)?claude:"";
                case "workbuddy":
                    var workbuddy=FirstFile(LocalPath(@"Programs\WorkBuddy\WorkBuddy.exe"),LocalPath(@"WorkBuddy\WorkBuddy.exe"),
                        ProgramPath(@"WorkBuddy\WorkBuddy.exe"));
                    return workbuddy==""?RegisteredProgram("WorkBuddy"):workbuddy;
                case "antigravity":
                    return FirstFile(LocalPath(@"Programs\Antigravity\Antigravity.exe"),ProgramPath(@"Antigravity\Antigravity.exe"));
                case "opencode":
                    return OptionalDesktop(kind,"OpenCode","ai.opencode.desktop","OpenCode");
                case "minimax":
                    return OptionalDesktop(kind,"MiniMax Code","MiniMax Code");
                case "kimi":
                    return OptionalDesktop(kind,"Kimi Code","Kimi Code");
                default:return "";
            }
        }

        static string BundledEntry(string desktop,ClientType type)
        {
            if (desktop=="") return "";
            if (type.Key=="workbuddy") {
                string wb=WorkBuddyCommand(desktop);
                if (wb!="") return wb;
            }
            string parent=IOPath.GetDirectoryName(desktop);
            string[] roots={parent,IOPath.Combine(parent,"resources"),IOPath.Combine(parent,@"resources\app"),
                IOPath.Combine(parent,@"resources\app.asar.unpacked"),IOPath.Combine(parent,@"resources\cli")};
            foreach (var root in roots) {
                string[] names=type.Key=="claude-desktop"?new[]{@"bin\claude.exe",@"claude-code\claude.exe","claude-code.exe"}:
                    type.Key=="workbuddy"?new[]{@"bin\codebuddy.exe",@"cli\codebuddy.exe","codebuddy.exe"}:
                    type.Key=="opencode"?new[]{"opencode-cli.exe",PathForArchitecture()}:
                    type.Key=="minimax"?new[]{"mcode.exe",@"bin\mcode.exe"}:
                    type.Key=="kimi"?new[]{"kimi.exe",@"bin\kimi.exe"}:
                    new[]{@"bin\agy.exe","agy.exe"};
                foreach (string filename in names) {
                    string candidate=Locate(IOPath.Combine(root,filename));
                    if (candidate!="" && !SameFolder(candidate,desktop)) return candidate;
                }
                string entry=PackageIn(IOPath.Combine(root,"node_modules"),type);
                if (entry!="") return entry;
            }
            if (type.Key=="claude-desktop") return ClaudeDesktopCommand();
            if (type.Key=="opencode") {
                foreach (string build in VersionFolders(AppDataPath(@"rune-opencode.stable\cli"))) {
                    string cached=Locate(IOPath.Combine(build,"opencode-cli.exe"));
                    if (cached!="") return cached;
                }
            }
            return "";
        }
        static string PathForArchitecture()
        {
            return Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE")=="ARM64"?
                "opencode-cli-aarch64-pc-windows-msvc.exe":"opencode-cli-x86_64-pc-windows-msvc.exe";
        }

        static IEnumerable<string> CommandFolders(ClientType type)
        {
            foreach (var directory in (Environment.GetEnvironmentVariable("PATH")??"").Split(';')) {
                string path=Environment.ExpandEnvironmentVariables(directory.Trim().Trim('"'));
                if (IsDrivePath(path) && path.IndexOfAny(IOPath.GetInvalidPathChars())<0) yield return path;
            }
            yield return HomePath(@".local\bin");
            yield return HomePath(@".bun\bin");
            yield return HomePath(@"scoop\shims");
            yield return AppDataPath("npm");
            yield return LocalPath("pnpm");
            yield return LocalPath(@"Microsoft\WinGet\Links");
            if (type.Key=="hermes") {
                string home=Environment.GetEnvironmentVariable("HERMES_HOME");
                if (IsDrivePath(home)) yield return IOPath.Combine(home,"bin");
                yield return LocalPath(@"hermes\bin");
                yield return LocalPath(@"hermes\hermes-agent\venv\Scripts");
                yield return LocalPath(@"hermes\hermes-agent\.venv\Scripts");
                yield return HomePath(@".hermes\bin");
                yield return HomePath(@".hermes\hermes-agent\venv\Scripts");
                yield return HomePath(@".hermes\hermes-agent\.venv\Scripts");
            }
            if (type.Key=="grok") {
                string home=Environment.GetEnvironmentVariable("GROK_HOME");
                if (IsDrivePath(home)) yield return IOPath.Combine(home,"bin");
                yield return HomePath(@".grok\bin");
            }
            if (type.Key=="antigravity") {
                yield return LocalPath(@"agy\bin");
                yield return HomePath(@".antigravity\bin");
            }
            if (type.Key=="minimax") {
                yield return HomePath(@".minimax-code\bin");
                yield return HomePath(@".minimax\bin");
            }
            if (type.Key=="kimi") yield return HomePath(@".kimi\bin");
            if (type.Key=="opencode") yield return HomePath(@".opencode\bin");
            if (type.Key=="omp") yield return LocalPath("omp");
            if (type.Key=="qoder") yield return HomePath(@".qoder\bin");
            if (type.Key=="copilot") yield return HomePath(@".copilot\bin");
            if (type.Key=="codebuddy") yield return HomePath(@".codebuddy\bin");
        }

        static string CommandLineEntry(ClientType type)
        {
            string local=LocalToolEntry(type);
            if (local!="") return local;
            foreach (var folder in CommandFolders(type).Distinct(StringComparer.OrdinalIgnoreCase)) {
                foreach (var command in type.Commands) {
                    var executable=Locate(IOPath.Combine(folder,command+".exe"));
                    if (executable!="" && !IsDesktopProgram(executable)) return executable;
                    if (type.Packages.Length!=0 && (File.Exists(IOPath.Combine(folder,command+".cmd")) ||
                        File.Exists(IOPath.Combine(folder,command+".ps1")))) {
                        var resolved=PackageNear(folder,type);
                        if (resolved!="") return resolved;
                    }
                }
            }
            if (type.Packages.Length==0) return "";
            foreach (string folder in new[]{AppDataPath(@"npm\node_modules"),LocalPath(@"pnpm\global\5\node_modules"),
                    HomePath(@".bun\install\global\node_modules"),ProgramPath(@"nodejs\node_modules")}) {
                var resolved=PackageIn(folder,type);
                if (resolved!="") return resolved;
            }
            if (type.Key=="minimax") {
                var entry=FirstFile(HomePath(@".minimax-code\cli.js"),HomePath(@".minimax-code\lib\cli.js"));
                if (entry!="") return entry;
            }
            return "";
        }
        static string AlternateEntry(ClientType type,string manual)
        {
            string file=IOPath.GetFileName(manual);
            string extension=IOPath.GetExtension(file).ToLowerInvariant();
            string stem=IOPath.GetFileNameWithoutExtension(file);
            if (type.Commands.Contains(stem,StringComparer.OrdinalIgnoreCase)) {
                if (extension==".exe" && !IsDesktopProgram(manual)) return manual;
                if (extension==".cmd" || extension==".ps1") return PackageNear(IOPath.GetDirectoryName(manual),type);
            }
            if (type.Key=="opencode" && (file.Equals("opencode-cli.exe",StringComparison.OrdinalIgnoreCase) ||
                file.Equals(PathForArchitecture(),StringComparison.OrdinalIgnoreCase))) return manual;
            if (type.Key=="claude-desktop" && file.Equals("claude-code.exe",StringComparison.OrdinalIgnoreCase)) return manual;
            return IsCliFile(manual)?DirectPackageFile(manual,type):"";
        }
        static bool NeedsDesktop(string kind) { return kind=="claude-desktop" || kind=="workbuddy"; }
        static void IdentifyClient(ClientType type,string manual,Installation info,string desktopOverride)
        {
            bool paired=NeedsDesktop(type.Key);
            bool gui=HasDesktopChoice(type.Key) || type.Key=="antigravity";
            string desktop="";
            if (gui && !String.IsNullOrWhiteSpace(desktopOverride)) {
                desktop=Locate(desktopOverride);
                var expected=DesktopFiles(type.Key).Replace(";"," 或 ");
                if (!MatchesDesktop(type.Key,desktop)) {
                    info.Problem="请在桌面程序一栏选择 "+expected+" 的桌面版安装文件。";return;
                }
            } else if (gui) desktop=DesktopLocation(type.Key);
            string entry="";
            if (manual!="") {
                if (paired && SameFolder(manual,desktop)) {
                    info.Problem="后台命令不能与桌面程序相同。留空可查找内置入口。";return;
                }
                if (!paired && gui && (MatchesDesktop(type.Key,manual) || SameFolder(desktop,manual))) {
                    desktop=manual;
                    entry=BundledEntry(desktop,type);
                    if (entry=="") entry=CommandLineEntry(type);
                } else {
                    entry=type.Key=="workbuddy" && IOPath.GetFileName(manual).Equals("codebuddy-lite-wb.mjs",StringComparison.OrdinalIgnoreCase)
                        ?manual:AlternateEntry(type,manual);
                    if (entry=="") {
                        info.Problem="路径与 "+type.Name+" 不匹配。请指定 "+type.Commands[0]+".exe 或对应的官方命令入口。";
                        return;
                    }
                }
            } else {
                if (gui && desktop!="") entry=BundledEntry(desktop,type);
                if (entry=="" && !paired) entry=CommandLineEntry(type);
            }
            if (paired && desktop=="") {
                info.Problem="未找到 "+type.Name+" 桌面应用。独立的 "+type.Commands[0]+" 命令请在对应的命令行客户端中配置。";
                return;
            }
            info.Product=desktop!=""?desktop:entry;
            if (entry=="") {
                info.Problem=info.Product==""?"未找到 "+type.Name+"。请安装后重新检查，或指定本机入口。":
                    "已安装桌面端，缺少可回传结果的后台入口。请在配置中指定 "+type.Commands[0]+" 命令。";
                return;
            }
            if (entry.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)) info.Program=entry;
            else {
                info.Entry=entry;
                bool bun=type.Key=="omp" || entry.EndsWith(".ts",StringComparison.OrdinalIgnoreCase);
                info.Program=type.Key=="workbuddy" && entry.EndsWith("codebuddy-lite-wb.mjs",StringComparison.OrdinalIgnoreCase)
                    ?WorkBuddyRuntime():"";
                string managed=ClientTools(type.Key);
                if (!bun && managed!="" && entry.StartsWith(WithSeparator(managed),StringComparison.OrdinalIgnoreCase))
                    info.Program=Locate(IOPath.Combine(managed,"node.exe"));
                if (info.Program=="") info.Program=NodeRuntime(IOPath.GetDirectoryName(entry),bun);
                if (info.Program=="") info.Problem="找到了客户端命令，缺少 "+(bun?"Bun":"Node.js")+" 运行环境。";
            }
        }
    }
}
