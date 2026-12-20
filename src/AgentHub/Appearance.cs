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
using System.Runtime.InteropServices;
using Microsoft.Win32;
using System.Windows.Interop;

namespace AgentHub
{
    internal partial class Desk
    {
        static bool darkTheme=ReadWindowsTheme();
        static int themeMode;
        const string TextInk="Text",Secondary="Secondary",Muted="Muted",BorderLine="Line",StrongLine="StrongLine",
            Accent="Action",Tint="Fill",Surface="Surface",CanvasColor="Canvas",SidebarColor="Sidebar",SelectedFill="Selected",
            OnAccent="OnAccent",Raised="Raised",Composer="Composer",GridPoint="GridPoint",Subtle="Subtle",Faint="Faint",
            Track="Track",HoverLine="HoverLine",Ring="Ring",RingLine="RingLine",Highlight="Highlight",Bubble="Bubble",
            SideText="SideText",SideActive="SideActive",SideMuted="SideMuted",FrameLine="FrameLine",PaneLine="PaneLine",
            InputLine="InputLine",InputHint="InputHint",EmptySend="EmptySend",LinkText="LinkText",ModeText="ModeText",
            InputTool="InputTool",ToggleColor="ToggleColor",ToggleKnob="ToggleKnob",ActiveEdge="ActiveEdge";
        static readonly Dictionary<string,string[]> palette=new Dictionary<string,string[]> {
            {Passed,new [] {"#11724F","#66D9AD"}}, {ProblemInk,new [] {"#A65318","#F1AC70"}},
            {TextInk,new [] {"#1B1B1B","#DFDFDF"}}, {Secondary,new [] {"#414141","#C1C3C8"}},
            {Muted,new [] {"#727272","#8A8B8F"}}, {BorderLine,new [] {"#E5E5E5","#2A2B2C"}},
            {StrongLine,new [] {"#D0D0D0","#3C3C3D"}}, {Accent,new [] {"#191919","#DFDFDF"}},
            {OnAccent,new [] {"#FFFFFF","#171819"}}, {Surface,new [] {"#FFFFFF","#171819"}},
            {Tint,new [] {"#F2F2F2","#292A2B"}}, {SidebarColor,new [] {"#F6F6F6","#191C25"}},
            {CanvasColor,new [] {"#FBFBFB","#171819"}}, {SelectedFill,new [] {"#E8E8E8","#2B2E34"}},
            {Raised,new [] {"#FFFFFF","#222325"}}, {Composer,new [] {"#FFFFFF","#353637"}},
            {GridPoint,new [] {"#DCDCDC","#303133"}}, {Subtle,new [] {"#F7F7F7","#242527"}},
            {Faint,new [] {"#999999","#727478"}}, {Track,new [] {"#EAEAEA","#353637"}},
            {HoverLine,new [] {"#868686","#85868B"}}, {Ring,new [] {"#08000000","#0CFFFFFF"}},
            {RingLine,new [] {"#1A000000","#1FFFFFFF"}}, {Highlight,new [] {"#11000000","#1AFFFFFF"}},
            {Bubble,new [] {"#F1F1F1","#292A2B"}}, {SideText,new [] {"#414141","#B5B7BD"}},
            {SideActive,new [] {"#1B1B1B","#DDDFE4"}}, {SideMuted,new [] {"#727272","#8C8D92"}},
            {FrameLine,new [] {"#E5E5E5","#3E3E3E"}}, {PaneLine,new [] {"#E5E5E5","#202122"}},
            {InputLine,new [] {"#D0D0D0","#393A3B"}}, {InputHint,new [] {"#727272","#888A8D"}},
            {EmptySend,new [] {"#191919","#8A8A8B"}}, {LinkText,new [] {"#1B1B1B","#339CFF"}},
            {ModeText,new [] {"#1B1B1B","#BE95FA"}}, {InputTool,new [] {"#414141","#DA651A"}},
            {ToggleColor,new [] {"#1B1B1B","#008CFF"}}, {ToggleKnob,new [] {"#FFFFFF","#FFFFFF"}},
            {ActiveEdge,new [] {"#1B1B1B","#95989F"}}
        };
        static Brush ChromeBrush(bool titleBar)
        {
            if (!darkTheme) return Paint(SidebarColor);
            var fill=new LinearGradientBrush {
                StartPoint=new Point(0,0),EndPoint=titleBar?new Point(.72,0):new Point(1,1)
            };
            fill.GradientStops.Add(new GradientStop(Col("#1B1C1F"),0));
            fill.GradientStops.Add(new GradientStop(Col("#1B1C20"),.32));
            fill.GradientStops.Add(new GradientStop(Col(titleBar?"#191C24":"#191D24"),.79));
            fill.GradientStops.Add(new GradientStop(Col("#191C25"),1));
            fill.Freeze();
            return fill;
        }
        static Brush ActiveRowBrush()
        {
            if (!darkTheme) return Paint(SelectedFill);
            var fill=new LinearGradientBrush(Col("#2C2E32"),Col("#2B2E35"),0);
            fill.Freeze();
            return fill;
        }
        static bool ReadWindowsTheme(string preference="AppsUseLightTheme")
        {
            try {
                var value=Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",preference,1);
                return Convert.ToInt32(value??1,CultureInfo.InvariantCulture)==0;
            } catch (System.IO.IOException) { return false; }
            catch (System.Security.SecurityException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (FormatException) { return false; }
        }
        static string ResolveColor(string color)
        {
            string[] shades;
            if (palette.TryGetValue(color,out shades)) return shades[darkTheme?1:0];
            return color;
        }
        void SelectTheme(int mode)
        {
            themeMode=mode;SaveSoon();
            bool next=mode==0?ReadWindowsTheme():mode==2;
            if (darkTheme!=next) {
                darkTheme=next;
                ApplyTheme();
            }
            Redraw();
        }
        void ApplyTheme()
        {
            Background=windowEdge.Background=Paint(SidebarColor);
            windowEdge.BorderBrush=Paint(FrameLine);
            Foreground=Paint(TextInk);
            Resources["HoverBrush"]=Paint(darkTheme?"#14FFFFFF":"#0C000000");
            Resources["DownBrush"]=Paint(darkTheme?"#23FFFFFF":"#1B000000");
            Resources["FocusBrush"]=Paint(HoverLine);
            Resources["Caret"]=Paint(TextInk);
            Resources["Selection"]=Paint(darkTheme?"#91A5C1":"#8EB5E4");
            Resources["ScrollBrush"]=Paint(Faint);
            Resources["HintFill"]=Paint(Accent);
            Resources["HintText"]=Paint(OnAccent);
            Resources["ReadTextActions"]=TextActions(true);
            Resources["EditTextActions"]=TextActions(false);
            ApplyWindowEdges();
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr window,int property,ref int value,int size);
        [StructLayout(LayoutKind.Sequential)]
        struct MonitorRect
        {
            public int Left,Top,Right,Bottom;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct DisplayBounds
        {
            public int Size;
            public MonitorRect Monitor,Work;
            public int Flags;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct WindowSizeLimits
        {
            public int ReservedX,ReservedY,MaxWidth,MaxHeight,MaxLeft,MaxTop;
            public int MinTrackWidth,MinTrackHeight,MaxTrackWidth,MaxTrackHeight;
        }
        [DllImport("user32.dll")]
        static extern IntPtr MonitorFromWindow(IntPtr window,int flags);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern bool GetMonitorInfo(IntPtr monitor,ref DisplayBounds bounds);
        bool SetWorkArea(IntPtr window,IntPtr address)
        {
            if (address==IntPtr.Zero) return false;
            IntPtr monitor=MonitorFromWindow(window,2);
            var bounds=new DisplayBounds { Size=Marshal.SizeOf(typeof(DisplayBounds)) };
            if (monitor==IntPtr.Zero || !GetMonitorInfo(monitor,ref bounds)) return false;
            var limits=(WindowSizeLimits)Marshal.PtrToStructure(address,typeof(WindowSizeLimits));
            limits.MaxLeft=bounds.Work.Left-bounds.Monitor.Left;
            limits.MaxTop=bounds.Work.Top-bounds.Monitor.Top;
            limits.MaxWidth=bounds.Work.Right-bounds.Work.Left;
            limits.MaxHeight=bounds.Work.Bottom-bounds.Work.Top;
            if (limits.MaxWidth<=0 || limits.MaxHeight<=0) return false;
            var pixels=nativeSource.CompositionTarget.TransformToDevice;
            limits.MinTrackWidth=Math.Min(limits.MaxWidth,(int)Math.Ceiling(MinWidth*pixels.M11));
            limits.MinTrackHeight=Math.Min(limits.MaxHeight,(int)Math.Ceiling(MinHeight*pixels.M22));
            Marshal.StructureToPtr(limits,address,false);
            return true;
        }
        HwndSource nativeSource;
        void ApplyWindowEdges()
        {
            if (nativeSource==null) return;
            int corner=2;
            int dark=darkTheme?1:0;
            DwmSetWindowAttribute(nativeSource.Handle,33,ref corner,4);
            DwmSetWindowAttribute(nativeSource.Handle,20,ref dark,4);
        }
        void ConnectWindow()
        {
            nativeSource=(HwndSource)PresentationSource.FromVisual(this);
            if (nativeSource==null) return;
            nativeSource.AddHook(HandleWindowMessage);
            ApplyWindowEdges();
        }
        IntPtr HandleWindowMessage(IntPtr handle,int message,IntPtr wparam,IntPtr lparam,ref bool handled)
        {
            const int getMinMaxInfo=0x0024;
            if (message==0x0011) sessionEnding=true;
            if (message==0x0016) sessionEnding=wparam!=IntPtr.Zero;
            if (taskbarCreated!=0 && message==taskbarCreated) TaskbarRestored();
            if (message==NotificationCallback) {
                HandleNotificationCallback(wparam,lparam);
                handled=true;
                return IntPtr.Zero;
            }
            if (message==getMinMaxInfo) {
                handled=SetWorkArea(handle,lparam);
                return IntPtr.Zero;
            }
            if (message==0x001A || message==0x031A) {
                Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate {
                    if (closing) return;
                    UpdateShellMark();
                    if (themeMode==0 && darkTheme!=ReadWindowsTheme()) SelectTheme(0);
                }));
            }
            return IntPtr.Zero;
        }
        FrameworkElement TitleStrip()
        {
            var left=Row();
            foreach (string title in new [] { "文件","编辑","视图","帮助" }) {
                var button=Btn(Label(title,13,PhotoVisible?GlassSecondary:SideMuted,true),null,26,0,null,8);
                button.MinWidth=49;button.Padding=Inset(9,0);
                AutomationProperties.SetName(button,Translate(title));
                button.Click+=delegate { OpenAppMenu(button,title); };
                left.Children.Add(button);
            }
            var buttons=SystemButtons();
            var row=Pair(Space(left,5),buttons);
            row.Background=PhotoVisible?Frost(row,darkTheme?.68:.60):ChromeBrush(true);
            return DragRegion(row);
        }
        void OpenAppMenu(FrameworkElement button,string title)
        {
            var choices=Stack();
            Action<string,string,Action> append=delegate(string text,string icon,Action action) {
                choices.Children.Add(MenuLine(text,Icon(icon,16,Secondary,1.7),action));
            };
            Action<string,string,Action,Shortcut> commandLine=delegate(string text,string icon,Action action,Shortcut command) {
                choices.Children.Add(MenuLine(text,Icon(icon,16,Secondary,1.7),action,TextInk,ShortcutLabel(command)));
            };
            switch(title) {
                case "文件":
                    commandLine("新建对话","pen",delegate { if(showingPreferences) ReturnHome();NewSession(); },Shortcut.NewChat);
                    if (!showingPreferences) {
                        append("打开文件","file",PickWorkspaceFile);
                        append("文件浏览器","folder",ShowFileExplorer);
                        append("文件更改","branch",ShowFileReviews);
                    }
                    commandLine("设置","gear",Settings,Shortcut.Settings);
                    choices.Children.Add(Space(Rule(),7,4,7,4));
                    append("退出","close",ExitApplication);
                    break;
                case "编辑":
                    var editor=(UIElement)(Keyboard.FocusedElement as TextBoxBase) ?? lastTextArea.Target as UIElement;
                    if (editor==null || !editor.IsVisible || !editor.IsEnabled) editor=showingPreferences?settingQuery:input;
                    Action<string,string,RoutedCommand> edit=delegate(string label,string icon,RoutedCommand command) {
                        var item=MenuLine(label,Icon(icon,16,Secondary,1.7),delegate {
                            if (editor==null || !editor.IsVisible || !editor.IsEnabled) return;
                            editor.Focus();
                            if (command.CanExecute(null,editor)) command.Execute(null,editor);
                        });
                        item.IsEnabled=editor!=null && command.CanExecute(null,editor);
                        choices.Children.Add(item);
                    };
                    bool editable=editor is TextBoxBase?!((TextBoxBase)editor).IsReadOnly:codeView!=null && !codeView.IsReadOnly;
                    if (editable) edit("剪切","cut",ApplicationCommands.Cut);
                    edit("复制","copy",ApplicationCommands.Copy);
                    if (editable) edit("粘贴","paste",ApplicationCommands.Paste);
                    edit("全选","selectAll",ApplicationCommands.SelectAll);
                    break;
                case "视图":
                    if (showingPreferences) commandLine("返回应用","back",ReturnHome,Shortcut.Back);
                    else {
                        commandLine(showGraph?"隐藏标签页":"显示标签页","panelR",ToggleGraph,Shortcut.Graph);
                        commandLine(Narrow?"查看对话":SideHidden?"展开侧栏":"收起侧栏","panel",ToggleSidebar,Shortcut.Sidebar);
                    }
                    append("外观","sun",delegate { OpenPreferences("外观"); });
                    break;
                case "帮助":
                    append("键盘快捷键","keyboard",delegate { OpenPreferences("键盘快捷键"); });
                    append("关于 agentHub","info",AboutHub);
                    break;
            }
            choices.Measure(new Size(Double.PositiveInfinity,Double.PositiveInfinity));
            Pop(button,choices,Math.Max(185,choices.DesiredSize.Width+22));
        }
    }
}
