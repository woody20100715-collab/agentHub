using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using IOPath=System.IO.Path;

namespace AgentHub
{
    internal partial class Desk
    {
        sealed class ClientType
        {
            public readonly string Key,Name,Interface,Guide;
            public readonly string[] Commands,Packages,HelpPath,RequiredOptions;
            public ClientType(string key,string name,string command,string packages,string helpPath,string requiredOptions,string guide)
            {
                Key=key;Name=name;
                Commands=Parts(command);Packages=Parts(packages);HelpPath=Parts(helpPath);
                RequiredOptions=Parts(requiredOptions);Guide=guide;
                Interface=Commands[0]+(helpPath.Length==0?"":" "+helpPath);
            }
            static string[] Parts(string text) { return text.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries); }
            public string Subtitle {
                get {
                    if (Key=="codex") return "Codex CLI";
                    if (Key=="dsh") return "DSH · headless";
                    if (Key=="zcode") return "ZCode CLI";
                    if (Key=="claude-desktop") return Translate("桌面版 · Code 后台");
                    if (Key=="workbuddy") return Translate("桌面版 · WorkBuddy Code");
                    return Interface;
                }
            }
            public bool Matches(string text)
            {
                return (Name+" "+Interface+" "+Key+" "+String.Join(" ",Commands)).IndexOf(text,StringComparison.OrdinalIgnoreCase)>=0;
            }
        }

        static readonly ClientType[] Catalog={
            new ClientType("codex","Codex","codex","@openai/codex","exec",
                "--sandbox --output-last-message --ephemeral --no-subagents --cd","可使用桌面版自带的后台入口，或选择独立的 codex.exe。"),
            new ClientType("dsh","DeepSeek Harness","dsh","","--profile headless",
                "--permission-mode --approval-policy stdin","识别 DeepSeek Harness 桌面版及其内置 DSH 命令。也支持独立的 dsh.exe。"),
            new ClientType("zcode","ZCode","zcode","","",
                "--prompt --mode --cwd --disallowed-tools","可选择 ZCode.exe 或随附的 zcode.cjs。支持会话接口的版本可以按角色选择模型和强度。"),
            new ClientType("claude","Claude Code","claude","@anthropic-ai/claude-code","",
                "--print --output-format --tools --permission-mode --no-session-persistence --strict-mcp-config","使用 Claude Code 命令行。请选择 claude.exe 或对应的 npm 入口。"),
            new ClientType("claude-desktop","Claude Desktop","claude","@anthropic-ai/claude-code","",
                "--print --output-format --tools --permission-mode --no-session-persistence --strict-mcp-config","自动识别 Claude 桌面版和它下载的 Code 后台。桌面聊天和后台命令的授权可能不同。"),
            new ClientType("gemini","Gemini CLI","gemini","@google/gemini-cli","",
                "--prompt --output-format --approval-mode","使用 Gemini CLI。请在客户端完成登录，并使用支持计划模式的版本。"),
            new ClientType("grok","Grok Build","grok grok-build","","",
                "--single --cwd --output-format","使用 grok 单次任务模式，不自动批准工具请求。请在客户端核对权限。"),
            new ClientType("opencode","OpenCode","opencode","opencode-ai","run",
                "--format --agent","自动识别 OpenCode 桌面版及随附的 opencode-cli.exe，也可以单独配置 opencode 命令。"),
            new ClientType("openclaw","OpenClaw","openclaw","openclaw","agent exec",
                "--message-file --config-override --cwd --json","使用 agent exec 临时会话，沿用客户端自身的服务配置。不会向聊天频道投递消息。"),
            new ClientType("hermes","Hermes","hermes","","chat",
                "--query --quiet --toolsets","使用 Hermes Agent 的 Windows 命令行，只读模式处理文本，可写模式启用文件工具。"),
            new ClientType("pi","Pi","pi","@earendil-works/pi-coding-agent @mariozechner/pi-coding-agent","",
                "--print --tools --no-session --no-extensions","使用 Pi Coding Agent 命令行，临时会话限制为指定的本地工具。"),
            new ClientType("minimax","MiniMax Code","mcode","@minimax-ai/code","exec",
                "--cwd --mode --permission --output-format --input --input-format","分别识别 MiniMax Code 桌面版和 mcode 命令。桌面端能聊天时，后台仍可能需要单独登录。"),
            new ClientType("kimi","Kimi Code","kimi","@moonshot-ai/kimi-code @moonshot-ai/kimi-cli","",
                "--prompt --agent-file --output-format","分别识别 Kimi Code 桌面版和 kimi 命令。后台需要支持 Markdown 智能体文件的版本。"),
            new ClientType("antigravity","Antigravity","agy","","",
                "--print --mode --sandbox --output-format","使用 Antigravity CLI 的 agy.exe。单独的图形界面没有单次任务参数。"),
            new ClientType("omp","Oh My Pi","omp omp-windows-x64 omp-windows-arm64","@oh-my-pi/pi-coding-agent","",
                "--print --tools --no-tools --no-session","使用 Oh My Pi 的 omp 命令。JavaScript 入口需要 Bun 运行环境。"),
            new ClientType("copilot","GitHub Copilot CLI","copilot","@github/copilot","",
                "--prompt --silent --available-tools --disable-builtin-mcps --no-ask-user","使用独立 GitHub Copilot CLI，需在该客户端完成登录。"),
            new ClientType("workbuddy","WorkBuddy","codebuddy cbc codebuddy-code","@tencent-ai/codebuddy-code","",
                "--print --permission-mode --output-format --tools --strict-mcp-config --no-session-persistence","优先使用 WorkBuddy 内置的后台命令。若后台独立要求登录，请在该命令中完成授权。"),
            new ClientType("codebuddy","CodeBuddy CLI","codebuddy cbc codebuddy-code","@tencent-ai/codebuddy-code","",
                "--print --permission-mode --output-format --tools --strict-mcp-config --no-session-persistence","使用独立 CodeBuddy Code 命令行，支持 codebuddy 和 cbc。"),
            new ClientType("qoder","Qoder CLI","qoder qodercli","@qoder-ai/qodercli","",
                "--print --permission-mode --output-format --tools --strict-mcp-config --no-session-persistence","使用 qoder 或 qodercli 的非交互模式。请先在客户端完成账号配置。")
        };
        static ClientType FindType(string kind) { return Catalog.FirstOrDefault(item=>item.Key==kind); }
        static bool IsBuiltin(Client client) { return client.Id==client.Kind && FindType(client.Kind)!=null; }
        static List<Client> DefaultProfiles()
        {
            return Catalog.Select(item=>new Client(item.Key,item.Key,item.Name)).ToList();
        }
        static List<Client> MergeCatalog(List<Client> saved)
        {
            if (saved==null || saved.Count<3 || saved.Any(item=>item==null || String.IsNullOrWhiteSpace(item.Id) ||
                FindType(item.Kind)==null || String.IsNullOrWhiteSpace(item.Name) || (FindType(item.Id)!=null && item.Kind!=item.Id)) ||
                saved.Select(item=>item.Id).Distinct().Count()!=saved.Count ||
                Catalog.Take(3).Any(type=>!saved.Any(item=>item.Id==type.Key))) throw new InvalidDataException();
            var result=new List<Client>();
            foreach (var type in Catalog) {
                var existing=saved.FirstOrDefault(item=>item.Id==type.Key);
                if (existing==null) {
                    string label=type.Name;
                    int suffix=1;
                    while (saved.Any(item=>String.Equals(label,item.Name,StringComparison.OrdinalIgnoreCase)))
                        label=type.Name+" · 内置 "+(suffix++);
                    existing=new Client(type.Key,type.Key,label);
                }
                result.Add(existing);
            }
            result.AddRange(saved.Where(item=>!IsBuiltin(item)));
            return result;
        }
        static bool SupportsInterface(ClientType type,string help)
        {
            return type!=null && type.RequiredOptions.All(flag=>HelpContains(help,flag));
        }
        static bool HelpContains(string help,string flag)
        {
            return Regex.IsMatch(help,@"(?<![a-zA-Z0-9_-])"+Regex.Escape(flag)+@"(?![a-zA-Z0-9_-])",RegexOptions.IgnoreCase);
        }
    }
}
