using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace AgentHub
{
    internal partial class Desk
    {
        // The codes also form the column header of Languages.tsv.
        static readonly string[] languageCodes={"zh-CN","en-US","ja-JP","ko-KR","zh-TW"};
        static readonly string[] languageNames={"简体中文","English","日本語","한국어","繁體中文"};
        static readonly int[] languageOrder={-1,0,4,1,2,3};
        static readonly Dictionary<string,string[]> labels=LoadInterfaceLabels();
        static string interfaceLanguage="system";
        static volatile int languageColumn;
        Button languageButton;

        static Dictionary<string,string[]> LoadInterfaceLabels()
        {
            var table=new Dictionary<string,string[]>(StringComparer.Ordinal);
            using (var resource=Assembly.GetExecutingAssembly().GetManifestResourceStream("Languages.tsv"))
            using (var reader=new StreamReader(resource,Encoding.UTF8)) {
                if (reader.ReadLine()!=String.Join("\t",languageCodes)) throw new InvalidDataException("Languages.tsv");
                string line;
                while ((line=reader.ReadLine())!=null) {
                    if (line.Length==0) continue;
                    var row=line.Split('\t');
                    if (row.Length!=languageCodes.Length || Array.Exists(row,String.IsNullOrEmpty))
                        throw new InvalidDataException("Languages.tsv: "+row[0]);
                    table.Add(row[0],row);
                }
            }
            return table;
        }
        static string NormalizeInterfaceLanguage(string code)
        {
            return languageCodes.FirstOrDefault(item=>String.Equals(item,(code??"").Trim(),StringComparison.OrdinalIgnoreCase))??"system";
        }
        static string MatchInterfaceLanguage(string name)
        {
            var parts=(name??"").Replace('_','-').ToLowerInvariant().Split('-');
            switch (parts[0]) {
                case "en":return "en-US";
                case "ko":return "ko-KR";
                case "ja":return "ja-JP";
                case "zh":return parts.Any(p=>p=="hant" || p=="tw" || p=="hk" || p=="mo" || p=="cht")?"zh-TW":"zh-CN";
                default:return "zh-CN";
            }
        }
        [DllImport("kernel32.dll")]
        static extern ushort GetUserDefaultUILanguage();
        static string SystemInterfaceLanguage()
        {
            try { return MatchInterfaceLanguage(CultureInfo.GetCultureInfo((int)GetUserDefaultUILanguage()).Name); }
            catch (CultureNotFoundException) { return MatchInterfaceLanguage(CultureInfo.CurrentUICulture.Name); }
        }
        static string EffectiveInterfaceLanguage() { return languageCodes[languageColumn]; }
        static string Translate(string text)
        {
            // Only exact program strings are keys. Do not scan paths, names, prompts or replies.
            int column=languageColumn;
            string[] translated;
            return column!=0 && text!=null && labels.TryGetValue(text,out translated)?translated[column]:text;
        }
        static string SentenceGap { get { return languageColumn==1 || languageColumn==3?" ":""; } }
        static string SentenceEnd { get { return languageColumn==1 || languageColumn==3?".":"。"; } }
        static string Message(string key,params object[] args)
        {
            return String.Format(CultureInfo.GetCultureInfo(EffectiveInterfaceLanguage()),Translate(key),args);
        }
        static string RoleTitle(int index) { return Translate(index==0?"决策者":index==1?"执行者":"监督者"); }
        static string SessionTitle(Session session)
        {
            return session.Name=="新建对话" && session.Items.Count==0?Translate("新建对话"):session.Name;
        }
        void ApplyInterfaceLanguage()
        {
            string code=interfaceLanguage=="system"?SystemInterfaceLanguage():interfaceLanguage;
            languageColumn=Math.Max(0,Array.IndexOf(languageCodes,code));
            Language=XmlLanguage.GetLanguage(EffectiveInterfaceLanguage());
            string preferred=code=="ja-JP"?"Yu Gothic UI, Meiryo UI":code=="ko-KR"?"Malgun Gothic":
                code=="zh-TW"?"Microsoft JhengHei UI, Microsoft JhengHei":"Microsoft YaHei UI, Microsoft YaHei";
            string family=preferred+", Microsoft YaHei UI, Microsoft JhengHei UI, Yu Gothic UI, Malgun Gothic";
            FontFamily=Font=new FontFamily("Segoe UI, "+family);
            Semibold=new FontFamily("Segoe UI Semibold, "+family);
        }
        void SelectInterfaceLanguage(int column)
        {
            string code=column<0?"system":languageCodes[column];
            CloseOverlay();
            if (code==interfaceLanguage) { languageButton.Focus();return; }
            interfaceLanguage=code;
            ApplyInterfaceLanguage();
            queryText="";
            ClearNotice();
            Redraw();
            SaveSoon();
            if (languageButton!=null) languageButton.Focus();
        }
        FrameworkElement InterfaceLanguageSelector()
        {
            string system=Translate("跟随系统");
            string selection=interfaceLanguage=="system"?system+" · "+languageNames[languageColumn]:languageNames[languageColumn];
            var caption=Label(selection,13,TextInk,true);
            var button=languageButton=Btn(Row(caption,Space(Icon("down",14,Secondary),9)),null,32,0,darkTheme?"#1F2021":Surface,10,BorderLine);
            button.Padding=Gap(12,0,9);
            button.MinWidth=105;
            AutomationProperties.SetName(button,Translate("应用语言"));
            AutomationProperties.SetAutomationId(button,"settings.language");
            AutomationProperties.SetItemStatus(button,selection);
            button.Click+=delegate {
                var choices=Stack();
                var entries=new Button[languageOrder.Length];
                int current=0;
                for (int index=0;index<entries.Length;index++) {
                    int target=index,column=languageOrder[index];
                    string code=column<0?"system":languageCodes[column];
                    string name=column<0?system:languageNames[column];
                    bool selected=code==interfaceLanguage;
                    if (selected) current=index;
                    var tick=Icon("check",15,TextInk,2);
                    tick.Visibility=selected?Visibility.Visible:Visibility.Hidden;
                    var title=Label(name,13.5,TextInk,selected);
                    if (column>=0) title.Language=XmlLanguage.GetLanguage(code);
                    var line=Pair(title,tick);
                    var option=entries[index]=Btn(line,delegate { SelectInterfaceLanguage(column); },34,0,selected?SelectedFill:null,9);
                    option.Padding=Inset(11,0);
                    option.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                    AutomationProperties.SetName(option,name);
                    AutomationProperties.SetAutomationId(option,"language."+code);
                    AutomationProperties.SetItemStatus(option,Translate(selected?"已选中":"未选中"));
                    option.PreviewKeyDown+=delegate(object sender,KeyEventArgs args) {
                        int next;
                        switch (args.Key) {
                            case Key.Up:next=(target+entries.Length-1)%entries.Length;break;
                            case Key.Down:next=(target+1)%entries.Length;break;
                            case Key.Home:next=0;break;
                            case Key.End:next=entries.Length-1;break;
                            default:return;
                        }
                        entries[next].Focus();
                        args.Handled=true;
                    };
                    choices.Children.Add(option);
                    if (index==0) choices.Children.Add(Space(Rule(),9,4,9,4));
                }
                Pop(button,choices,Math.Max(222,button.ActualWidth),false,true);
                entries[current].Focus();
            };
            button.PreviewKeyDown+=delegate(object sender,KeyEventArgs args) {
                if (args.Key!=Key.Down && args.Key!=Key.Up) return;
                args.Handled=true;
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            };
            return button;
        }
    }
}
