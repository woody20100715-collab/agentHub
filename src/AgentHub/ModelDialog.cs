using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using IOPath=System.IO.Path;

namespace AgentHub
{
    internal partial class Desk
    {
        readonly Dictionary<string,ModelList> modelCache=new Dictionary<string,ModelList>();
        CancellationTokenSource modelLookup;
        Action modelBack;
        sealed class ModelEditor
        {
            public Member Person;
            public bool Profile, Inherit, Loading, Custom;
            public string Model="",Provider="",Effort="";
            public ModelList Options;
            public StackPanel Body;
            public Button Apply, Test, Refresh, SignIn;
            public TextBlock State;
            public Client Result()
            {
                var settings=Person.App.Copy();
                settings.Selection=Inherit?Person.App.Selection:Model;
                settings.Provider=Inherit?Person.App.Provider:Provider;
                settings.Effort=Inherit?Person.App.Effort:Effort;
                return settings;
            }
        }
        void LeaveModels()
        {
            var back=modelBack;
            if (back==null) CloseOverlay();else back();
        }
        void CancelModels()
        {
            modelBack=null;
            if (modelLookup!=null) {
                var pending=modelLookup;
                modelLookup=null;pending.Cancel();
            }
        }
        static string CurrentModelKey(Client client)
        {
            return client.Id+"|"+client.Kind+"|"+client.Override+"|"+client.DesktopPath+"|"+client.Health.Install.Identity;
        }
        static async Task<ModelList> LoadModels(Client client,CancellationToken token)
        {
            string temp=IOPath.Combine(IOPath.GetTempPath(),"AgentHub-models",Guid.NewGuid().ToString("N"));
            try {
                Directory.CreateDirectory(temp);
                var install=await Task.Run(()=>Detect(client));
                token.ThrowIfCancellationRequested();
                if (!install.Ready) throw new IOException(install.Problem);
                var link=await ProbeEntry(client,install,temp,token);
                token.ThrowIfCancellationRequested();
                if (!link.Ok) throw new IOException(link.Fault);
                if (client.Kind=="codex" || client.Kind=="zcode") {
                    if (client.Kind=="zcode" && !HelpContains(install.InterfaceHelp,"app-server"))
                        throw new IOException("此版本的 ZCode 不提供模型选择接口。");
                    return await Task.Run(()=>ReadProtocolModels(client,install,temp,token));
                }
                return await Task.Run(()=>DescribeOptions(client,install.InterfaceHelp));
            } finally {
                try { if (Directory.Exists(temp)) Directory.Delete(temp,false); }
                catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        void EditRole(Member person,Action<Member> apply,Action back,bool profile=false)
        {
            if (!profile && TeamLocked()) return;
            var resolved=person.Resolve();
            var editor=new ModelEditor {Person=person,Profile=profile,Inherit=!profile && person.ModelId==null,
                Model=resolved.Selection??"",Provider=resolved.Provider??"",Effort=resolved.Effort??"",Body=Stack()};
            var head=Pair(Prefix(Space(Logo(person.App.Kind,26),0,0,10),RawLabel(person.App.Name,15,TextInk,true)),
                editor.Refresh=Press("刷新模型",delegate { RefreshModels(editor,true); },false,"reload",29));
            editor.State=Body("",12.5,Muted,19);
            editor.SignIn=Press("打开后台登录",delegate { OpenSignIn(person.App); },false,null,31);
            editor.SignIn.Visibility=Visibility.Collapsed;
            var content=Stack(head,Space(editor.Body,0,13),Space(Pair(editor.State,editor.SignIn),0,9));
            editor.Apply=Press(profile?"保存默认值":"确认",delegate {
                if (editor.Loading) return;
                if (!ValidateEditor(editor)) return;
                var next=person.CopyTo(person.Role);
                next.ModelId=editor.Inherit?null:editor.Model;
                next.Strength=editor.Inherit?null:editor.Effort;
                next.Provider=editor.Inherit?null:editor.Provider;
                apply(next);
            },true);
            editor.Test=Press("测试当前选择",delegate { TestEditor(editor); },false,"bolt",33);
            var footer=Pair(LeftOf(editor.Test),Row(Press("取消",back),Space(editor.Apply,8)));
            Dialog(profile?"客户端默认模型":RoleTitle(person.Role)+" · "+Translate("模型与思考强度"),content,footer,554);
            modelBack=back;
            RefreshModels(editor,false);
        }
        void EditAssigned(Member person,Action back)
        {
            EditRole(person,delegate(Member next) {
                UpdateTeam(active.Team.Select(item=>item==person?next:item));
                Redraw();
                if (back!=null) back();
            },back??CloseOverlay);
        }
        void EditDefaultModel(Client client)
        {
            EditRole(new Member(0,client),delegate(Member chosen) {
                client.Selection=chosen.ModelId??"";
                client.Provider=chosen.Provider??"";
                client.Effort=chosen.Strength??"";
                RestoreModelStatus(client);
                checkingSummary=Message("已更新 {0} 的默认模型。使用独立设置的角色保持不变。",client.Name);
                SaveSoon();ClientDetails(client);
            },delegate { ClientDetails(client); },true);
        }

        async void RefreshModels(ModelEditor editor,bool force)
        {
            if (editor.Loading) return;
            string key=CurrentModelKey(editor.Person.App);
            ModelList data;
            if (!force && modelCache.TryGetValue(key,out data)) {
                editor.Options=data;PaintModelEditor(editor);return;
            }
            var source=modelLookup=new CancellationTokenSource();
            editor.Loading=true;
            editor.SignIn.Visibility=Visibility.Collapsed;
            editor.Body.IsEnabled=false;
            editor.Apply.IsEnabled=editor.Refresh.IsEnabled=editor.Test.IsEnabled=false;
            editor.State.Text=Translate("正在读取客户端提供的模型与档位…");
            editor.State.Foreground=Paint(Muted);
            try {
                data=await LoadModels(editor.Person.App.Copy(),source.Token);
                if (source.IsCancellationRequested || modelLookup!=source) return;
                modelCache[key]=data;
                editor.Options=data;
            } catch (OperationCanceledException) { return; }
              catch (Exception error) {
                if (source.IsCancellationRequested || modelLookup!=source) return;
                if (editor.Options==null)
                    editor.Options=DescribeOptions(editor.Person.App,editor.Person.App.Health.Install.InterfaceHelp);
                editor.Options.Note=Translate("未能刷新。")+SentenceGap+Translate(SafeNote(error.GetBaseException().Message));
            } finally {
                if (modelLookup==source) {
                    modelLookup=null;editor.Loading=false;
                    editor.Body.IsEnabled=true;
                    editor.Apply.IsEnabled=editor.Refresh.IsEnabled=editor.Test.IsEnabled=true;
                    PaintModelEditor(editor);
                }
                source.Dispose();
            }
        }
        static ModelChoice ChosenModel(ModelEditor editor)
        {
            if (editor.Model=="") return editor.Options.Choices.FirstOrDefault(item=>item.Current);
            return editor.Options.Choices.FirstOrDefault(item=>item.Id==editor.Model &&
                (editor.Provider=="" || item.Provider==editor.Provider));
        }
        static string[] AllowedLevels(ModelEditor editor)
        {
            if (editor.Options.EffortFlag=="") return new string[0];
            if (editor.Person.App.Kind=="dsh" && editor.Model=="") return new string[0];
            if (editor.Custom && editor.Model=="") return new string[0];
            var choice=ChosenModel(editor);
            return choice==null?editor.Options.Levels:choice.Levels;
        }
        bool ValidateEditor(ModelEditor editor)
        {
            if (editor.Inherit) return true;
            if (editor.Custom && editor.Model=="") { Notice("请输入模型标识，或选择列表中的模型");return false; }
            if (editor.Model!="" && !ValidModel(editor.Model)) { Notice("请输入有效的模型标识");return false; }
            if (editor.Model!="" && editor.Options.ModelFlag=="") { Notice("当前入口不支持指定模型，请重选");return false; }
            if (editor.Person.App.Kind=="zcode" && editor.Model!="" && ChosenModel(editor)==null) {
                Notice("当前服务中找不到所选模型，请刷新模型清单");return false;
            }
            if (editor.Effort!="" && !AllowedLevels(editor).Contains(editor.Effort)) {
                Notice("该模型不支持所选强度，请重新选择");return false;
            }
            return true;
        }
        async void TestEditor(ModelEditor editor)
        {
            if (editor.Loading || !ValidateEditor(editor)) return;
            var source=modelLookup=new CancellationTokenSource();
            editor.Loading=true;editor.Apply.IsEnabled=editor.Refresh.IsEnabled=editor.Test.IsEnabled=editor.Body.IsEnabled=false;
            editor.SignIn.Visibility=Visibility.Collapsed;
            editor.State.Foreground=Paint(Muted);
            editor.State.Text=Translate("正在通过所选模型验证随机短码…");
            string temp=IOPath.Combine(IOPath.GetTempPath(),"AgentHub-probe",Guid.NewGuid().ToString("N"));
            try {
                Directory.CreateDirectory(temp);
                var candidate=editor.Result();
                var result=await ProbeAnswer(candidate,temp,source.Token);
                if (source.IsCancellationRequested || modelLookup!=source) return;
                TrackModel(editor.Person.App,candidate,result,"所选模型已正确返回本次随机校验短码。");
                needsRefresh=true;
                if (!result.Ok && CanSignIn(candidate) && (result.Fault.Contains("登录") || result.Fault.Contains("授权")))
                    editor.SignIn.Visibility=Visibility.Visible;
                editor.State.Text=result.Ok?Translate("校验通过")+" · "+OptionsLabel(editor.Result())+" · "+result.Elapsed+" ms":Translate(result.Fault);
                editor.State.Foreground=Paint(result.Ok?Passed:ProblemInk);
            } catch (Exception error) {
                if (!source.IsCancellationRequested) editor.State.Text=Translate("测试未完成。")+SentenceGap+Translate(SafeNote(error.GetBaseException().Message));
            } finally {
                if (modelLookup==source) {
                    modelLookup=null;editor.Loading=false;
                    editor.Apply.IsEnabled=editor.Refresh.IsEnabled=editor.Test.IsEnabled=editor.Body.IsEnabled=true;
                }
                source.Dispose();
                try { if (Directory.Exists(temp)) Directory.Delete(temp,false); }
                catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
        void PaintModelEditor(ModelEditor editor)
        {
            editor.Body.Children.Clear();
            editor.SignIn.Visibility=Visibility.Collapsed;
            var data=editor.Options;
            var app=editor.Person.App;
            bool manual=app.Kind!="zcode" && data.ModelFlag!="";
            if (manual && !editor.Inherit && editor.Model!="" && ChosenModel(editor)==null) editor.Custom=true;
            var tools=Row(Label(data.Choices.Count==0?"":Message("{0} 个候选",data.Choices.Count),12,Muted));
            if (manual) {
                var custom=Btn(Label("自定义模型",12.5,editor.Custom?TextInk:LinkText,true),delegate {
                    if (!editor.Custom) {
                        editor.Custom=true;editor.Model="";editor.Provider=app.Kind=="dsh"?"deepseek-official":"";
                        editor.Inherit=false;editor.Effort="";
                        PaintModelEditor(editor);
                    }
                },26,0,editor.Custom?SelectedFill:null,8);
                custom.Padding=Inset(10,0);
                AutomationProperties.SetName(custom,"自定义模型");
                tools.Children.Add(Space(custom,7));
            }
            var heading=Pair(Label("模型",13.5,TextInk,true),tools);
            editor.Body.Children.Add(Space(heading,0,0,0,6));
            var list=Stack();
            var scroll=Scroll(list);
            scroll.Height=Math.Min(155,Math.Max(92,WindowHeight-465));
            Action<string,string,string,bool,bool> add=delegate(string label,string id,string provider,bool inherit,bool current) {
                bool selected=!editor.Custom && (inherit?editor.Inherit:!editor.Inherit && id==editor.Model && provider==editor.Provider);
                var text=RawLabel(id==""?Translate(label):label,13,selected?TextInk:Secondary,selected);
                var details=Row();
                if (current) details.Children.Add(Space(Label(app.Kind=="codex"?"推荐":"当前",11.5,Muted),0,0,9));
                if (data.Choices.Count(item=>item.Id==id)>1 && provider!="") details.Children.Add(Space(Label(provider,11.5,Muted),0,0,8));
                if (selected) details.Children.Add(Icon("check",16,TextInk,2));
                var option=Btn(Pair(text,details),delegate {
                    if (selected) return;
                    editor.Custom=false;
                    editor.Model=inherit?app.Selection:id;editor.Provider=inherit?app.Provider:provider;
                    editor.Effort=inherit?app.Effort:"";editor.Inherit=inherit;
                    double position=scroll.VerticalOffset;
                    PaintModelEditor(editor);
                    var next=editor.Body.Children[1] as Border;
                    if (next!=null) ((ScrollViewer)next.Child).ScrollToVerticalOffset(position);
                },30,0,selected?SelectedFill:null,9);
                option.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                option.Padding=Inset(10,0);
                AutomationProperties.SetName(option,inherit?Translate("跟随客户端配置"):id==""?Translate("客户端默认模型"):Translate("模型")+" "+id);
                AutomationProperties.SetItemStatus(option,selected?"已选择":"");
                option.ToolTip=id!=""?id:Translate(label);
                list.Children.Add(option);
            };
            if (!editor.Profile) add(app.Selection=="" && app.Effort==""?"跟随客户端默认设置":Translate("跟随客户端配置")+" · "+OptionsLabel(app),"","",true,false);
            if (editor.Profile || app.Selection!="" || app.Effort!="" || (!editor.Inherit && !editor.Custom && editor.Model==""))
                add("客户端默认模型","","",false,false);
            foreach (var option in data.Choices) {
                string label=option.Name;
                if (!String.Equals(label.Replace(" ","-"),option.Id,StringComparison.OrdinalIgnoreCase))
                    label+="   "+option.Id;
                add(label,option.Id,option.Provider,false,option.Current);
            }
            var listBox=Box(Surface,12,BorderLine,scroll);
            listBox.Padding=new Thickness(4);
            if (list.Children.Count<=3) scroll.Height=list.Children.Count*30;
            else if (editor.Custom) scroll.Height=Math.Max(65,scroll.Height-46);
            editor.Body.Children.Add(listBox);
            var levels=Stack();
            Action drawLevels=delegate {
                levels.Children.Clear();
                var allowed=AllowedLevels(editor);
                var header=Pair(Label("思考强度",13.5,TextInk,true),Label(OptionsLabel(editor.Result()),12,Muted));
                levels.Children.Add(Space(header,0,0,0,7));
                if (allowed.Length==0) {
                    string why=(editor.Custom || app.Kind=="dsh") && editor.Model==""?"选择或输入模型后可调整强度。":"该接口或模型未提供可调档位，使用客户端默认值。";
                    levels.Children.Add(Body(why,12.5,Muted,19));
                    return;
                }
                var choices=new WrapPanel();
                foreach (var key in new[]{""}.Concat(allowed)) {
                    string value=key;
                    bool activeChoice=value==editor.Effort;
                    var button=Btn(Label(EffortTitle(value),12.5,activeChoice?OnAccent:Secondary,true),delegate {
                        editor.Inherit=false;editor.Effort=value;
                        PaintModelEditor(editor);
                    },29,0,activeChoice?Accent:Surface,10,activeChoice?null:BorderLine);
                    button.Padding=Inset(12,0);
                    AutomationProperties.SetName(button,Translate("思考强度")+" "+EffortTitle(value));
                    AutomationProperties.SetItemStatus(button,activeChoice?"已选择":"");
                    button.ToolTip=value==""?Translate("使用模型默认强度"):value;
                    choices.Children.Add(Space(button,0,0,6,5));
                }
                levels.Children.Add(choices);
            };
            if (manual && editor.Custom) {
                var entry=new TextBox {Text=editor.Model,MaxLength=150};
                editor.Body.Children.Add(Space(Field(entry,"输入客户端中的模型标识"),0,8));
                entry.Loaded+=delegate { entry.Focus();entry.CaretIndex=entry.Text.Length; };
                entry.TextChanged+=delegate {
                    editor.Model=entry.Text.Trim();editor.Provider=app.Kind=="dsh"?"deepseek-official":"";editor.Inherit=false;
                    editor.Effort="";drawLevels();
                    editor.SignIn.Visibility=Visibility.Collapsed;
                    editor.State.Text=Translate("按客户端支持的模型标识填写。测试会消耗少量额度。");editor.State.Foreground=Paint(Muted);
                };
            }
            editor.Body.Children.Add(Space(levels,0,12));
            drawLevels();
            editor.State.Text=Translate(editor.Custom?"请填写客户端支持的模型标识。":data.Note)+SentenceGap+Translate("测试会消耗少量额度。");editor.State.Foreground=Paint(Muted);
            if (!editor.Inherit && !editor.Custom && editor.Model!="" && ChosenModel(editor)==null) {
                editor.State.Text=Translate("已保存的模型当前不在可用列表中。请重选或刷新。");
                editor.State.Foreground=Paint(ProblemInk);
            } else if (editor.Effort!="" && !AllowedLevels(editor).Contains(editor.Effort)) {
                editor.State.Text=Translate("所选档位已不可用，请为该模型重新选择思考强度。");
                editor.State.Foreground=Paint(ProblemInk);
            }
            int chosen=data.Choices.FindIndex(item=>item.Id==editor.Model && item.Provider==editor.Provider);
            if (!editor.Inherit && chosen>=0) scroll.ScrollToVerticalOffset(Math.Max(0,(chosen-1)*30));
        }
    }
}
