using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace AgentHub
{
    internal partial class Desk
    {
        sealed class ClientEvents
        {
            readonly Launch launch;
            readonly JavaScriptSerializer reader=new JavaScriptSerializer { MaxJsonLength=8388608,RecursionLimit=90 };
            string answer="",last="";
            public string Problem="";
            public bool Structured { get { return launch.Format.EndsWith("-events",StringComparison.Ordinal); } }
            public ClientEvents(Launch command) { launch=command; }

            void Emit(string message)
            {
                if (launch.Report==null || String.IsNullOrEmpty(message) || message==last) return;
                last=message;launch.Report(message);
            }
            void PublicSummary(string value)
            {
                if (!String.IsNullOrWhiteSpace(value)) Emit("思考摘要 · "+SafeNote(value));
            }
            void Observe(Map record)
            {
                string type=TextField(record,"type");
                if ((type=="session" && launch.Format=="dsh-events") ||
                    (type=="system" && TextField(record,"subtype")=="init")) {
                    string reported=TextField(record,"cwd");
                    if (launch.Guard!=null) {
                        if (!launch.Guard.Confirm(reported)) { Problem=WrongWorkspace;return; }
                        Emit("客户端已回报所选工作目录");
                    }
                    if (reported!="" && !BoundFolder.SameLocation(reported,launch.Directory)) {
                        Problem=WrongWorkspace;return;
                    }
                }
                if (Problem==WrongWorkspace) return;
                if (launch.Format=="dsh-events") {
                    if (type=="session") Emit("已建立后台会话");
                    if (type=="thinking") Emit("正在思考");
                    if (type=="text") Emit("正在生成回复");
                    if (type=="tool" || type=="tool_start" || type=="tool-call") Emit("正在调用工具");
                    if (type=="thinking_summary" || type=="reasoning_summary") PublicSummary(TextField(record,"text"));
                    if (type=="error") Problem=UserError(TextField(record,"message"));
                    if (type=="final") {
                        answer=TextField(record,"text").Trim();
                        string reason=TextField(record,"reason");
                        if (reason=="error" || reason=="cancelled" || reason=="aborted")
                            Problem=UserError(answer);
                    }
                    return;
                }
                if (launch.Format=="codex-events") {
                    var item=ObjectField(record,"item");
                    string eventType=TextField(item,"type");
                    if (type=="thread.started") Emit("已建立后台会话");
                    if (type=="turn.started") Emit("正在处理请求");
                    if (type=="turn.failed") Problem=UserError(TextField(ObjectField(record,"error"),"message"));
                    if (type=="item.started" || type=="item.completed") {
                        if (eventType=="reasoning") {
                            Emit("正在思考");
                            PublicSummary(TextField(item,"summary"));
                            foreach (var summary in RowsOf(item,"summary"))
                                if (TextField(summary,"type")=="summary_text") PublicSummary(TextField(summary,"text"));
                        }
                        if (eventType=="reasoning_summary") PublicSummary(TextField(item,"text"));
                        if (eventType=="command_execution") Emit(type=="item.started"?"正在运行命令":"命令已结束");
                        if (eventType=="file_change") Emit("客户端报告了文件改动");
                        if (eventType=="mcp_tool_call") Emit("正在调用客户端工具");
                        if (eventType=="agent_message") Emit("正在返回回复");
                    }
                    if (type=="turn.completed") answer="ok";
                    return;
                }
                if (type=="system" && TextField(record,"subtype")=="init") {
                    string model=TextField(record,"model");
                    Emit(ValidModel(model)?"已确认模型 "+model:"已建立后台会话");
                }
                if (type=="assistant") {
                    foreach (var part in RowsOf(ObjectField(record,"message"),"content")) {
                        string kind=TextField(part,"type");
                        if (kind=="thinking" || kind=="redacted_thinking") Emit("正在思考");
                        if (kind=="thinking_summary" || kind=="reasoning_summary") PublicSummary(TextField(part,"text"));
                        if (kind=="tool_use") {
                            if (launch.Guard!=null)
                                launch.Guard.ObserveTool(TextField(part,"name"),DesktopFolder.Target(ObjectField(part,"input")));
                            Emit("正在调用工具");
                        }
                        if (kind=="text") Emit("正在生成回复");
                    }
                }
                if (type=="result") {
                    string value=TextField(record,"result").Trim();
                    object errors;
                    bool hasErrors=record.TryGetValue("errors",out errors) && errors is object[] && ((object[])errors).Length!=0;
                    if (IsTrue(record,"is_error") || hasErrors || TextField(record,"subtype").StartsWith("error",StringComparison.OrdinalIgnoreCase) ||
                        Regex.IsMatch(value,@"(?i)^(not logged in|authentication required|api error:|gateway returned an error)")) {
                        Problem=UserError(value+"\n"+reader.Serialize(record));
                    } else answer=value;
                }
            }
            public string Read(StreamReader input)
            {
                if (!Structured) return ReadStream(input,false);
                string line;
                while ((line=input.ReadLine())!=null) {
                    if (line.Length>8388608 || !line.StartsWith("{",StringComparison.Ordinal)) continue;
                    try {
                        var record=reader.DeserializeObject(line) as Map;
                        if (record!=null) Observe(record);
                    } catch (ArgumentException) { }
                      catch (InvalidOperationException) { }
                }
                return answer;
            }
        }
    }
}
