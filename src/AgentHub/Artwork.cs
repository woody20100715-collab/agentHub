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
        static readonly Dictionary<string, string> Outlines = new Dictionary<string, string> {
            {"plus","M12 5V19 M5 12H19"},
            {"back","M20 12H4 M11 5L4 12L11 19"},
            {"sun","M17 12A5 5 0 1 1 7 12A5 5 0 1 1 17 12ZM12 1V3 M12 21V23 M1 12H3 M21 12H23 M4 4L5.5 5.5 M18.5 18.5L20 20 M4 20L5.5 18.5 M18.5 5.5L20 4"},
            {"moon","M20.7 14A9.1 9.1 0 1 1 10 3.2A7.5 7.5 0 0 0 20.7 14Z"},
            {"screen","M5 3H19Q22 3 22 6V14Q22 17 19 17H5Q2 17 2 14V6Q2 3 5 3Z M12 17V21 M8 21H16"},
            {"bell","M5 10C5 1 19 1 19 10V12L21 16Q21 17 19.5 17H4.5Q3 17 3 16L5 12Z M9.5 20Q12 23 14.5 20"},
            {"mic","M8 6A4 4 0 0 1 16 6V12A4 4 0 0 1 8 12Z M5 11V12A7 7 0 0 0 19 12V11 M12 19V22"},
            {"sliders","M3 7H6M12 7H21 M9 4A3 3 0 1 1 9 10A3 3 0 1 1 9 4ZM3 17H12M18 17H21 M15 14A3 3 0 1 1 15 20A3 3 0 1 1 15 14Z"},
            {"compass","M22 12A10 10 0 1 1 2 12A10 10 0 1 1 22 12Z M16 8L13.7 13.7L8 16L10.3 10.3Z"},
            {"keyboard","M4 5H20Q22 5 22 7V17Q22 19 20 19H4Q2 19 2 17V7Q2 5 4 5Z M6 9H6.1 M10 9H10.1 M14 9H14.1 M18 9H18.1 M6 12H6.1 M10 12H10.1 M14 12H14.1 M18 12H18.1 M8 15H16"},
            {"inbox","M12 2V15M7 10L12 15L17 10 M3 15V18Q3 21 6 21H18Q21 21 21 18V15"},
            {"outbox","M12 15V2 M7 7L12 2L17 7 M3 15V18Q3 21 6 21H18Q21 21 21 18V15"},
            {"transfer","M7 3V20 M2.5 15.5L7 20L11.5 15.5 M17 21V4 M12.5 8.5L17 4L21.5 8.5"},
            {"archive","M4 9V19Q4 21 6 21H18Q20 21 20 19V9 M3 4H21V9H3Z M10 13H14"},
            {"folder","M2 7Q2 4 5 4H10L13 7H19Q22 7 22 10V17Q22 20 19 20H5Q2 20 2 17Z M2 11H22"},
            {"plug","M8 3V8M16 3V8M5 8H19V11A7 7 0 0 1 5 11Z M12 18V22"},
            {"layout","M3 3H10V10H3Z M14 3H21V10H14Z M14 14H21V21H14Z M3 14H10V21H3Z"},
            {"minus","M5 12H19"},
            {"up","M12 19V5 M5 12L12 5L19 12"},
            {"forward","M4 12H20 M13 5L20 12L13 19"},
            {"down","M6 9L12 15L18 9"},
            {"next","M9 6L15 12L9 18"},
            {"left","M15 6L9 12L15 18"},
            {"close","M6 6L18 18 M6 18L18 6"},
            {"minimize","M4.5 12H19.5"},
            {"maximize","M5.5 4.5H18.5Q19.5 4.5 19.5 5.5V18.5Q19.5 19.5 18.5 19.5H5.5Q4.5 19.5 4.5 18.5V5.5Q4.5 4.5 5.5 4.5Z"},
            {"restore","M5 8H15Q16 8 16 9V19Q16 20 15 20H5Q4 20 4 19V9Q4 8 5 8Z M8 8V5Q8 4 9 4H19Q20 4 20 5V15Q20 16 19 16H16"},
            {"panel","M5 4H19Q21 4 21 6V18Q21 20 19 20H5Q3 20 3 18V6Q3 4 5 4Z M9 4V20"},
            {"panelR","M5 4H19Q21 4 21 6V18Q21 20 19 20H5Q3 20 3 18V6Q3 4 5 4Z M15 4V20"},
            {"pin","M9 3H15 M10 3L9 10L6 13V15H18V13L15 10L14 3 M12 15V21"},
            {"diff","M6 3H18Q20 3 20 5V19Q20 21 18 21H6Q4 21 4 19V5Q4 3 6 3Z M9 9H15 M12 6V12 M9 16H15"},
            {"open","M14 4H20V10 M20 4L11 13 M10 5H6Q4 5 4 7V18Q4 20 6 20H17Q19 20 19 18V14"},
            {"save","M5 3H16L21 8V19Q21 21 19 21H5Q3 21 3 19V5Q3 3 5 3Z M7 3V9H16V3 M7 21V14H17V21"},
            {"prevEdit","M6 15L12 9L18 15"},
            {"pen","M13 4H6Q3.5 4 3.5 6.5V18Q3.5 20.5 6 20.5H17.5Q20 20.5 20 18V11 M10 11.5L18.5 3Q20 1.5 21.5 3Q23 4.5 21.5 6L13 14.5L9 15.5Z"},
            {"search","M18 10.5A7.5 7.5 0 1 1 3 10.5A7.5 7.5 0 1 1 18 10.5 M16 16L21 21"},
            {"history","M3.5 9A9 9 0 1 1 3.8 16 M3 4V9H8 M12 7V12L15.6 14.2"},
            {"chat","M8 20L4 21L5 16.8C.5 10.5 4.6 3 12.2 3C17.4 3 21.3 6.6 21.3 11.6C21.3 17.5 15.6 22.2 8 20Z"},
            {"more","M5 12h.1 M12 12h.1 M19 12h.1"},
            {"gear","M9.3 4.1L10.2 2H13.8L14.7 4.1L17.1 5.5L19.3 5.3L21 8.4L19.7 10.3V13.7L21 15.6L19.3 18.7L17.1 18.5L14.7 19.9L13.8 22H10.2L9.3 19.9L6.9 18.5L4.7 18.7L3 15.6L4.3 13.7V10.3L3 8.4L4.7 5.3L6.9 5.5Z M15.3 12A3.3 3.3 0 1 1 8.7 12A3.3 3.3 0 1 1 15.3 12Z"},
            {"clients","M5 3H9Q10 3 10 4V9Q10 10 9 10H4Q3 10 3 9V4Q3 3 5 3Z M15 3H20Q21 3 21 4V9Q21 10 20 10H15Q14 10 14 9V4Q14 3 15 3Z M4 14H9Q10 14 10 15V20Q10 21 9 21H4Q3 21 3 20V15Q3 14 4 14Z M17.5 14V21 M14 17.5H21"},
            {"graph","M12 2A3 3 0 1 1 12 8A3 3 0 1 1 12 2Z M5 15A3 3 0 1 1 5 21A3 3 0 1 1 5 15Z M19 15A3 3 0 1 1 19 21A3 3 0 1 1 19 15Z M12 8V11 M5 15V13Q5 11 7 11H17Q19 11 19 13V15"},
            {"branch","M6 8V16 M9 6C18 6 18 10 18 16 M6 2A3 3 0 1 1 6 8A3 3 0 1 1 6 2Z M6 16A3 3 0 1 1 6 22A3 3 0 1 1 6 16Z M18 16A3 3 0 1 1 18 22A3 3 0 1 1 18 16Z"},
            {"spark","M10 3C11.3 9.5 12 10.1 18 11.7C12 13.2 11.5 14.1 10 21C8.5 14.2 8 13 2 11.7C8 10.2 8.7 9.4 10 3Z M19 2V8 M16 5H22"},
            {"bulb","M9 17C9 14 5 13 5 9A7 7 0 0 1 19 9C19 13 15 14 15 17Z M10 21H14 M12 17V12L10 10M12 12L14 10"},
            {"bolt","M14 2L4 14H11L10 22L20 10H13Z"},
            {"shield","M12 2L20 5.5V11Q20 18 12 22Q4 18 4 11V5.5Z M8.5 11.5L11 14L15.5 9.3"},
            {"check","M5 12L10 17L19 7.5"},
            {"progress","M21 12A9 9 0 1 1 12 3"},
            {"clock","M21 12A9 9 0 1 1 3 12A9 9 0 1 1 21 12Z M12 7V12L15 14"},
            {"fit","M3.5 9V5Q3.5 3.5 5 3.5H9 M15 3.5H19Q20.5 3.5 20.5 5V9 M20.5 15V19Q20.5 20.5 19 20.5H15 M9 20.5H5Q3.5 20.5 3.5 19V15"},
            {"at","M16.2 12A4.2 4.2 0 1 1 7.8 12A4.2 4.2 0 1 1 16.2 12Z M16.2 8V14Q16.4 18.3 20 15.8Q21.4 14.6 21.4 11.8A9.4 9.4 0 1 0 16.5 20.2"},
            {"file","M6 2H14L20 8V20Q20 22 18 22H6Q4 22 4 20V4Q4 2 6 2Z M14 2V8H20 M8 12H16 M8 16H14"},
            {"photo","M6 3H18Q21 3 21 6V18Q21 21 18 21H6Q3 21 3 18V6Q3 3 6 3Z M3 17L8 12L12 16L16.5 11L21 15.5 M15 7.5A1.5 1.5 0 1 1 12 7.5A1.5 1.5 0 1 1 15 7.5Z"},
            {"list","M9 6H20M9 12H20M9 18H20M3 5.5L4 6.5L6 4.5M3 11.5L4 12.5L6 10.5M3 17.5L4 18.5L6 16.5"},
            {"copy","M9 8H19Q21 8 21 10V19Q21 21 19 21H10Q8 21 8 19V10Q8 8 10 8Z M4 16Q3 16 3 14V5Q3 3 5 3H14Q16 3 16 5"},
            {"selectAll","M3 6V5Q3 3 5 3H6 M10 3H14 M18 3H19Q21 3 21 5V6 M21 10V14 M21 18V19Q21 21 19 21H18 M14 21H10 M6 21H5Q3 21 3 19V18 M3 14V10 M8 8H16V16H8Z"},
            {"cut","M9 6.5A3.25 3.25 0 1 1 2.5 6.5A3.25 3.25 0 1 1 9 6.5Z M9 17.5A3.25 3.25 0 1 1 2.5 17.5A3.25 3.25 0 1 1 9 17.5Z M8.3 8.5L21 20 M8.3 15.5L21 4"},
            {"paste","M8 5H6Q4 5 4 7V19Q4 21 6 21H18Q20 21 20 19V7Q20 5 18 5H16 M9 3H15Q16 3 16 4V6Q16 7 15 7H9Q8 7 8 6V4Q8 3 9 3Z M8 12H16 M8 16H13"},
            {"trash","M3 6H21 M9 6V4Q9 3 10 3H14Q15 3 15 4V6 M5 6L6.5 20Q6.5 21 8.5 21H15.5Q17.5 21 17.5 20L19 6 M10 10V17 M14 10V17"},
            {"reload","M20 10A8.5 8.5 0 1 0 20 15 M20 4V10H14"},
            {"cube","M12 2L21 7V17L12 22L3 17V7Z M3 7L12 12L21 7 M12 12V22"},
            {"info","M21 12A9 9 0 1 1 3 12A9 9 0 1 1 21 12Z M12 11V16 M12 7.5V8"},
            {"swap","M3 8H20L16 4M21 16H4L8 20"},
            {"paperclip","M20.3 10.7L11.6 19.4A5.7 5.7 0 0 1 3.5 11.3L12.3 2.7A3.9 3.9 0 0 1 17.8 8.2L9.3 16.6A2 2 0 0 1 6.5 13.8L14.2 6.1"},
            {"code","M7 6L1 12L7 18M17 6L23 12L17 18M14 4L10 20"}
        };

        static Path Stroke(string geometry, Brush color, double width)
        {
            return new Path { Data = Geometry.Parse(geometry), Stroke = color, StrokeThickness = width,
                StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        }

        static Path Shape(string geometry, Brush fill)
        {
            return new Path { Data = Geometry.Parse(geometry), Fill = fill };
        }

        static Viewbox Vector(Canvas canvas, double size)
        {
            return new Viewbox { Width = size, Height = size, Child = canvas, VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center, IsHitTestVisible = false, SnapsToDevicePixels = false, UseLayoutRounding = false };
        }

        new static Viewbox Icon(string name, double size = 18, string color = Secondary, double weight = 1.8)
        {
            var canvas = new Canvas { Width = 24, Height = 24 };
            canvas.Children.Add(Stroke(Outlines[name], Paint(color), name == "more" ? 3.45 : weight));
            return Vector(canvas, size);
        }

        const string HubLines="M39 192L85.8 66C89.8 55 104.2 55 108.2 66L155 192M94 149H206M206 65V192";
        const double HubLineWidth=30,HubFrame=224;
        static readonly Geometry HubMark=BuildHubMark();
        static Geometry BuildHubMark()
        {
            var pen=new Pen(Brushes.White,HubLineWidth) {
                StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round
            };
            var mark=Geometry.Parse(HubLines).GetWidenedPathGeometry(pen,.005,ToleranceType.Absolute);
            var bounds=mark.Bounds;
            mark.Transform=new TranslateTransform((HubFrame-bounds.Width)/2-bounds.X,(HubFrame-bounds.Height)/2-bounds.Y);
            mark.Freeze();
            return mark;
        }
        static DrawingImage ShellMark(bool dark)
        {
            var group=new DrawingGroup();
            using (var drawing=group.Open()) {
                drawing.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,HubFrame,HubFrame));
                drawing.DrawGeometry(dark?Brushes.White:Brushes.Black,null,HubMark);
            }
            var image=new DrawingImage(group);
            image.Freeze();
            return image;
        }
        bool? shellDark;
        void UpdateShellMark()
        {
            bool dark=ReadWindowsTheme("SystemUsesLightTheme");
            if (dark==shellDark) return;
            base.Icon=ShellMark(dark);
            shellDark=dark;
            if (trayActive) EnsureTrayIcon();
        }
        static FrameworkElement Logo(string id, double size)
        {
            var canvas = new Canvas { Width = 48, Height = 48 };
            switch (id)
            {
                case "hub":
                    canvas.Width=canvas.Height=HubFrame;
                    canvas.Children.Add(new Path { Data=HubMark,Fill=Paint(TextInk) });
                    break;
                case "codex":
                    canvas.Children.Add(Shape("M16 2H32Q46 2 46 16V32Q46 46 32 46H16Q2 46 2 32V16Q2 2 16 2Z",Paint(TextInk)));
                    canvas.Children.Add(Shape("M24 7C34 7 41 14 41 23.5C41 33.2 34 40 24 40C20.6 40 18.7 39.6 16.4 38.5L9 40.3L10.9 33.6Q7 29.2 7 23.5C7 14 14.3 7 24 7Z",Paint(OnAccent)));
                    canvas.Children.Add(Stroke("M15.4 18.8L21.1 24L15.4 29.2M24.6 29.1H32.3",Paint(TextInk),3.1));
                    break;
                case "dsh":
                    canvas.Children.Add(Shape("M2 17C6 12 10.8 10.5 15.6 12.5C20.2 14.4 24 20.2 29.3 22.2C32.9 23.4 36.1 23.4 38 20.4C34.1 18.1 32.3 13.8 34 10.1Q38.9 10.8 41.6 15.1Q43.5 10.9 47.6 10.8C47.3 16.6 46.9 21 42.5 23.2C40.9 33.2 33.6 40.3 23.8 40.3C10.1 40.3 2.4 28 1.2 21.8C.9 20.1 1 18.4 2 17Z", Paint(TextInk)));
                    canvas.Children.Add(Shape("M4 18C10 12.3 16 17 19.5 21.8C21.5 24.4 23.5 27.6 29.1 30.4C23.9 32.7 19.8 30.7 15.8 27.2C12.5 24.4 10 20.1 4 18Z M10.5 27.5A1.65 1.65 0 1 1 13.8 27.5A1.65 1.65 0 1 1 10.5 27.5Z",Paint(OnAccent)));
                    canvas.Children.Add(Shape("M14.3 18L17 12.7L17.5 19Z",Paint(TextInk)));
                    break;
                case "anti":
                    canvas.Children.Add(Shape("M1.3 36.1C9.7 33.9 12.1 27 15.7 16.8C18.5 9.1 20.2 5.7 24 5.7C28.5 5.7 30 10.3 33 18.3C36.1 26.9 38.5 34 46.7 36.1L46.7 41.4C33.9 40.9 29.4 33.9 25.4 24.6C24.7 23 23.3 23 22.6 24.6C18.6 33.9 14.1 40.9 1.3 41.4Z",Paint(TextInk)));
                    break;
                case "sheet":
                    canvas.Children.Add(Shape("M13 3H31L42 14V41Q42 45 38 45H13Q9 45 9 41V7Q9 3 13 3Z",Paint(Secondary)));
                    canvas.Children.Add(Shape("M31 3V11Q31 14 34 14H42Z",Paint(OnAccent)));
                    canvas.Children.Add(Stroke("M29 21H36M29 27H36M29 33H36",Paint(OnAccent),2.3));
                    canvas.Children.Add(Shape("M6 15H24Q27 15 27 18V36Q27 39 24 39H6Q3 39 3 36V18Q3 15 6 15Z",Paint(TextInk)));
                    canvas.Children.Add(Stroke("M10.7 21.3L19.4 32.7M10.7 32.7L19.4 21.3",Paint(OnAccent),3.2));
                    break;
                default:
                    var clientLogo=ClientSymbol(id,size);
                    if (clientLogo!=null) return clientLogo;
                    var tile = Box(id == "zcode" ? TextInk : SelectedFill, size * .27);
                    tile.Width = tile.Height = size;
                    tile.VerticalAlignment = VerticalAlignment.Center;
                    var mark = Label(id == "zcode" ? "Z" : (String.IsNullOrEmpty(id) ? "A" : StringInfo.GetNextTextElement(id).ToUpperInvariant()), size * .52, id == "zcode" ? OnAccent : Accent, true);
                    mark.HorizontalAlignment = HorizontalAlignment.Center;
                    tile.Child = mark;
                    return tile;
            }
            return Vector(canvas, size);
        }
    }
}
