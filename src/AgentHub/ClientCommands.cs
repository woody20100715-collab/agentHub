using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using IOPath=System.IO.Path;

namespace AgentHub
{
    internal partial class Desk
    {
        static bool TextOnly(string kind,bool writable)
        {
            return kind=="grok" || (!writable && (kind=="minimax" || kind=="hermes"));
        }

        static void ConfigureAdditionalClient(Launch launch,Client client,Installation install,string prompt,bool writable)
        {
            var args=launch.Arguments;
            string directory=launch.Directory;
            string fileTools=writable?"Read,Glob,Grep,Edit,Write":"Read,Glob,Grep";
            string mode=writable?"acceptEdits":"plan";
            string help=install.InterfaceHelp;
            if (TextOnly(client.Kind,writable)) {
                prompt="本次仅做文本处理，不能访问工作文件或使用工具。如缺少资料，请明确说明。\n"+prompt;
            }
            switch (client.Kind) {
                case "claude":
                case "claude-desktop":
                case "workbuddy":
                case "codebuddy":
                case "qoder":
                    if (client.Kind=="qoder") mode=writable?"accept_edits":"plan";
                    bool events=help.Contains("stream-json") && HelpContains(help,"--verbose") && client.Kind!="qoder";
                    if (client.Kind=="claude-desktop" && HelpContains(help,"--restricted"))
                        args.Add("--restricted");
                    if (events) {
                        args.Add("--verbose");launch.Format="claude-events";
                    }
                    if (HelpContains(help,"--add-dir"))
                        args.AddRange(new[]{"--add-dir",directory});
                    args.AddRange(new[]{"--output-format",events?"stream-json":"text","--no-session-persistence","--strict-mcp-config",
                        "--permission-mode",mode,"--tools",fileTools,"--print"});
                    if (client.Kind=="claude" || client.Kind=="claude-desktop") launch.Input=prompt;
                    else args.Add(prompt);
                    break;
                case "gemini":
                    args.AddRange(new[]{"--approval-mode",writable?"auto_edit":"plan","--output-format","text","--prompt",prompt});
                    break;
                case "grok":
                    if (HelpContains(help,"--no-auto-update")) args.Add("--no-auto-update");
                    args.AddRange(new[]{"--cwd",directory,"--output-format","plain","--single",prompt});
                    break;
                case "opencode":
                    args.AddRange(new[]{"run","--agent",writable?"build":"plan","--format","json"});
                    if (HelpContains(help,"--dir")) { args.Add("--dir");args.Add(directory); }
                    args.Add(prompt);
                    launch.Format="opencode";
                    string edit=writable?"allow":"deny";
                    if (Regex.IsMatch(install.Version,@"(^|\s|v)[2-9]\.\d")) {
                        launch.Variables["OPENCODE_CONFIG_CONTENT"]=
                            "{\"permissions\":[{\"action\":\"shell\",\"resource\":\"*\",\"effect\":\"deny\"},"+
                            "{\"action\":\"subagent\",\"resource\":\"*\",\"effect\":\"deny\"},"+
                            "{\"action\":\"edit\",\"resource\":\"*\",\"effect\":\""+edit+"\"}]}";
                    } else {
                        launch.Variables["OPENCODE_CONFIG_CONTENT"]=
                            "{\"permission\":{\"*\":\"deny\",\"read\":\"allow\",\"glob\":\"allow\",\"grep\":\"allow\",\"list\":\"allow\",\"edit\":\""+edit+"\"}}";
                    }
                    break;
                case "openclaw":
                    string tools=writable?"[\"read\",\"write\",\"edit\",\"apply_patch\"]":"[\"read\"]";
                    args.AddRange(new[]{"agent","exec","--message-file","-","--cwd",directory,"--json","--config-override",
                        "{\"tools\":{\"allow\":"+tools+",\"fs\":{\"workspaceOnly\":true},\"exec\":{\"security\":\"deny\"}}}"});
                    launch.Input=prompt;
                    launch.Format="openclaw";
                    break;
                case "hermes":
                    args.AddRange(new[]{"chat","--quiet","--toolsets",writable?"file":"todo"});
                    if (HelpContains(help,"--query-file")) {
                        args.AddRange(new[]{"--query-file","-"});
                        launch.Input=prompt;
                    } else args.AddRange(new[]{"--query",prompt});
                    break;
                case "pi":
                case "omp":
                    if (client.Kind=="pi") args.Add("--no-extensions");
                    else args.Add("--no-tools");
                    string searchTools=client.Kind=="omp"?"read,grep,glob":"read,grep,find,ls";
                    args.AddRange(new[]{"--no-session","--tools",searchTools+(writable?",edit,write":""),"--print",prompt});
                    break;
                case "minimax":
                    args.AddRange(new[]{"exec","--input","-","--input-format","json","--cwd",directory,
                        "--mode",writable?"standard":"lightweight","--permission","smart","--output-format","stream-json"});
                    launch.Input=new JavaScriptSerializer().Serialize(new { prompt=prompt });
                    launch.Format="minimax";
                    break;
                case "kimi":
                    launch.AgentPath=IOPath.Combine(IOPath.GetTempPath(),"agenthub-kimi-"+Guid.NewGuid().ToString("N")+".md");
                    launch.AgentDefinition="---\nname: hub-worker\ndescription: Handle a single local task\ntools:\n  - Read\n  - Grep\n  - Glob\n"+
                        (writable?"  - Edit\n  - Write\n":"")+"---\nFollow the current task. Use only permitted files in the work directory.\n";
                    args.AddRange(new[]{"--agent-file",launch.AgentPath,"--output-format","text","--prompt",prompt});
                    break;
                case "antigravity":
                    args.AddRange(new[]{"--sandbox","--mode",writable?"accept-edits":"plan","--output-format","text","--print",prompt});
                    break;
                case "copilot":
                    args.AddRange(new[]{"--silent","--no-ask-user","--disable-builtin-mcps","--available-tools",
                        writable?"view,grep,glob,edit,create":"view,grep,glob","--allow-tool","read"});
                    if (writable) args.AddRange(new[]{"--allow-tool","write"});
                    args.AddRange(new[]{"--prompt",prompt});
                    break;
                default:throw new InvalidOperationException("未找到客户端的后台命令。");
            }
        }

        static string TextField(Dictionary<string,object> item,string field)
        {
            object value;
            return item!=null && item.TryGetValue(field,out value)?value as string??"":"";
        }
        static Dictionary<string,object> ObjectField(Dictionary<string,object> item,string field)
        {
            object value;
            return item!=null && item.TryGetValue(field,out value)?value as Dictionary<string,object>:null;
        }
        static string ClientAnswer(string format,string output,out string fault)
        {
            fault="";
            const string empty="客户端没有返回完整的任务结果。请确认该版本的后台输出格式。";
            if (output.Length>262144) { fault="客户端输出过长，请分批处理。";return ""; }
            string text=Regex.Replace(output,@"\x1b\[[0-9;?]*[a-zA-Z]","").Trim();
            var json=new JavaScriptSerializer { MaxJsonLength=1048576,RecursionLimit=64 };
            try {
                if (format=="text") return text;
                if (format=="openclaw") {
                    var item=json.DeserializeObject(text) as Dictionary<string,object>;
                    var final=TextField(item,"final");
                    if (item==null || final.Trim()=="" || ObjectField(item,"error")!=null || TextField(item,"status")=="failed")
                        fault=empty;
                    return fault==""?final.Trim():"";
                }
                var parts=new StringBuilder();
                foreach (var record in text.Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries)) {
                    string line=record.Trim();
                    if (!line.StartsWith("{",StringComparison.Ordinal)) continue;
                    var item=json.DeserializeObject(line) as Dictionary<string,object>;
                    string kind=TextField(item,"type");
                    if (kind=="error" || kind=="exec.failed") { fault=UserError(line);return ""; }
                    if (format=="minimax" && (kind=="exec.completed" || kind=="exec.result")) {
                        var result=kind=="exec.completed"?ObjectField(item,"result"):item;
                        var final=TextField(result,"output");
                        if (TextField(result,"status")=="succeeded" && final.Trim()!="") return final.Trim();
                        fault=empty;return "";
                    }
                    if (format=="opencode" && kind=="text") {
                        var part=ObjectField(item,"part");
                        string message=TextField(part,"text");
                        if (message=="") message=TextField(item,"text");
                        if (!String.IsNullOrWhiteSpace(message)) parts.AppendLine(message);
                    }
                }
                if (parts.Length!=0) return parts.ToString().Trim();
            } catch (InvalidOperationException) { }
              catch (ArgumentException) { }
            fault=empty;return "";
        }
    }
}
