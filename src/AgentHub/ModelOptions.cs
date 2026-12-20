using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using IOPath=System.IO.Path;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace AgentHub
{
    internal partial class Desk
    {
        sealed class ModelChoice
        {
            public string Id="",Provider="",Name="",DefaultLevel="";
            public string[] Levels=new string[0];
            public bool Current;
        }
        sealed class CheckedOption
        {
            public string Note,Checked;
            public int Usable;
            public long Elapsed;
        }
        static string OptionKey(Client client)
        {
            return (client.Provider??"")+"|"+(client.Selection??"")+"|"+(client.Effort??"");
        }
        static void TrackModel(Client profile,Client selected,RunResult result,string success)
        {
            if (result.Cancelled) return;
            var health=profile.Health;
            var item=new CheckedOption {
                Usable=result.Ok?1:-1,Note=result.Ok?success:result.Fault,
                Checked=DateTime.Now.ToString("MM-dd HH:mm:ss"),Elapsed=result.Elapsed
            };
            if (health.Tests.Count>=120) health.Tests.Clear();
            health.Tests[OptionKey(selected)]=item;
            if (result.Ok && health.Link!=2) {
                health.Link=1;
                health.LinkNote="后台已响应。";
            }
            if (OptionKey(profile)==OptionKey(selected)) RestoreModelStatus(profile);
        }
        static void RestoreModelStatus(Client client)
        {
            var health=client.Health;
            CheckedOption match;
            if (!health.Tests.TryGetValue(OptionKey(client),out match)) match=new CheckedOption();
            health.Usable=match.Usable;health.AnswerNote=match.Note??"";
            health.Checked=match.Checked??"";health.Elapsed=match.Elapsed;
        }
        sealed class ModelList
        {
            public List<ModelChoice> Choices=new List<ModelChoice>();
            public string Note="",ModelFlag="",EffortFlag="";
            public string[] Levels=new string[0];
            public void Add(string id,string name,string provider,string[] levels,bool current=false,string defaultLevel="")
            {
                if (!ValidModel(id) || (provider!="" && !ValidModel(provider)) ||
                    Choices.Any(item=>item.Id==id && item.Provider==provider)) return;
                var choice=new ModelChoice { Id=id,Name=String.IsNullOrWhiteSpace(name)?id:LimitText(name,72),
                    Provider=provider,Current=current,DefaultLevel=defaultLevel,
                    Levels=levels.Where(ValidLevel).Distinct().ToArray() };
                if (current) Choices.Insert(0,choice);else Choices.Add(choice);
            }
        }

        static bool ValidModel(string id)
        {
            return !String.IsNullOrEmpty(id) && id.Length<=150 && Regex.IsMatch(id,@"\A[a-zA-Z0-9][a-zA-Z0-9_./:+@-]*\z");
        }
        static bool ValidLevel(string value)
        {
            return !String.IsNullOrEmpty(value) && Regex.IsMatch(value,@"\A[a-zA-Z0-9][a-zA-Z0-9_-]{0,26}\z");
        }
        static string LevelName(string level)
        {
            switch(level??"") {
                case "":return "默认";
                case "none":case "off":case "disabled":return "关闭";
                case "enabled":case "on":return "开启";
                case "minimal":return "极低";
                case "low":return "低";
                case "medium":case "normal":return "中";
                case "high":return "高";
                case "xhigh":return "特高";
                case "max":return "最高";
                case "ultra":return "超高";
                case "persistent":return "持续";
                case "adaptive":return "自适应";
                case "auto":return "自动";
                default:return level;
            }
        }
        static string EffortTitle(string level)
        {
            string name=LevelName(level);
            return name=="关闭"?Translate("已关闭"):Translate(name);
        }
        static string OptionsLabel(Client client)
        {
            return (String.IsNullOrEmpty(client.Selection)?Translate(client.Model):client.Model)+
                (String.IsNullOrEmpty(client.Effort)?"":" · "+EffortTitle(client.Effort));
        }
        static IEnumerable<Map> RowsOf(Map item,string field)
        {
            object value;
            if (item==null || !item.TryGetValue(field,out value) || !(value is object[])) return Enumerable.Empty<Map>();
            return ((object[])value).OfType<Map>();
        }
        static bool IsTrue(Map item,string key)
        {
            object value;
            return item!=null && item.TryGetValue(key,out value) && value is bool && (bool)value;
        }
        static string[] KnownLevels(string kind,string help)
        {
            var row=Regex.Match(help??"",@"(?im)^\s*(?:-\w,\s*)?--(?:effort|reasoning-effort|thinking|reasoning|thinking-level|reasoning-level)\b[^\r\n]*(?:\r?\n {8,}[^-\r\n][^\r\n]*)?");
            var reported=Regex.Matches(row.Value,@"\b(?:off|none|disabled|enabled|minimal|low|medium|high|xhigh|max|adaptive|auto|ultra)\b",RegexOptions.IgnoreCase)
                .Cast<Match>().Select(match=>match.Value.ToLowerInvariant()).Distinct().ToArray();
            if (reported.Length>1) return reported;
            switch(kind) {
                case "codex":return new[]{"low","medium","high","xhigh"};
                case "claude":case "claude-desktop":return new[]{"low","medium","high","xhigh","max"};
                case "dsh":return new[]{"off","low","high","max"};
                case "codebuddy":case "workbuddy":return new[]{"minimal","low","medium","high","xhigh","max"};
            }
            return new string[0];
        }
        static ModelList DescribeOptions(Client client,string help)
        {
            var data=new ModelList();
            string kind=client.Kind;
            if (kind=="dsh" || kind=="zcode" || kind=="codex") {
                data.ModelFlag=kind;
                data.EffortFlag=kind;
            } else {
                data.ModelFlag=HelpContains(help,"--model")?"--model":"";
                string[] available={"--effort","--reasoning-effort","--thinking-level","--reasoning-level","--thinking","--reasoning"};
                data.EffortFlag=available.FirstOrDefault(option=>HelpContains(help,option))??"";
            }
            data.Levels=data.EffortFlag==""?new string[0]:KnownLevels(kind,help);
            if (kind=="dsh") {
                data.Add("deepseek-flash","DeepSeek V4.1 Flash","deepseek-official",data.Levels);
                data.Add("deepseek-v4-pro","DeepSeek V4 Pro","deepseek-official",data.Levels);
                data.Note="使用 DSH 官方线路，可填写自定义模型标识。";
            }
            if (data.ModelFlag!="" && (kind=="workbuddy" || kind=="codebuddy")) {
                if (kind=="workbuddy") data.Add("hy4-flash","Hy4 flash","",data.Levels);
                if (kind=="workbuddy") data.Note="Hy4 flash 为桌面候选，其余来自后台。请测试模型权限与档位。";
                var supported=Regex.Match(help,@"(?im)--model[^\r\n]*?supported:\s*\(([^)]+)\)");
                foreach (string model in supported.Groups[1].Value.Split(',')) {
                    string id=model.Trim();
                    if (!String.Equals(id,"auto",StringComparison.OrdinalIgnoreCase)) data.Add(id,id,"",data.Levels);
                }
            }
            if (data.ModelFlag!="" && (kind=="claude" || kind=="claude-desktop")) {
                ReadClaudeModels(data);
                if (data.Choices.Count==0) {
                    foreach (string alias in new[]{"opus","sonnet","haiku"}) data.Add(alias,alias,"",data.Levels);
                }
            }
            if (data.Note=="") data.Note=data.ModelFlag==""?"当前接口未提供模型参数，将沿用客户端设置。":
                data.Choices.Count>0?"候选来自客户端。是否有权使用，请以实际测试为准。":"输入客户端使用的模型标识，留空沿用客户端设置。";
            return data;
        }
        static void ReadClaudeModels(ModelList data)
        {
            foreach (var folder in new [] {LocalPath("Claude-3p"),LocalPath("Claude"),AppDataPath("Claude"),AppDataPath("Claude-3p")}) {
                try {
                    string file=IOPath.Combine(folder,@"model-catalog\catalog.json");
                    if (!File.Exists(file) || new FileInfo(file).Length>4194304) continue;
                    var root=Serializer().DeserializeObject(File.ReadAllText(file)) as Map;
                    var surface=ObjectField(ObjectField(root,"surfaces"),"cc");
                    foreach (var group in RowsOf(surface,"model_selector_config")) {
                        foreach (var model in RowsOf(group,"models")) {
                            var levels=RowsOf(ObjectField(model,"thinking"),"effort_options")
                                .Select(option=>TextField(option,"id")).Where(value=>data.Levels.Contains(value)).ToArray();
                            string id=TextField(model,"id");
                            if (id.StartsWith("claude-",StringComparison.Ordinal)) data.Add(id,TextField(model,"name"),"",levels);
                        }
                    }
                    if (data.Choices.Count!=0) break;
                } catch (Exception) { }
            }
        }
        static bool ApplyOptions(Client client,Installation install,Launch launch,out string issue)
        {
            issue="";
            string kind=client.Kind;
            string model=client.Selection??"",level=client.Effort??"",provider=client.Provider??"";
            if ((model!="" && !ValidModel(model)) || (level!="" && !ValidLevel(level)) || (provider!="" && !ValidModel(provider))) {
                issue="模型标识或思考强度无效，请重新选择。";return false;
            }
            if (kind=="zcode") return true;
            if (kind=="dsh") {
                var patch=new StringBuilder();
                if (install.DesktopDsh && client.UseDshLogin)
                    patch.Append("- id: authorization\n  disabled: false\n- id: deepseek-account\n  disabled: false\n- id: credentials\n  disabled: false\n");
                if (model!="" || level!="") {
                    if (model=="") { issue="请先为 DSH 选择模型，再调整思考强度。";return false; }
                    if (level!="" && !KnownLevels(kind,"").Contains(level)) { issue="DSH 不支持此思考强度。";return false; }
                    patch.Append("- id: agent-default-model\n  config:\n    provider: \""+(provider==""?"deepseek-official":provider)+"\"\n    model: \""+model+"\"\n");
                    if (level!="") patch.Append("    reasoningEffort: \""+level+"\"\n");
                }
                launch.OverlayContent=patch.ToString();
                return true;
            }
            if (kind=="codex") {
                if (model!="" && !HelpContains(install.InterfaceHelp,"--model")) {
                    issue="Codex 版本不支持指定模型。";return false;
                }
                if (level!="") {
                    if (!HelpContains(install.InterfaceHelp,"--config")) {issue="Codex 版本不支持独立设置思考强度。";return false;}
                    launch.Arguments.InsertRange(launch.Arguments.Count-1,new[]{"--config","model_reasoning_effort=\""+level+"\""});
                }
                return true;
            }
            if (model=="" && level=="") return true;
            var options=DescribeOptions(client,install.InterfaceHelp);
            int start=(install.Entry!=""?1:0)+FindType(kind).HelpPath.Length;
            var selected=new List<string>();
            if (model!="") {
                if (options.ModelFlag=="") { issue="当前客户端没有提供选择模型的参数。";return false; }
                selected.Add(options.ModelFlag);selected.Add(model);
            }
            if (level!="") {
                if (options.EffortFlag=="" || !options.Levels.Contains(level)) {
                    issue="当前客户端不支持这个思考强度，请重新选择。";return false;
                }
                selected.Add(options.EffortFlag);selected.Add(level);
            }
            launch.Arguments.InsertRange(start,selected);
            return true;
        }
    }
}
