using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using IOPath=System.IO.Path;

namespace AgentHub
{
    internal partial class Desk
    {
        static bool CanSignIn(Client client)
        {
            return SignInArguments(client.Kind)!=null;
        }
        static string[] SignInArguments(string kind)
        {
            switch (kind) {
                case "claude":
                case "claude-desktop": return new[]{"auth","login"};
                case "opencode": return new[]{"auth","login"};
                case "minimax":
                case "kimi":
                case "copilot":
                case "qoder":
                case "antigravity":
                case "grok":
                case "omp": return new[]{"login"};
                case "hermes": return new[]{"model"};
                case "openclaw": return new[]{"configure","--section","model"};
                case "pi":
                case "codebuddy":
                case "workbuddy":
                case "gemini": return new string[0];
                default: return null;
            }
        }
        static string SetupLabel(Client client)
        {
            return client.Kind=="openclaw" || client.Kind=="hermes"?"配置模型":
                client.Kind=="omp" || client.Kind=="pi"?"登录选模型":"去登录";
        }
        static string LoginTip(Client client)
        {
            switch (client.Kind) {
                case "claude": return "在 Claude Code 中登录，完成后回来复测。";
                case "claude-desktop": return "桌面端已登录时，内置的 Claude Code 仍可能需要单独登录。";
                case "codebuddy":
                case "workbuddy": return "在打开的终端中按提示登录，或输入 /login。";
                case "gemini": return "在 Gemini CLI 中选择登录方式，也可输入 /auth。";
                case "openclaw": return "在官方配置向导中选择模型服务并登录。";
                case "hermes": return "在 Hermes 中选择模型服务并完成授权。";
                case "pi": return "在 Pi 中输入 /login，再用 /model 选择模型。";
                case "omp": return "选择模型服务并登录，必要时再用 /model 选模型。";
                case "copilot": return "在 GitHub 页面完成设备授权，回来后复测。";
                case "grok": return "在 Grok 的官方窗口登录后复测。";
                case "qoder": return "在 Qoder 的官方窗口登录后复测。";
                default:return Message("在 {0} 的官方登录流程中授权，完成后回来复测。",client.Name);
            }
        }
        static ProcessStartInfo SignInCommand(Client client,Installation install,string directory)
        {
            if (!CanSignIn(client) || !install.Ready || !File.Exists(install.Program))
                throw new IOException("请重新检查客户端安装和后台入口。");
            var command=new System.Collections.Generic.List<string>();
            if (install.Entry!="") command.Add(install.Entry);
            command.AddRange(SignInArguments(client.Kind));
            return new ProcessStartInfo {
                FileName=install.Program,Arguments=String.Join(" ",command.Select(QuoteArg)),WorkingDirectory=directory,
                UseShellExecute=true,WindowStyle=ProcessWindowStyle.Normal
            };
        }
        void OpenSignIn(Client client)
        {
            try {
                var current=Detect(client);
                if (client.Health.Install.Identity!=current.Identity) {
                    Notice("后台入口已变更，请重新检查安装");return;
                }
                string directory=IOPath.Combine(IOPath.GetTempPath(),"AgentHub-login",Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(directory);
                var login=Process.Start(SignInCommand(client,current,directory));
                if (login!=null) {
                    login.Exited+=delegate {
                        try { Directory.Delete(directory,false); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                        login.Dispose();
                    };
                    login.EnableRaisingEvents=true;
                }
                Notice(LoginTip(client));
            } catch (Exception) { Notice("无法打开登录窗口，请重新检查后台入口"); }
        }
    }
}
