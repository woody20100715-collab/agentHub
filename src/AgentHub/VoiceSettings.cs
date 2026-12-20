using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace AgentHub
{
    internal partial class Desk
    {
        sealed class SpokenLanguage
        {
            public readonly string Tag,Name,Native;
            public SpokenLanguage(string code,string name,string native)
            { Tag=code;Name=name;Native=native; }
        }
        static readonly SpokenLanguage[] spokenLanguages={
            new SpokenLanguage("auto","自动识别","中、英、日、韩、粤"),
            new SpokenLanguage("zh","普通话","简体中文"),
            new SpokenLanguage("en","英语","English"),
            new SpokenLanguage("yue","粤语","广东话"),
            new SpokenLanguage("ja","日语","日本語"),
            new SpokenLanguage("ko","韩语","한국어"),
            new SpokenLanguage("multi","多语种自动识别","Whisper"),
            new SpokenLanguage("fr","法语","Français"),
            new SpokenLanguage("de","德语","Deutsch"),
            new SpokenLanguage("es","西班牙语","Español"),
            new SpokenLanguage("it","意大利语","Italiano"),
            new SpokenLanguage("pt","葡萄牙语","Português"),
            new SpokenLanguage("ru","俄语","Русский"),
            new SpokenLanguage("ar","阿拉伯语","العربية"),
            new SpokenLanguage("hi","印地语","हिन्दी"),
            new SpokenLanguage("vi","越南语","Tiếng Việt"),
            new SpokenLanguage("th","泰语","ไทย"),
            new SpokenLanguage("id","印度尼西亚语","Bahasa Indonesia"),
            new SpokenLanguage("tr","土耳其语","Türkçe"),
            new SpokenLanguage("nl","荷兰语","Nederlands"),
            new SpokenLanguage("pl","波兰语","Polski"),
            new SpokenLanguage("sv","瑞典语","Svenska"),
            new SpokenLanguage("uk","乌克兰语","Українська"),
            new SpokenLanguage("ms","马来语","Bahasa Melayu"),
            new SpokenLanguage("fi","芬兰语","Suomi"),
            new SpokenLanguage("da","丹麦语","Dansk"),
            new SpokenLanguage("el","希腊语","Ελληνικά"),
            new SpokenLanguage("cs","捷克语","Čeština")
        };
        static string NormalizeVoice(string language)
        {
            string code=(language??"").ToLowerInvariant().Replace('_','-');
            if (code=="zh-hk" || code=="zh-mo") return "yue";
            code=code.Split('-')[0];
            return spokenLanguages.Any(item=>item.Tag==code)?code:"auto";
        }
        static bool FastVoice(string tag)
        {
            return tag=="auto" || tag=="zh" || tag=="en" || tag=="ja" || tag=="ko" || tag=="yue";
        }
        string VoiceLanguageName()
        {
            return Translate(spokenLanguages.First(item=>item.Tag==voiceLanguage).Name);
        }
        void ChooseVoice(string tag)
        {
            CloseOverlay();
            voiceLanguage=NormalizeVoice(tag);
            if (voicePreload) PrepareDecoder();
            else ReleaseDecoder();
            SaveSoon();
            if (showingPreferences) ShowSection("语音");
        }
        void VoiceLanguageDialog()
        {
            var query=new TextBox { MaxLength=48 };
            var search=Field(query,"搜索听写语言","search");
            var list=Stack();
            var scroll=Scroll(list);
            scroll.Height=Math.Max(156,Math.Min(355,WindowHeight-275));
            Action filter=delegate {
                list.Children.Clear();
                string filterText=query.Text.Trim();
                bool previousFast=false;
                foreach (var lang in spokenLanguages) {
                    if ((lang.Name+" "+Translate(lang.Name)+" "+lang.Native+" "+lang.Tag).IndexOf(filterText,StringComparison.OrdinalIgnoreCase)<0) continue;
                    bool fast=FastVoice(lang.Tag);
                    if (list.Children.Count==0 || fast!=previousFast)
                        list.Children.Add(Space(Label(fast?"快速听写":"更多语言",12,Muted,true),10,12,0,4));
                    previousFast=fast;
                    bool selected=lang.Tag==voiceLanguage;
                    var pick=lang;
                    var caption=Row(Label(lang.Name,13.5,TextInk,selected));
                    if (Translate(lang.Name)!=lang.Native) caption.Children.Add(Space(Label(lang.Native,12.5,Muted),10));
                    var check=Icon("check",16,TextInk,2.2);
                    check.Visibility=selected?Visibility.Visible:Visibility.Hidden;
                    var button=Btn(Pair(caption,check),delegate { ChooseVoice(pick.Tag); },35,0,selected?SelectedFill:null,10);
                    button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                    button.Padding=Inset(11,0);
                    AutomationProperties.SetName(button,Translate(lang.Name));
                    AutomationProperties.SetItemStatus(button,selected?"已选中":"");
                    list.Children.Add(button);
                }
                if (list.Children.Count==0) list.Children.Add(Space(CenterOf(Label("没有匹配的语言",13.5,Muted)),0,38));
                scroll.ScrollToTop();
            };
            query.TextChanged+=delegate {filter();};
            query.PreviewKeyDown+=delegate(object sender,KeyEventArgs e) {
                var first=list.Children.OfType<Button>().FirstOrDefault();
                if (first==null) return;
                if (e.Key==Key.Down) {e.Handled=true;first.Focus();}
                else if (e.Key==Key.Return) {e.Handled=true;first.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
            };
            filter();
            Dialog("听写语言",Stack(search,Space(scroll,0,4)),null,450,query);
        }
        void VoicePreferences(StackPanel panel)
        {
            panel.Children.Add(Subtitle("点击发送键左侧的麦克风开始听写"));
            panel.Children.Add(GroupTitle("听写"));
            var choice=Btn(Row(Label(VoiceLanguageName(),13,TextInk,true),Space(Icon("down",14,Secondary),8)),
                VoiceLanguageDialog,31,0,Raised,11,BorderLine);
            choice.Padding=Inset(12,0);
            AutomationProperties.SetItemStatus(choice,VoiceLanguageName());
            panel.Children.Add(NotificationRow("听写语言",voiceLanguage=="auto"?
                "自动识别普通话、英语、日语、韩语和粤语。说短句时，指定语言通常更稳。":
                voiceLanguage=="multi"?"使用 Whisper 本地识别多种语言。":Message("使用{0}听写。",VoiceLanguageName()),choice));
            panel.Children.Add(NotificationRow("提前加载语音模型","在后台准备当前语言，缩短第一次听写的等待时间。空闲 10 分钟后释放内存。",
                NotificationToggle(voicePreload,delegate(bool enabled) {
                    voicePreload=enabled;
                    if (enabled) PrepareDecoder();else ReleaseDecoder();
                })));
            panel.Children.Add(NotificationRow("麦克风","使用 Windows 默认输入设备。只有开始听写后才会录音。",
                Press("声音设置",delegate {
                    try { Process.Start(new ProcessStartInfo("ms-settings:sound"){UseShellExecute=true}); }
                    catch (Exception) { Notice("无法打开 Windows 声音设置"); }
                },false,null,31)));
            panel.Children.Add(GroupTitle("使用方法"));
            var help=Stack();
            string[] tips={"取消这次听写，保留原草稿","停止录音，将文字填入输入框","识别完最后一句后发送"};
            for (int i=0;i<tips.Length;i++) {
                var square=Box(Secondary,1);square.Height=square.Width=9;
                FrameworkElement icon=i==1?(FrameworkElement)square:Icon(i==0?"close":"up",16,i==2?"#FFFFFF":TextInk,2);
                var circle=Box(i==2?"#598EED":Tint,12,null,icon);
                circle.Height=circle.Width=24;
                help.Children.Add(Space(Row(circle,Space(Label(tips[i],13,Secondary),10)),0,10));
            }
            panel.Children.Add(help);
            panel.Children.Add(Space(Body(Message("音频仅在本机处理，不保存录音。当前引擎为 {0}。",
                FastVoice(voiceLanguage)?"SenseVoice Small":"Whisper Base"),12.5,Muted,20),0,16));
        }
    }
}
