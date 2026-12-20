using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace AgentHub
{
    internal partial class Desk
    {
        readonly string[][] preferences = {
            new [] { "应用", "常规", "gear", "语言 偏好 输入 发送 回车 Enter 消息 工作目录 工作文件夹 新对话的默认文件夹 自选文件夹 文档 路径 保存位置 托盘 关闭 后台 退出" },
            new [] { "应用", "外观", "sun", "颜色 主题 系统 深色 浅色 黑白 模型 动画 启动动画 开场 粒子 预览" },
            new [] { "应用", "通知", "bell", "桌面通知 轮次 协作完成 任务完成 后台 聚焦 权限申请 批准 问题 客户端提问 补充信息 反馈请求与任务异常 执行失败 消息 提醒 通知提示音 声音 静音" },
            new [] { "应用", "语音", "mic", "听写 语音 语言 麦克风 录音 声音 离线 识别" },
            new [] { "应用", "配置", "sliders", "客户端 协作 角色 分工" },
            new [] { "应用", "个性化", "compass", "自定义背景 照片 图片 壁纸 透明度 磨砂 玻璃 导入照片 更换照片 移除背景" },
            new [] { "应用", "键盘快捷键", "keyboard", "按键 快捷方式 自定义 热键 改键 恢复默认 新建对话 搜索对话 切换侧栏 切换标签页 搜索设置 返回应用" },
            new [] { "数据与隐私", "导入导出", "transfer", "导入对话 导出对话 一键导出 聊天记录 备份 恢复 迁移 JSON 文件夹" },
            new [] { "数据与隐私", "已归档的聊天", "archive", "对话 归档 取消归档 恢复 聊天记录" },
            new [] { "数据与隐私", "设备存储", "folder", "" },
            new [] { "集成", "插件", "plug", "正在开发" }
        };
        bool showingPreferences;
        string category="常规", queryText="";
        TextBox settingQuery;
        StackPanel settingLinks;
        Border settingBody;
        ScrollViewer settingScroll;
        double savedScroll;

        void OpenPreferences(string page)
        {
            CloseOverlay();
            ClearNotice();
            if (!showingPreferences) {
                savedScroll=transcript==null?0:transcript.VerticalOffset;
                queryText="";
            }
            showingPreferences=true;
            category=page;
            Redraw();
        }
        void ReturnHome()
        {
            CloseOverlay();
            if (!showingPreferences) return;
            if (toast!=null && toast.IsHitTestVisible) ClearNotice();
            showingPreferences=false;
            category="常规";queryText="";
            settingQuery=null;archiveQuery=null;settingLinks=null;settingBody=null;settingScroll=null;
            Redraw();
            if (transcript!=null) transcript.ScrollToVerticalOffset(savedScroll);
        }
        void ShowSection(string page)
        {
            if (toast!=null && toast.IsHitTestVisible) ClearNotice();
            category=page;
            RebuildLinks();
            settingBody.Child=PreferenceDetails();
            settingScroll.ScrollToTop();
        }
        void RebuildLinks()
        {
            settingLinks.Children.Clear();
            string previousGroup=null;
            string first=null;
            foreach (var entry in preferences) {
                string section=entry[0],page=entry[1],icon=entry[2];
                if ((section+" "+page+" "+entry[3]+" "+Translate(section)+" "+Translate(page)+" "+Translate(entry[3])).IndexOf(queryText.Trim(),StringComparison.CurrentCultureIgnoreCase)<0) continue;
                if (first==null) first=page;
                if (section!=previousGroup) {
                    settingLinks.Children.Add(Space(Label(section,12.5,PhotoVisible?GlassSecondary:Muted,true),10,previousGroup==null?16:20,0,7));
                    previousGroup=section;
                }
                bool activePage=category==page;
                var label=Label(page,13.5,activePage?SideActive:PhotoVisible?GlassSecondary:SideText,activePage);
                var button=Btn(Prefix(Space(Icon(icon,15,activePage?SideActive:SideText,1.65),0,0,9),label),
                    delegate { ShowSection(page); },30,0,activePage?SelectedFill:null,10);
                if (activePage) button.Background=ActiveRowBrush();
                button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                button.Padding=Inset(10,0);
                AutomationProperties.SetName(button,Translate(page));
                AutomationProperties.SetAutomationId(button,"settings.page."+icon);
                settingLinks.Children.Add(Space(button,0,0,0,1));
            }
            if (first==null) settingLinks.Children.Add(Space(CenterOf(Label("没有匹配的设置",13,Muted)),0,24));
            settingLinks.Tag=first;
        }
        FrameworkElement PreferenceLayout()
        {
            var page=Columns(258,-1);
            page.Background=PhotoVisible?Brushes.Transparent:Paint(SidebarColor);
            var left=Rows(30,0,-1);
            left.Background=PhotoVisible?Frost(left,darkTheme?.70:.63):ChromeBrush(false);
            var exit=Btn(Row(Space(Icon("back",16,Secondary,1.7),0,0,9),Label("返回应用",13.5,TextInk,true)),ReturnHome,30,0,SelectedFill,10);
            exit.HorizontalContentAlignment=HorizontalAlignment.Left;
            exit.Padding=Inset(10,0);
            AutomationProperties.SetName(exit,Translate("返回应用"));
            exit.ToolTip=ShortcutHint("返回应用",Shortcut.Back);
            AutomationProperties.SetAcceleratorKey(exit,ShortcutLabel(Shortcut.Back));
            Put(left,Space(exit,7,0,8));
            var search=settingQuery=new TextBox { Text=queryText, FontFamily=Font, FontSize=13.5,Foreground=Paint(TextInk),
                VerticalContentAlignment=VerticalAlignment.Center,MaxLength=80 };
            AutomationProperties.SetName(search,Translate("搜索设置"));
            search.ToolTip=ShortcutHint("搜索设置",Shortcut.SearchSettings);
            AutomationProperties.SetAcceleratorKey(search,ShortcutLabel(Shortcut.SearchSettings));
            var placeholder=Label("搜索",13,PhotoVisible?GlassSecondary:Muted);
            placeholder.IsHitTestVisible=false;
            var clear=ActionIcon("close","清空搜索",delegate { search.Clear();search.Focus(); },22,14,Muted);
            var searchBox=Box(null,18,StrongLine,Prefix(Space(Icon("search",15,Muted),0,0,7),Pair(Overlay(placeholder,search),clear)));
            searchBox.Height=32;
            searchBox.Padding=Gap(11,0,6);
            searchBox.MouseLeftButtonDown+=delegate { search.Focus(); };
            search.GotKeyboardFocus+=delegate { searchBox.BorderBrush=Paint(Muted); };
            search.LostKeyboardFocus+=delegate { searchBox.BorderBrush=Paint(StrongLine); };
            Put(left,Space(searchBox,7,16,8),0,1);
            settingLinks=Stack();
            var navigation=Scroll(Space(settingLinks,7,0,8,4));
            Put(left,navigation,0,2);
            Action filter=delegate {
                queryText=search.Text;
                clear.Visibility=queryText.Length==0?Visibility.Collapsed:Visibility.Visible;
                placeholder.Visibility=queryText.Length==0?Visibility.Visible:Visibility.Collapsed;
                RebuildLinks();
                navigation.ScrollToTop();
            };
            search.TextChanged+=delegate { filter(); };
            search.KeyDown+=delegate(object sender,KeyEventArgs args) {
                if (args.Key==Key.Enter && settingLinks.Tag!=null) {
                    ShowSection((string)settingLinks.Tag);args.Handled=true;
                }
            };
            filter();
            Put(page,left);
            settingBody=Box(null,0,null,PreferenceDetails());
            settingBody.MaxWidth=1080;
            settingBody.Margin=Gap(20,22,26,40);
            settingScroll=Scroll(settingBody);
            var right=Box(Surface,16,PaneLine,settingScroll);
            FrostCard(right,.88);
            right.CornerRadius=new CornerRadius(16,0,0,0);
            right.BorderThickness=Gap(1,1);
            right.Padding=Gap(0,2,1);
            Put(page,right,1);
            return page;
        }
        FrameworkElement PreferenceDetails()
        {
            archiveQuery=null;
            var panel=Stack(Label(category,23,TextInk,true));
            switch(category) {
                case "常规":
                    panel.Children.Add(Subtitle("设置应用语言和其他偏好"));
                    panel.Children.Add(GroupTitle("常规"));
                    panel.Children.Add(SettingRow("应用语言","当前界面使用的语言",InterfaceLanguageSelector()));
                    panel.Children.Add(SettingRow("关闭到系统托盘","关闭窗口后继续运行任务，右键托盘图标可退出。",
                        TogglePreference("关闭到系统托盘",closeToTray,UpdateTrayPreference)));
                    panel.Children.Add(SettingRow("按 Enter 发送","关闭后，按 Enter 换行，按 Ctrl + Enter 发送",
                        TogglePreference("按 Enter 发送",enterSends,delegate { enterSends=!enterSends; })));
                    var folders=SettingRow("新对话的默认文件夹",FolderCaption(DefaultFolder,preferredFolder==""),
                        Press("更改文件夹",DefaultFolderOptions,false,"folder",31));
                    if (DefaultFolder!="") folders.ToolTip=DefaultFolder;
                    panel.Children.Add(folders);
                    panel.Children.Add(GroupTitle("协作图"));
                    panel.Children.Add(SettingRow("显示模型名称","在客户端卡片中显示模型名称",
                        TogglePreference("显示模型名称",displayModel,delegate { displayModel=!displayModel; })));
                    panel.Children.Add(SettingRow("减少动态效果","跳过启动动画，并暂停协作图连线和进度图标的动画",
                        TogglePreference("减少动态效果",reducedMotion,delegate { reducedMotion=!reducedMotion; })));
                    break;
                case "外观":
                    panel.Children.Add(Subtitle("选择界面主题"));
                    panel.Children.Add(GroupTitle("主题"));
                    var themeOptions=Columns(-1,-1,-1);
                    themeOptions.Width=634;
                    string[] choices={ "跟随系统","浅色","深色" };
                    for (int index=0;index<choices.Length;index++) {
                        int option=index;
                        var preview=ThemeOption(choices[index],option);
                        Put(themeOptions,Space(preview,0,18,index==2?0:14,12),index);
                    }
                    panel.Children.Add(new Viewbox { Child=themeOptions,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,
                        HorizontalAlignment=HorizontalAlignment.Left });
                    panel.Children.Add(Space(Body("默认跟随 Windows 的应用主题。手动选择后，应用会记住你的设置。",13,Muted,22),0,5,0,12));
                    OpeningPreferences(panel);
                    break;
                case "通知":
                    AddNotificationPreferences(panel);
                    break;
                case "语音":
                    VoicePreferences(panel);
                    break;
                case "个性化":
                    WallpaperPreferences(panel);
                    break;
                case "配置":
                    panel.Children.Add(Subtitle("管理当前对话使用的客户端"));
                    panel.Children.Add(GroupTitle("协作"));
                    panel.Children.Add(SettingRow("客户端","检查安装、后台连通性和实际可用性",Press("客户端管理",Manage)));
                    panel.Children.Add(SettingRow("当前分工","至少保留一名决策者和一名执行者，监督者可选",Press("调整分工",delegate { Assign(0); })));
                    break;
                case "导入导出":
                    TransferPreferences(panel);
                    break;
                case "已归档的聊天":
                    ArchivePreferences(panel);
                    break;
                case "设备存储":
                    panel.Children.Add(Subtitle("本地对话和客户端配置"));
                    panel.Children.Add(GroupTitle("本机存储"));
                    panel.Children.Add(SettingRow("对话记录","使用当前 Windows 用户的加密保护保存草稿、任务与回复。删除对话会一并移除其记录。",Label(Message("{0} 个对话",sessions.Count),13,Muted)));
                    panel.Children.Add(SettingRow("附件","只保存文件位置和基本信息。临时目录中未修改的附件副本会在本轮结束后清理。",Label("本机",13,Muted)));
                    panel.Children.Add(SettingRow("本地记录位置",statePath==""?"当前窗口未开启保存":statePath,Label("",13,Muted)));
                    break;
                case "键盘快捷键":
                    ShortcutPreferences(panel);
                    break;
                case "插件":
                    var page=Rows(0,-1);
                    Put(page,panel);
                    var plug=Box(Tint,27,null,Icon("plug",26,Secondary,1.65));
                    plug.Width=plug.Height=54;
                    var status=Label("正在开发",16,TextInk,true);
                    AutomationProperties.SetAutomationId(status,"settings.plugins.status");
                    var placeholder=CenterOf(Stack(CenterOf(plug),Space(CenterOf(status),0,14)));
                    placeholder.VerticalAlignment=VerticalAlignment.Center;
                    Put(page,Space(placeholder,0,16,0,45),0,1);
                    return page;
            }
            return panel;
        }
        static TextBlock Subtitle(string text)
        {
            return Space(Body(text,13.5,Muted,20),0,5);
        }
        static StackPanel GroupTitle(string title)
        {
            return Stack(Space(Label(title,14,TextInk,true),0,35,0,14),Rule());
        }
        static Grid SettingRow(string title,string description,FrameworkElement action)
        {
            var content=Stack(Label(title,13.5,TextInk,true));
            if (description!=null) content.Children.Add(Space(Body(description,13,Muted,20),0,4));
            var item=Pair(Space(content,0,description==null?12:14,18,description==null?12:14),action);
            var group=Rows(0,1);
            Put(group,item); Put(group,Rule(),0,1);
            return group;
        }
        Button TogglePreference(string name,bool enabled,Action update)
        {
            var thumb=Dot(enabled?ToggleKnob:TextInk,15);
            thumb.HorizontalAlignment=enabled?HorizontalAlignment.Right:HorizontalAlignment.Left;
            thumb.Margin=Inset(3,0);
            var button=Btn(thumb,delegate { update();SaveSoon();ShowSection(category); },21,36,enabled?ToggleColor:StrongLine,11);
            button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            AutomationProperties.SetName(button,Translate(name));
            AutomationProperties.SetItemStatus(button,Translate(enabled?"已开启":"已关闭"));
            return button;
        }
        FrameworkElement ThemeOption(string name,int option)
        {
            bool selected=themeMode==option;
            var mock=Columns(option==0?-1:-.01,-1);
            mock.Height=100;
            mock.Width=181;
            if (option==0) {
                Put(mock,MiniWindow(false));
                Put(mock,MiniWindow(true),1);
            } else {
                var face=MiniWindow(option==2);
                Put(mock,face);Grid.SetColumnSpan(face,2);
            }
            var tick=Box(selected?TextInk:null,10,selected?TextInk:StrongLine);
            tick.Width=tick.Height=17;
            if (selected) tick.Child=Icon("check",13,Surface,2.5);
            var main=Stack(mock,Space(Pair(Label(name,13.5,TextInk,true),tick),6,11,6,5));
            var button=Btn(main,delegate { SelectTheme(option); },0,0,Surface,16,selected?TextInk:BorderLine);
            button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            button.MaxWidth=202;
            button.Padding=new Thickness(8);
            button.BorderThickness=new Thickness(selected?2:1);
            AutomationProperties.SetName(button,Translate(name));
            return button;
        }
        FrameworkElement MiniWindow(bool dark)
        {
            string background=dark?"#171819":"#F5F5F5";
            string shell=dark?"#191C25":"#E3E3E3";
            string line=dark?"#85868B":"#BFBFBF";
            var outer=Columns(-.29,-.71);
            outer.Height=76;
            var side=Stack();
            for (int index=0;index<4;index++) {
                var mock=Box(line,2);mock.Height=3;
                side.Children.Add(Space(mock,5,5,index%2==0?5:9));
            }
            Put(outer,Space(side,0,6,0,0));
            var main=Rows(-1,17);
            var message=RightOf(Box(shell,5));
            message.Width=28;message.Height=11;
            Put(main,Space(TopOf(message),0,12,7));
            var editor=Box(dark?"#353637":shell,6);
            editor.Child=Space(RightOf(Dot(dark?"#FAFAFA":"#111111",8)),0,0,4);
            Put(main,Space(editor,6,0,6,4),0,1);
            Put(outer,Box(background,6,null,main),1);
            var card=Box(shell,6,null,outer);
            card.Margin=Inset(9,10);
            return Box(dark?"#373737":"#EEEEEE",10,null,card);
        }
    }
}
