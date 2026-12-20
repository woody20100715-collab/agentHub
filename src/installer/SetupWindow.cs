using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using DrawingPath=System.Windows.Shapes.Path;
using IOPath=System.IO.Path;

[assembly: AssemblyTitle("agentHub Setup")]
[assembly: AssemblyCopyright("Copyright © 2026 woody20100715-collab. All rights reserved.")]
[assembly: AssemblyProduct("agentHub")]
[assembly: AssemblyDescription("agentHub Windows 安装程序")]
[assembly: AssemblyVersion(ReleaseVersion.Value)]
internal static class ReleaseVersion
{
    internal const string Value=AgentHubSetup.Release.Version+".0";
}

namespace AgentHubSetup
{
    internal sealed partial class SetupWindow:Window
    {
        enum Screen { Welcome,Confirm,Working,Completed,Failed }
        readonly Dictionary<string,string[]> words=new Dictionary<string,string[]>(StringComparer.Ordinal);
        readonly Grid window=new Grid { Width=820,Height=500 };
        readonly Grid pages=new Grid { Width=460,Height=500,HorizontalAlignment=HorizontalAlignment.Right };
        readonly Grid languageLayer=new Grid { Visibility=Visibility.Collapsed };
        readonly bool dark;
        readonly ImageSource artwork;
        Installation installation;
        int language;
        Screen page;
        string path;
        bool desktop;
        Button primary,languageButton;
        string warning="";
        string progressPhase="Preparing";
        string problem="";
        int percent;
        bool stopping,restart;
        SetupJob job;
        PackageEngine worker;
        TextBlock phaseText,percentText;
        Border meter;

        [STAThread]
        static void Main()
        {
            bool first;
            using (var instance=new Mutex(true,@"Local\"+Release.Name+".Installer",out first)) {
                if (!first) return;
                try {
                    var application=new Application();
                    var setup=new SetupWindow(WindowsDark(),-1);
                    application.Run(setup);
                } catch (Exception error) {
                    MessageBox.Show(error.Message,"agentHub",MessageBoxButton.OK,MessageBoxImage.Error);
                } finally { instance.ReleaseMutex(); }
            }
        }
        static bool WindowsDark()
        {
            try {
                var setting=Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1);
                return Convert.ToInt32(setting,CultureInfo.InvariantCulture)==0;
            } catch (Exception) { return false; }
        }
        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        static extern ushort GetUserDefaultUILanguage();
        static int DefaultLanguage()
        {
            var culture=CultureInfo.GetCultureInfo((int)GetUserDefaultUILanguage());
            switch (culture.TwoLetterISOLanguageName) {
                case "en":return 1;
                case "ja":return 2;
                case "ko":return 3;
                case "zh":return new[]{"zh-TW","zh-HK","zh-MO","zh-Hant"}.Contains(culture.Name)?4:0;
                default:return 0;
            }
        }
        static Stream Resource(string name) { return typeof(SetupWindow).Assembly.GetManifestResourceStream(name); }
        void StartText()
        {
            using(var reader=new StreamReader(Resource("Text"),Encoding.UTF8)) {
                while (!reader.EndOfStream) {
                    var columns=reader.ReadLine().Split('\t');
                    if (columns.Length!=6) throw new InvalidDataException("Text.tsv");
                    words.Add(columns[0],columns.Skip(1).ToArray());
                }
            }
        }
        string T(string key) { return words.ContainsKey(key)?words[key][language]:key; }
        static SolidColorBrush Solid(string value)
        {
            var color=new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));color.Freeze();return color;
        }
        SolidColorBrush Tone(string name) { return (SolidColorBrush)Resources[name]; }
        Brush Fill(string light,string night) { return Solid(dark?night:light); }

        internal SetupWindow(bool night,int locale)
        {
            dark=night;language=locale<0?DefaultLanguage():locale;
            StartText();
            installation=Installation.Read();
            path=installation.DirectoryPath;
            desktop=installation.Desktop;
            using (var skin=Resource("Skin")) Resources=(ResourceDictionary)XamlReader.Load(skin);
            Resources["Ink"]=Fill("#1B1C1E","#F1F1F1");
            Resources["Sub"]=Fill("#55585E","#BDBFC3");
            Resources["Hint"]=Fill("#727479","#999CA1");
            Resources["Contrast"]=Fill("#FFFFFF","#17181A");
            Resources["Stroke"]=Fill("#CBCCD0","#505257");
            Resources["Line"]=Fill("#DDDEE1","#36383D");
            Resources["Hover"]=Fill("#0D000000","#12FFFFFF");
            Resources["Focus"]=Fill("#5578A4","#A6BDD5");
            Resources["Card"]=Fill("#FFFFFF","#202124");
            Resources["Surface"]=Fill("#FAFAFB","#17181A");
            Resources["Problem"]=Fill("#AA3932","#FEAAA3");
            Title="agentHub";
            WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.CanMinimize;
            AllowsTransparency=true;Background=Brushes.Transparent;
            WindowStartupLocation=WindowStartupLocation.CenterScreen;
            UseLayoutRounding=true;SnapsToDevicePixels=true;
            TextOptions.SetTextFormattingMode(this,TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(this,TextRenderingMode.Grayscale);
            double ratio=Math.Min(1,Math.Min(SystemParameters.WorkArea.Width/864,SystemParameters.WorkArea.Height/544));
            Width=Math.Floor(864*ratio);Height=Math.Floor(544*ratio);
            using (var source=Resource("Artwork")) {
                var picture=new BitmapImage();
                picture.BeginInit();picture.CacheOption=BitmapCacheOption.OnLoad;
                picture.StreamSource=source;picture.EndInit();picture.Freeze();artwork=picture;
            }
            using (var file=Resource("Icon")) {
                var icons=new IconBitmapDecoder(file,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                Icon=icons.Frames.OrderByDescending(item=>item.PixelWidth).First();
            }
            var root=new Grid { Width=864,Height=544 };
            var shade=new Border { Width=820,Height=500,CornerRadius=new CornerRadius(21),Background=Tone("Surface"),
                Effect=new DropShadowEffect { ShadowDepth=4,Color=Colors.Black,Opacity=.35,BlurRadius=20,Direction=270 } };
            root.Children.Add(shade);
            window.Clip=new RectangleGeometry(new Rect(0,0,820,500),21,21);
            window.Background=Tone("Surface");
            root.Children.Add(window);
            var scene=new Grid {Width=360,Height=500,HorizontalAlignment=HorizontalAlignment.Left,Background=new ImageBrush(artwork) { Stretch=Stretch.UniformToFill }};
            RenderOptions.SetBitmapScalingMode(scene,BitmapScalingMode.HighQuality);
            window.Children.Add(scene);
            var release=Text("Windows x64    ·    v"+Release.Version,12,brush:Solid("#ABAFB9"));
            release.HorizontalAlignment=HorizontalAlignment.Center;
            release.VerticalAlignment=VerticalAlignment.Bottom;
            release.Margin=new Thickness(0,0,0,29);
            scene.Children.Add(release);
            if (SystemParameters.ClientAreaAnimation) {
                Star(scene,74,176,2.8,0);
                Star(scene,312,291,3.6,.6);
                Star(scene,222,75,4.1,1.8);
                Star(scene,125,418,3.4,1.2);
            }
            window.Children.Add(pages);
            window.Children.Add(languageLayer);
            window.Children.Add(new Border { BorderBrush=Fill("#21000000","#2EFFFFFF"),CornerRadius=new CornerRadius(21),BorderThickness=new Thickness(1),IsHitTestVisible=false });
            Content=new Viewbox { Stretch=Stretch.Uniform,Child=root };
            MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs args) {
                if (args.LeftButton==MouseButtonState.Pressed && !args.Handled && languageLayer.Visibility!=Visibility.Visible) DragMove();
            };
            PreviewKeyDown+=HandleKeys;
            Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs args) {
                if (worker!=null) { args.Cancel=true;StopSetup(); }
            };
            RenderPage();
        }

        static void Star(Grid owner,double left,double top,double period,double offset)
        {
            var sparkle=new Border { Width=23,Height=23,CornerRadius=new CornerRadius(12),
                HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,
                Margin=new Thickness(left-11.5,top-11.5,0,0),Opacity=.04,IsHitTestVisible=false,
                Background=new RadialGradientBrush(Color.FromArgb(165,255,254,251),Color.FromArgb(0,226,237,255)) };
            sparkle.BeginAnimation(OpacityProperty,new DoubleAnimation(.04,.67,TimeSpan.FromSeconds(period/2)) {
                BeginTime=TimeSpan.FromSeconds(offset),AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever,
                EasingFunction=new SineEase { EasingMode=EasingMode.EaseInOut } });
            owner.Children.Add(sparkle);
        }
        static T Place<T>(Grid parent,T child,double left,double top,double width=Double.NaN,double height=Double.NaN) where T:FrameworkElement
        {
            child.Margin=new Thickness(left,top,0,0);
            child.HorizontalAlignment=HorizontalAlignment.Left;
            child.VerticalAlignment=VerticalAlignment.Top;
            child.Width=width;child.Height=height;
            parent.Children.Add(child);
            return child;
        }
        TextBlock Text(string value,double size=14,string tone="Ink",bool bold=false,Brush brush=null)
        {
            return new TextBlock { Text=value,FontSize=size,Foreground=brush??Tone(tone),
                VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,
                FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal };
        }
        static StackPanel Row(params UIElement[] children)
        {
            var row=new StackPanel { Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center };
            foreach (var child in children) row.Children.Add(child);
            return row;
        }
        static FrameworkElement Space(FrameworkElement item,double left)
        {
            item.Margin=new Thickness(left,0,0,0);return item;
        }
        FrameworkElement Symbol(string name,double size=17,string tone="Sub")
        {
            string data;
            switch(name) {
                case "globe": data="M21 12A9 9 0 1 1 3 12A9 9 0 1 1 21 12 M3 12H21 M12 3C6.7 7.6 6.7 16.4 12 21C17.3 16.4 17.3 7.6 12 3";break;
                case "down": data="M6 9L12 15L18 9";break;
                case "close": data="M5.5 5.5L18.5 18.5M18.5 5.5L5.5 18.5";break;
                case "minus": data="M4 12H20";break;
                case "folder": data="M2.5 7Q2.5 4 5.5 4H10L12.7 7H18.6Q21.5 7 21.5 10V17Q21.5 20 18.6 20H5.5Q2.5 20 2.5 17Z M2.5 10.5H21.5";break;
                case "more": data="M5 12H5.1 M12 12H12.1 M19 12H19.1";break;
                case "arrow": data="M4 12H20 M14 6L20 12L14 18";break;
                case "check": data="M4.5 12L9.5 17L19.5 6.8";break;
                case "alert": data="M12 5V13 M12 18V18.5";break;
                default: data="M14 4H20V10 M20 4L11 13 M10 5H6Q4 5 4 7V18Q4 20 6 20H17Q19 20 19 18V14";break;
            }
            var canvas=new Canvas { Width=24,Height=24 };
            canvas.Children.Add(new DrawingPath { Data=Geometry.Parse(data),Stroke=Tone(tone),StrokeThickness=name=="more"?3.1:1.65,
                StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round });
            return new Viewbox { Width=size,Height=size,Child=canvas,VerticalAlignment=VerticalAlignment.Center };
        }
        Button ControlButton(string name,UIElement content,Action click,double radius=9)
        {
            var button=new Button { Tag=new CornerRadius(radius),Content=content };
            button.Click+=delegate { click(); };
            AutomationProperties.SetName(button,name);
            return button;
        }
        void DrawChrome()
        {
            var globe=Row(Symbol("globe",16),Space(Text(T("Language"),12.5,"Sub"),6),Space(Symbol("down",13),6));
            languageButton=ControlButton(T("Language"),globe,ToggleLanguages);
            Place(pages,languageButton,252,12,114,31);
            var minimize=ControlButton(T("Minimize"),Symbol("minus",17),delegate { WindowState=WindowState.Minimized; });
            var close=ControlButton(T("Exit"),Symbol("close",17),Close);
            minimize.ToolTip=T("Minimize");close.ToolTip=T("Exit");
            Place(pages,minimize,376,12,34,31);Place(pages,close,413,12,34,31);
        }
        void HideLanguages()
        {
            languageLayer.Children.Clear();
            languageLayer.Visibility=Visibility.Collapsed;
            pages.IsEnabled=true;
        }
        void ToggleLanguages()
        {
            if (languageLayer.Visibility==Visibility.Visible) { HideLanguages();return; }
            languageLayer.Visibility=Visibility.Visible;
            var cover=new Border { Background=Brushes.Transparent };
            cover.MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs args) { args.Handled=true;HideLanguages();languageButton.Focus(); };
            languageLayer.Children.Add(cover);
            pages.IsEnabled=false;
            var choices=new StackPanel();
            var frame=new Border { Child=choices,Background=Tone("Card"),BorderBrush=Tone("Line"),BorderThickness=new Thickness(1),
                Padding=new Thickness(5),CornerRadius=new CornerRadius(13),
                Effect=new DropShadowEffect { ShadowDepth=3,BlurRadius=16,Opacity=.25,Direction=270 } };
            Place(languageLayer,frame,557,48,167);
            KeyboardNavigation.SetTabNavigation(frame,KeyboardNavigationMode.Cycle);
            for (int index=0;index<5;index++) {
                int selected=index;
                string label=words["Language"][index];
                var inside=new Grid { Margin=new Thickness(10,0,10,0) };
                var text=Text(label,13.5);
                text.HorizontalAlignment=HorizontalAlignment.Left;inside.Children.Add(text);
                if (selected==language) {
                    var mark=Symbol("check",16,"Ink");mark.HorizontalAlignment=HorizontalAlignment.Right;inside.Children.Add(mark);
                }
                var button=ControlButton(label,inside,delegate { language=selected;HideLanguages();RenderPage(); });
                button.HorizontalContentAlignment=HorizontalAlignment.Stretch;button.Height=34;
                choices.Children.Add(button);
                if (selected==language) button.Focus();
            }
        }
        void HandleKeys(object sender,KeyEventArgs args)
        {
            if (args.Key==Key.Escape) {
                if (languageLayer.Visibility==Visibility.Visible) { HideLanguages();languageButton.Focus(); }
                else if (page==Screen.Confirm || page==Screen.Failed) Welcome();
                else if (worker!=null) StopSetup();
                else Close();
                args.Handled=true;
            }
        }
        void RenderPage()
        {
            HideLanguages();
            pages.Children.Clear();primary=null;
            FontFamily=new FontFamily("Segoe UI, "+(language==2?"Yu Gothic UI":language==3?"Malgun Gothic":language==4?"Microsoft JhengHei UI":"Microsoft YaHei UI")+", Microsoft YaHei UI, Malgun Gothic, Meiryo");
            DrawChrome();
            switch(page) {
                case Screen.Welcome:DrawWelcome();break;
                case Screen.Confirm:DrawRemoval();break;
                case Screen.Working:DrawProgress();break;
                case Screen.Completed:DrawFinish();break;
                case Screen.Failed:DrawFailure();break;
            }
            if (primary!=null) primary.IsDefault=true;
        }
    }
}
