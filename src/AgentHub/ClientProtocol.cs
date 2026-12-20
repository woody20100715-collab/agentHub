using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using IOPath=System.IO.Path;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace AgentHub
{
    internal partial class Desk
    {
        sealed class ClientProtocol:IDisposable
        {
            readonly Process process;
            readonly TaskJob job=new TaskJob();
            readonly JavaScriptSerializer json=new JavaScriptSerializer {MaxJsonLength=16777216,RecursionLimit=100};
            readonly CancellationToken token;
            readonly Task<string> error;
            readonly Action<string> status;
            readonly StreamWriter input;
            int sequence;
            public string Answer="",Fault="",Session="";
            public bool Finished,Thinking;
            public ClientProtocol(Installation installation,string directory,bool zcode,CancellationToken cancel,Action<string> report)
            {
                token=cancel;status=report;
                var args=new List<string>();
                if (installation.Entry!="") args.Add(installation.Entry);
                args.Add("app-server");
                if (zcode) args.AddRange(new[]{"--cwd",directory,"--no-color"});
                else args.AddRange(new[]{"--listen","stdio://"});
                var setup=new ProcessStartInfo {
                    FileName=installation.Program,WorkingDirectory=directory,
                    Arguments=String.Join(" ",args.Select(QuoteArg)),
                    CreateNoWindow=true,UseShellExecute=false,WindowStyle=ProcessWindowStyle.Hidden,
                    RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
                    StandardOutputEncoding=new UTF8Encoding(false),StandardErrorEncoding=new UTF8Encoding(false)
                };
                CleanEnvironment(setup);
                BindEnvironment(setup);
                if (installation.ProviderFile!="") setup.EnvironmentVariables["ZCODE_BUILTIN_PROVIDER_CONFIG_FILE"]=installation.ProviderFile;
                process=new Process {StartInfo=setup};
                try {
                    token.ThrowIfCancellationRequested();
                    if (!process.Start()) throw new IOException("后台会话未启动。");
                    if (!job.Attach(process)) {
                        try { if (!process.HasExited) process.Kill(); } catch (Exception) { }
                        throw new IOException("无法跟踪客户端后台会话。");
                    }
                    error=Task.Factory.StartNew(()=>ReadStream(process.StandardError,true),CancellationToken.None,
                        TaskCreationOptions.LongRunning,TaskScheduler.Default);
                    input=new StreamWriter(process.StandardInput.BaseStream,new UTF8Encoding(false)) { AutoFlush=true,NewLine="\n" };
                } catch { job.Dispose();process.Dispose();throw; }
            }
            public void Dispose()
            {
                try { input.Dispose(); } catch (Exception) { }
                try { if (!process.HasExited && !token.IsCancellationRequested) process.WaitForExit(240); } catch (Exception) { }
                job.Dispose();process.Dispose();
            }
            void Send(object value)
            {
                token.ThrowIfCancellationRequested();
                input.WriteLine(json.Serialize(value));
            }
            void Reply(Map message)
            {
                string method=TextField(message,"method");
                object id;
                if (message.TryGetValue("id",out id) && id!=null) {
                    if (method=="session/requestRuntimePreferences") {
                        Send(new { id=id,result=new { nativeSearchEnhancementsEnabled=false, appControlEnabled=false, memoryEnabled=false } });
                    } else if (method=="session/readReplyLanguage") Send(new { id=id,result=new {} });
                    else {
                        Send(new {id=id,error=new {code=-32601,message="Unsupported client request"}});
                        if (method.IndexOf("permission",StringComparison.OrdinalIgnoreCase)>=0 ||
                            method.IndexOf("approval",StringComparison.OrdinalIgnoreCase)>=0) {
                            Fault="客户端需要批准，请核对工作目录与权限。";Finished=true;
                        }
                    }
                    return;
                }
                if (method!="session/event") return;
                var notification=ObjectField(message,"params");
                if (notification==null || (TextField(notification,"sessionId")!="" && TextField(notification,"sessionId")!=Session)) return;
                string kind=TextField(notification,"type");
                var payload=ObjectField(notification,"payload");
                if (kind=="turn.started") Emit("已开始处理任务");
                if (kind=="reasoning.summary" || kind=="thinking.summary") {
                    var summary=TextField(payload,"text");
                    if (!String.IsNullOrWhiteSpace(summary)) Emit("思考摘要 · "+SafeNote(summary));
                }
                if (kind=="model.streaming" && TextField(payload,"kind").StartsWith("text",StringComparison.OrdinalIgnoreCase) && Thinking) {
                    Thinking=false;Emit("正在生成回复");
                }
                if (kind=="model.streaming" && TextField(payload,"kind").StartsWith("reasoning",StringComparison.OrdinalIgnoreCase) && !Thinking) {
                    Thinking=true;Emit("正在思考");
                }
                if (kind=="tool.started" || kind=="tool_call.started") Emit("正在使用客户端工具");
                if (kind=="turn.completed") {
                    Answer=TextField(payload,"response").Trim();
                    if (TextField(payload,"resultType")=="error") Fault=UserError(Answer);
                    Finished=true;
                }
                if (kind=="turn.failed") { Fault=UserError(json.Serialize(payload));Finished=true; }
            }
            public void Emit(string message) { if (status!=null) status(message); }
            Map Receive()
            {
                while(true) {
                    token.ThrowIfCancellationRequested();
                    string line=process.StandardOutput.ReadLine();
                    if (line==null) {
                        token.ThrowIfCancellationRequested();
                        throw new IOException(error.Status==TaskStatus.RanToCompletion?UserError(error.Result):"客户端提前关闭了会话。");
                    }
                    if (line.Length>16777216) throw new IOException("客户端事件过长。");
                    if (!line.StartsWith("{",StringComparison.Ordinal)) continue;
                    var message=json.DeserializeObject(line) as Map;
                    if (message!=null) return message;
                }
            }
            public Map Request(string method,object parameters)
            {
                string requestId="hub-"+(++sequence).ToString(CultureInfo.InvariantCulture);
                Send(new { id=requestId,method=method,@params=parameters });
                while (true) {
                    var message=Receive();
                    if (TextField(message,"id")!=requestId || TextField(message,"method")!="") { Reply(message);continue; }
                    var issue=ObjectField(message,"error");
                    if (issue!=null) {
                        var description=TextField(issue,"message");
                        if (description.IndexOf("reasoning",StringComparison.OrdinalIgnoreCase)>=0)
                            throw new IOException("所选模型不接受此思考强度，请刷新模型列表。");
                        throw new IOException("客户端拒绝了 "+method+"。"+UserError(description));
                    }
                    return ObjectField(message,"result")??new Map();
                }
            }
            public void InitializeCodex()
            {
                Request("initialize",new {clientInfo=new { name="agent_hub",title="agentHub",version="1.6.28"}});
                Send(new {method="initialized"});
            }
            public void WaitForReply()
            {
                while(!Finished) Reply(Receive());
            }
            public void Stop() { try { job.Dispose(); } catch (Exception) { } }
        }

        static T WithProtocol<T>(Installation install,string directory,bool zcode,CancellationToken token,int seconds,
            Action<string> report,Func<ClientProtocol,T> operation)
        {
            using (var source=CancellationTokenSource.CreateLinkedTokenSource(token)) {
                source.CancelAfter(TimeSpan.FromSeconds(seconds));
                try {
                    using (var connection=new ClientProtocol(install,directory,zcode,source.Token,report))
                    using (source.Token.Register(connection.Stop)) {
                        var output=operation(connection);
                        source.Token.ThrowIfCancellationRequested();
                        return output;
                    }
                } catch (Exception) {
                    token.ThrowIfCancellationRequested();
                    if (source.IsCancellationRequested) throw new TimeoutException("后台会话超时，请稍后重试。");
                    throw;
                }
            }
        }
        static Map StartZSession(ClientProtocol connection,string directory,bool writable,ModelChoice choice,string effort)
        {
            var config=new Map {
                {"workspace",new { workspacePath=directory,workspaceKey=directory }},
                {"mode","guarded"},{"persistence","deferred"},{"titleGenerationEnabled",false},
                {"mcpServers",new string[0]},
                {"toolAllowlist",writable?new[]{"Read","Glob","Grep","Edit","Write"}:new[]{"Read","Glob","Grep"}},
                {"toolDenylist",writable?new[]{"Bash","BrowserUse","Agent","Task"}:new[]{"Bash","BrowserUse","Agent","Task","Write","Edit","NotebookEdit"}}
            };
            if (choice!=null) {
                var model=new Map {{"providerId",choice.Provider},{"modelId",choice.Id}};
                if (effort!="") {
                    model["options"]=new {reasoningLevel=effort};
                    config["thoughtLevel"]=effort;
                }
                config["model"]=model;
            }
            var snapshot=connection.Request("session/create",config);
            connection.Session=TextField(ObjectField(snapshot,"session"),"sessionId");
            if (connection.Session=="") throw new IOException("ZCode 未创建有效会话。");
            var workspace=ObjectField(ObjectField(snapshot,"session"),"workspace");
            if (!BoundFolder.SameLocation(TextField(workspace,"workspacePath"),directory))
                throw new IOException(WrongWorkspace);
            var permission=ObjectField(ObjectField(snapshot,"settings"),"permission");
            if (TextField(permission,"mode")!="guarded")
                throw new IOException("ZCode 未确认受控权限，已停止调用。请检查客户端版本。");
            return snapshot;
        }
        static ModelList ZModels(Map snapshot)
        {
            var settings=ObjectField(snapshot,"settings");
            var available=ObjectField(settings,"model");
            var current=ObjectField(available,"current");
            var catalog=new ModelList { ModelFlag="zcode",EffortFlag="zcode",Note="来自 ZCode 当前服务的模型和思考档位。" };
            foreach (var model in RowsOf(available,"available")) {
                var reference=ObjectField(model,"ref");
                var reasoning=ObjectField(model,"reasoning");
                string id=TextField(reference,"modelId"),provider=TextField(reference,"providerId");
                if (TextField(model,"disabledReason")!="" || !ValidModel(provider)) continue;
                bool selected=TextField(current,"providerId")==provider && TextField(current,"modelId")==id;
                var levels=RowsOf(reasoning,"levels").Select(level=>TextField(level,"value")).ToArray();
                string defaultLevel=selected?TextField(ObjectField(settings,"thoughtLevel"),"current"):"";
                if (!levels.Contains(defaultLevel)) defaultLevel=TextField(reasoning,"defaultLevel");
                catalog.Add(id,TextField(model,"label"),provider,levels,selected,defaultLevel);
            }
            if (catalog.Choices.Count==0) catalog.Note="ZCode 没有返回可选模型，请先在客户端配置服务。";
            return catalog;
        }
        static ModelList ReadProtocolModels(Client client,Installation install,string directory,CancellationToken token)
        {
            bool zcode=client.Kind=="zcode";
            return WithProtocol(install,directory,zcode,token,24,null,delegate(ClientProtocol connection) {
                if (zcode) {
                    connection.Request("runtime/capabilities",new {});
                    var data=ZModels(StartZSession(connection,directory,false,null,""));
                    connection.Request("session/close",new {sessionId=connection.Session});
                    return data;
                }
                connection.InitializeCodex();
                var list=DescribeOptions(client,install.InterfaceHelp);
                string cursor=null;
                for (int page=0;page<5;page++) {
                    var response=connection.Request("model/list",new {limit=100,cursor=cursor});
                    foreach (var item in RowsOf(response,"data")) {
                        var levels=RowsOf(item,"supportedReasoningEfforts").Select(option=>TextField(option,"reasoningEffort")).ToArray();
                        list.Add(TextField(item,"id"),TextField(item,"displayName"),"",levels,IsTrue(item,"isDefault"),TextField(item,"defaultReasoningEffort"));
                    }
                    cursor=TextField(response,"nextCursor");
                    if (cursor=="") break;
                }
                list.Note="来自 Codex，仅显示该模型支持的强度。";return list;
            });
        }
        static RunResult ExecuteZSession(Client client,Installation install,string folder,string prompt,bool writable,
            CancellationToken token,int seconds,Action<string> report)
        {
            var watch=Stopwatch.StartNew();
            RunResult result;
            try {
                result=WithProtocol(install,folder,true,token,seconds,report,delegate(ClientProtocol connection) {
                    connection.Request("runtime/capabilities",new {});
                    var snapshot=StartZSession(connection,folder,writable,null,"");
                    var catalog=ZModels(snapshot);
                    string effort=client.Effort??"";
                    if (!String.IsNullOrWhiteSpace(client.Selection) || effort!="") {
                        var target=catalog.Choices.FirstOrDefault(item=>client.Selection==""?item.Current:
                            item.Id==client.Selection && (String.IsNullOrEmpty(client.Provider) || item.Provider==client.Provider));
                        if (target==null) throw new IOException("ZCode 当前服务没有这个模型，请重新选择。");
                        if (effort=="") effort=target.DefaultLevel;
                        if (effort!="" && !target.Levels.Contains(effort)) throw new IOException("ZCode 当前模型不支持所选思考强度。");
                        connection.Request("session/close",new {sessionId=connection.Session});
                        snapshot=StartZSession(connection,folder,writable,target,effort);
                        var settings=ObjectField(snapshot,"settings");
                        var actual=ObjectField(ObjectField(settings,"model"),"current");
                        if (TextField(actual,"providerId")!=target.Provider || TextField(actual,"modelId")!=target.Id ||
                            (effort!="" && TextField(ObjectField(settings,"thoughtLevel"),"current")!=effort))
                            throw new IOException("ZCode 未应用指定的模型或思考强度，已停止派单。");
                    }
                    var chosen=ObjectField(ObjectField(ObjectField(snapshot,"settings"),"model"),"current");
                    if (chosen==null) throw new IOException("未选择模型。请先在 ZCode 中配置服务。");
                    var modelName=TextField(chosen,"modelId");
                    var activeEffort=TextField(ObjectField(chosen,"options"),"reasoningLevel");
                    connection.Emit("已确认模型 "+modelName+(activeEffort==""?"":" · "+LevelName(activeEffort)));
                    string id=connection.Session;
                    connection.Request("session/subscribe",new {sessionId=id,deliveryKind="desktop-continuous"});
                    var ack=connection.Request("session/send",new {sessionId=id,content=prompt});
                    if (!IsTrue(ack,"accepted")) throw new IOException("ZCode 未接受任务。");
                    connection.WaitForReply();
                    if (connection.Fault=="" && connection.Answer=="") {
                        var view=connection.Request("session/read",new {sessionId=id});
                        var final=RowsOf(view,"messages").LastOrDefault(item=>TextField(ObjectField(item,"info"),"role")=="assistant");
                        connection.Answer=String.Join("",RowsOf(final,"parts").Where(part=>TextField(part,"type")=="text").Select(part=>TextField(part,"text"))).Trim();
                    }
                    if (connection.Fault=="" && connection.Answer=="") connection.Fault="ZCode 没有返回最终回复。";
                    if (connection.Answer.Length>262144) connection.Fault="ZCode 回复过长，请分批处理。";
                    var response=new RunResult { Ok=connection.Fault=="", Fault=connection.Fault, Text=connection.Fault==""?connection.Answer:"" };
                    if (response.Ok) connection.Request("session/close",new {sessionId=id});
                    return response;
                });
            } catch (OperationCanceledException) { result=new RunResult{Cancelled=true,Fault="已取消"}; }
            catch (Exception error) { result=new RunResult { Fault=SafeNote(error.GetBaseException().Message) }; }
            result.Elapsed=watch.ElapsedMilliseconds;
            return result;
        }
    }
}
