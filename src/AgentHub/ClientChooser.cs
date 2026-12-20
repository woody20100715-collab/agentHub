using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace AgentHub
{
    internal partial class Desk
    {
        Grid typeChooser;
        void CloseTypeChooser()
        {
            if (typeChooser==null) return;
            modalLayer.Children.Remove(typeChooser);
            typeChooser=null;
            if (modalLayer.Children.Count>1) modalLayer.Children[1].IsEnabled=true;
        }
        void ChooseClientType(string kind,Action<ClientType> select)
        {
            CloseTypeChooser();
            var query=new TextBox { MaxLength=72 };
            var list=Stack();
            var count=Label("",12.5,Muted);
            var heading=Pair(Label("选择客户端类型",18,TextInk,true),Row(count,Space(ActionIcon("close","关闭类型选择",CloseTypeChooser,29,18),11)));
            var search=Field(query,"搜索名称或命令","search");
            var scroll=Scroll(list);
            scroll.Height=Math.Max(142,Math.Min(332,WindowHeight-215));
            var content=Stack(heading,Space(search,0,13,0,15),scroll);
            var card=CenterOf(Box(Raised,23,BorderLine,content));
            card.Width=Math.Min(713,WindowWidth-48);
            card.VerticalAlignment=VerticalAlignment.Center;
            card.Padding=Gap(21,17,21,16);
            card.Effect=Shade(25,.17,6);
            var backdrop=Box("#87000000");
            backdrop.MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs args) { args.Handled=true;CloseTypeChooser(); };
            if (modalLayer.Children.Count>1) modalLayer.Children[1].IsEnabled=false;
            typeChooser=Overlay(backdrop,card);
            modalLayer.Children.Add(typeChooser);
            KeyboardNavigation.SetTabNavigation(typeChooser,KeyboardNavigationMode.Cycle);
            Action<ClientType> finish=delegate(ClientType type) {
                CloseTypeChooser();select(type);
            };
            ClientType first=null;
            Action refresh=delegate {
                list.Children.Clear();
                var entries=Catalog.Where(item=>item.Matches(query.Text.Trim())).ToArray();
                first=entries.FirstOrDefault();
                count.Text=Message("{0} 种接口",entries.Length);
                int rows=(entries.Length+2)/3;
                for (int row=0;row<rows;row++) {
                    var cells=Columns(-1,-1,-1);
                    for (int column=0;column<3;column++) {
                        int position=column*rows+row;
                        if (position>=entries.Length) continue;
                        var entry=entries[position];
                        bool selected=entry.Key==kind;
                        var caption=Prefix(Space(Logo(entry.Key,21),0,0,9),Label(entry.Name,13,selected?TextInk:Secondary,selected));
                        UIElement face=selected?(UIElement)Pair(caption,Icon("check",14,TextInk,2.2)):caption;
                        var pick=Btn(face,delegate { finish(entry); },41,0,selected?SelectedFill:null,11,selected?HoverLine:null);
                        pick.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                        pick.Padding=Inset(10,0);
                        AutomationProperties.SetName(pick,Message("使用 {0} 接口",entry.Name));
                        AutomationProperties.SetItemStatus(pick,Translate(selected?"已选中":"未选中"));
                        pick.ToolTip=Translate(entry.Guide);
                        Put(cells,Space(pick,3,1,3,3),column);
                    }
                    list.Children.Add(cells);
                }
                if (first==null) list.Children.Add(Space(CenterOf(Label("没有匹配的客户端",14,Muted)),0,46));
                scroll.ScrollToTop();
            };
            query.TextChanged+=delegate { refresh(); };
            query.KeyDown+=delegate(object sender,KeyEventArgs args) {
                if (args.Key==Key.Enter && first!=null) { args.Handled=true;finish(first); }
            };
            refresh();query.Focus();
        }

        static FrameworkElement ClientSymbol(string kind,double size)
        {
            var canvas=new Canvas { Width=48,Height=48 };
            var light=Paint(TextInk);
            var ground=Paint(Raised);
            switch (kind) {
                case "claude":
                case "claude-desktop":
                    for (int index=0;index<13;index++) {
                        var ray=Stroke(index%3==1?"M24 24 L23 7":"M24 24 L25 3",Paint("#E18155"),index%2==0?4.5:3.6);
                        ray.RenderTransform=new System.Windows.Media.RotateTransform(index*360.0/13,24,24);
                        canvas.Children.Add(ray);
                    }
                    if (kind=="claude-desktop") {
                        canvas.Children.Add(Shape("M20 23H48V44H20Z",ground));
                        canvas.Children.Add(Stroke("M24 26H45V39H24Z M34 39V43 M29 44H39",light,2.7));
                    }
                    break;
                case "gemini":
                    string star="M24 1 Q26 20 47 24 Q27 27 24 47 Q20 27 1 24 Q21 20 24 1Z";
                    var sheen=new System.Windows.Media.LinearGradientBrush { StartPoint=new Point(0,.25),EndPoint=new Point(1,.78) };
                    sheen.GradientStops.Add(new System.Windows.Media.GradientStop(Col("#EA6154"),.1));
                    sheen.GradientStops.Add(new System.Windows.Media.GradientStop(Col("#FBC83C"),.29));
                    sheen.GradientStops.Add(new System.Windows.Media.GradientStop(Col("#30B277"),.48));
                    sheen.GradientStops.Add(new System.Windows.Media.GradientStop(Col("#4087F7"),.73));
                    canvas.Children.Add(Shape(star,sheen));break;
                case "grok":
                    canvas.Children.Add(Stroke("M15 38 A17 17 0 0 1 35 10 M41 17 A17 17 0 0 1 21 41",light,4));
                    canvas.Children.Add(Shape("M2 46 L26 17 L46 3 L24 31 Z",light));break;
                case "opencode":
                    canvas.Children.Add(Shape("M7 5H41V43H7Z",Paint(darkTheme?"#4E4E52":"#CECED1")));
                    canvas.Children.Add(Shape("M14 11H34V35H14Z",ground));
                    canvas.Children.Add(Shape("M14 20H34V35H14Z",light));break;
                case "openclaw":
                    canvas.Children.Add(Shape("M11 21C9 5 39 5 37 21L42 13Q52 25 41 31L36 27C33 45 15 45 12 27L7 31Q-3 25 6 13Z",Paint("#E03838")));
                    canvas.Children.Add(Stroke("M15 14L10 5 M33 14L38 5 M18 37L16 43 M30 37L32 43",Paint("#E03838"),3));
                    canvas.Children.Add(Stroke("M17 18V20M30 18V20",Paint("#26171B"),3.5));break;
                case "hermes":
                    canvas.Children.Add(Shape("M5 4H43V44H5Z",Paint("#28292B")));
                    canvas.Children.Add(Shape("M10 11L20 14Q31 5 39 21H29L36 25L30 26L28 33L23 32L25 39H12L19 27L17 21L11 18L17 18Z",Paint("#EFECE4")));
                    canvas.Children.Add(Stroke("M17 15L10 7 M25 24H28",Paint("#979691"),2.5));break;
                case "pi":
                    canvas.Children.Add(Stroke("M10 38V10H28V25H10",Paint("#83949D"),6));
                    canvas.Children.Add(Stroke("M28 25V11",Paint("#FF9558"),6));
                    canvas.Children.Add(Stroke("M38 38V25",Paint("#58C1C7"),6));break;
                case "minimax":
                    canvas.Children.Add(Stroke("M3 25V30L9 33V15L15 11V34L21 40V8L27 12V34L33 38V12L39 16V30L45 26V19",Paint("#DC315F"),3.3));break;
                case "kimi":
                    canvas.Children.Add(Stroke("M8 6V42 M8 25Q25 25 36 8 M22 21L40 41",Paint("#2888E8"),6));
                    canvas.Children.Add(Stroke("M9 6V16",light,6));break;
                case "antigravity":
                    var arc=new System.Windows.Media.LinearGradientBrush(Col("#20A7E7"),Col("#5463E3"),0);
                    canvas.Children.Add(Stroke("M4 39C13 38 17 8 24 8C31 8 34 38 44 39",arc,5));
                    canvas.Children.Add(Stroke("M20 12Q24 4 28 12",Paint("#E28A5C"),4));break;
                case "omp":
                    canvas.Children.Add(Shape("M5 4H43V44H5Z",Paint("#1A0A2D")));
                    canvas.Children.Add(Stroke("M12 15H36 M20 15L18 34 M30 15L31 34",Paint("#B875FF"),4));break;
                case "copilot":
                    canvas.Children.Add(Stroke("M7 20Q6 7 17 7H31Q42 7 41 20L45 24V34L35 40Q24 44 13 40L3 34V24Z M8 21H16Q21 21 24 10Q27 21 32 21H40 M18 29V33 M30 29V33",light,3.5));break;
                case "workbuddy":
                    canvas.Children.Add(Shape("M14 3H34Q45 3 45 14V34Q45 45 34 45H14Q3 45 3 34V14Q3 3 14 3Z",Paint("#0AC599")));
                    canvas.Children.Add(Stroke("M10 18L17 32L24 17L31 32L39 16",Paint("#FFFFFF"),5));break;
                case "codebuddy":
                    canvas.Children.Add(Shape("M3 22Q13 23 20 18L30 11L34 5L40 12L46 19L36 23L34 18L22 26L29 38H22L16 30L14 41H8L8 29Z",light));break;
                case "qoder":
                    canvas.Children.Add(Shape("M24 3L43 14V35L24 45L5 35V14Z",light));
                    canvas.Children.Add(Shape("M24 3L43 14L24 25V45L5 35V14Z",Paint("#9798A1")));
                    canvas.Children.Add(Shape("M24 15L32 20V29L24 34L16 29V20Z",ground));break;
                default:return null;
            }
            return Vector(canvas,size);
        }
    }
}
