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
        static FontFamily Font;
        static FontFamily Semibold;
        static readonly Dictionary<string, SolidColorBrush> BrushesByName = new Dictionary<string, SolidColorBrush>();

        static Color Col(string named) { return (Color)ColorConverter.ConvertFromString(ResolveColor(named)); }
        static SolidColorBrush Paint(string hex)
        {
            if (String.IsNullOrEmpty(hex)) return Brushes.Transparent;
            hex=ResolveColor(hex);
            SolidColorBrush result;
            if (!BrushesByName.TryGetValue(hex, out result)) {
                result = new SolidColorBrush(Col(hex));
                result.Freeze();
                BrushesByName[hex] = result;
            }
            return result;
        }

        static DropShadowEffect Shade(double size=14, double alpha=.10, double distance=3, string color="#000000")
        {
            return new DropShadowEffect { Color=Col(color), ShadowDepth=distance, BlurRadius=size, Opacity=alpha, Direction=270,
                RenderingBias=RenderingBias.Quality };
        }

        static Thickness Inset(double sides, double top) { return new Thickness(sides,top,sides,top); }
        static Thickness Gap(double left=0, double top=0, double right=0, double bottom=0)
        {
            return new Thickness(left,top,right,bottom);
        }
        static T Space<T>(T item, double left=0, double top=0, double right=0, double bottom=0) where T:FrameworkElement
        {
            item.Margin=Gap(left,top,right,bottom);
            return item;
        }
        static T LeftOf<T>(T item) where T:FrameworkElement { item.HorizontalAlignment=HorizontalAlignment.Left;return item; }
        static T RightOf<T>(T item) where T:FrameworkElement { item.HorizontalAlignment=HorizontalAlignment.Right;return item; }
        static T CenterOf<T>(T item) where T:FrameworkElement { item.HorizontalAlignment=HorizontalAlignment.Center;return item; }
        static T TopOf<T>(T item) where T:FrameworkElement { item.VerticalAlignment=VerticalAlignment.Top;return item; }
        static T Tip<T>(T item,string hint) where T:FrameworkElement
        {
            if (!String.IsNullOrEmpty(hint)) {
                item.ToolTip=Translate(hint);
                AutomationProperties.SetName(item,Translate(hint));
                ToolTipService.SetInitialShowDelay(item,480);
            }
            return item;
        }
        static TextBlock Label(string text, double size=14, string color=TextInk, bool bold=false)
        {
            return RawLabel(Translate(text),size,color,bold);
        }
        static TextBlock RawLabel(string text,double size=14,string color=TextInk,bool bold=false)
        {
            return new TextBlock { Text=text, FontFamily=bold? Semibold : Font, FontSize=size<16?size+.5:size, FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
                Foreground=Paint(color), TextTrimming=TextTrimming.CharacterEllipsis, VerticalAlignment=VerticalAlignment.Center };
        }
        static TextBlock Body(string text, double size=15, string color=TextInk, double lineHeight=26)
        {
            var block=Label(text,size,color);
            block.TextWrapping=TextWrapping.Wrap;
            block.TextTrimming=TextTrimming.None;
            block.LineHeight=lineHeight;
            block.LineStackingStrategy=LineStackingStrategy.BlockLineHeight;
            return block;
        }
        static TextBox SelectableText(string text, double size=15, string color=TextInk, double lineHeight=26)
        {
            var box=new TextBox {
                Text=text??"", FontFamily=Font, FontSize=size<16?size+.5:size, Foreground=Paint(color),
                Background=Brushes.Transparent, BorderThickness=new Thickness(0), Padding=new Thickness(0),
                IsReadOnly=true, IsUndoEnabled=false, AcceptsReturn=true, TextWrapping=TextWrapping.Wrap,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled, VerticalScrollBarVisibility=ScrollBarVisibility.Disabled,
                Cursor=Cursors.IBeam, Focusable=true, IsTabStop=false
            };
            TextBlock.SetLineHeight(box,lineHeight);
            return box;
        }
        ContextMenu TextActions(bool readOnly)
        {
            var menu=new ContextMenu {
                Style=(Style)FindResource("TextActions"),FontFamily=Font,Foreground=Paint(TextInk),
                Background=Paint(darkTheme?"#27282A":"#FFFFFF"),
                BorderBrush=Paint(darkTheme?"#424346":"#E2E2E4")
            };
            menu.Resources["ShortcutInk"]=Paint(darkTheme?"#A7A9AF":"#6A6C71");
            menu.Resources["ActionHover"]=Paint(darkTheme?"#3B3C3F":"#EFEFF1");
            menu.Resources["ActionShadow"]=Shade(13,darkTheme?.38:.16,3);
            Action<string,string,string,RoutedCommand> add=delegate(string caption,string symbol,string shortcut,RoutedCommand command) {
                var item=new MenuItem {
                    Header=Translate(caption),Icon=Icon(symbol,17,Secondary,1.75),InputGestureText=shortcut,
                    Command=command,Foreground=menu.Foreground
                };
                item.SetBinding(MenuItem.CommandTargetProperty,new System.Windows.Data.Binding("PlacementTarget") {Source=menu});
                AutomationProperties.SetName(item,Translate(caption));
                menu.Items.Add(item);
            };
            if (!readOnly) add("剪切","cut","Ctrl+X",ApplicationCommands.Cut);
            add("复制","copy","Ctrl+C",ApplicationCommands.Copy);
            if (!readOnly) add("粘贴","paste","Ctrl+V",ApplicationCommands.Paste);
            add("全选","selectAll","Ctrl+A",ApplicationCommands.SelectAll);
            return menu;
        }
        static Border Box(string bg=null, double radius=0, string stroke=null, UIElement child=null)
        {
            return new Border { Background=Paint(bg), BorderBrush=Paint(stroke),
                BorderThickness=new Thickness(stroke==null?0:1),CornerRadius=new CornerRadius(radius),Child=child };
        }
        static Border Rule(bool vertical=false, string color=BorderLine)
        {
            var line=Box(color);
            if (vertical) line.Width=1;
            else line.Height=1;
            return line;
        }
        static Border Dot(string color, double size=7)
        {
            var dot=Box(color,size/2.0);
            dot.Width=dot.Height=size;
            dot.VerticalAlignment=VerticalAlignment.Center;
            return dot;
        }
        static StackPanel Stack(params UIElement[] children)
        {
            var content = new StackPanel();
            foreach (var item in children) if (item!=null) content.Children.Add(item);
            return content;
        }
        static StackPanel Row(params UIElement[] children)
        {
            var group=Stack(children);
            group.Orientation=Orientation.Horizontal;
            group.VerticalAlignment=VerticalAlignment.Center;
            return group;
        }
        static Grid Overlay(params UIElement[] children)
        {
            var layer=new Grid();
            foreach (var item in children) if (item!=null) layer.Children.Add(item);
            return layer;
        }
        static GridLength Length(double value)
        {
            return value==0?GridLength.Auto:(value<0 ? new GridLength(-value,GridUnitType.Star):new GridLength(value));
        }
        static Grid Columns(params double[] sizes)
        {
            var grid=new Grid();
            foreach (var width in sizes) grid.ColumnDefinitions.Add(new ColumnDefinition { Width=Length(width) });
            return grid;
        }
        static Grid Rows(params double[] sizes)
        {
            var grid=new Grid();
            foreach (var height in sizes) grid.RowDefinitions.Add(new RowDefinition { Height=Length(height) });
            return grid;
        }
        static T Put<T>(Grid target, T item, int col=0, int row=0) where T:UIElement
        {
            Grid.SetColumn(item,col);
            Grid.SetRow(item,row);
            target.Children.Add(item);
            return item;
        }
        static Grid Pair(UIElement main, UIElement right)
        {
            var grid=Columns(-1,0);
            Put(grid,main);
            Put(grid,right,1);
            return grid;
        }
        static Grid Prefix(UIElement left, UIElement main)
        {
            var grid=Columns(0,-1);
            Put(grid,left);
            Put(grid,main,1);
            return grid;
        }
        static Button Btn(UIElement content, Action clicked, double height=34, double width=0, string bg=null,
            double radius=8, string edge=null, string hint=null)
        {
            var button=new Button { Content=content, VerticalAlignment=VerticalAlignment.Center, Tag=new CornerRadius(radius),
                Background=Paint(bg), BorderThickness=new Thickness(edge==null?0:1), BorderBrush=Paint(edge) };
            if (width>0) button.Width=width;
            if (height>0) button.Height=height;
            if (clicked!=null) button.Click+=delegate { clicked(); };
            return Tip(button,hint);
        }
        static Button ActionIcon(string name, string hint, Action click, double side=32, double size=18, string ink=Secondary, string bg=null)
        {
            return Btn(Icon(name,size,ink),click,side,side,bg,8,null,hint);
        }
        static Button Press(string title,Action clicked,bool primary=false, string icon=null, double height=36)
        {
            string ink=primary?OnAccent:Secondary;
            var caption=Label(title,13.5,ink,true);
            UIElement content=icon==null?(UIElement)caption: Row(Space(Icon(icon,16,ink),0,0,7),caption);
            var item=Btn(content,clicked,height,0,primary?Accent:Raised,height/2,primary?null:StrongLine);
            item.Padding=Inset(15,0);
            AutomationProperties.SetName(item,Translate(title));
            return item;
        }
        static Border Badge(string text, string ink, string bg, string icon=null, double size=12)
        {
            var caption=Label(text,size,ink,true);
            UIElement contents=icon==null ? (UIElement)caption : Row(Space(Icon(icon,size+2,ink,2),0,0,4),caption);
            var tag=Box(bg,12,null,contents);
            tag.Padding=Inset(8,3);
            tag.VerticalAlignment=VerticalAlignment.Center;
            return tag;
        }
        static ScrollViewer Scroll(UIElement child)
        {
            var viewer=new ScrollViewer { Content=child, VerticalScrollBarVisibility=ScrollBarVisibility.Auto, Focusable=false,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled, CanContentScroll=false, PanningMode=PanningMode.VerticalOnly };
            viewer.SetResourceReference(FrameworkElement.StyleProperty,"PanelScrolling");
            return viewer;
        }
        static Grid Field(TextBox box, string placeholder, string icon=null)
        {
            box.FontFamily=Font;
            box.FontSize=14;
            box.Foreground=Paint(TextInk);
            box.VerticalContentAlignment=VerticalAlignment.Center;
            AutomationProperties.SetName(box,Translate(placeholder));
            var hint=Label(placeholder,14,Muted);
            hint.IsHitTestVisible=false;
            hint.Visibility=box.Text.Length>0?Visibility.Collapsed:Visibility.Visible;
            box.TextChanged+=delegate { hint.Visibility=box.Text.Length>0?Visibility.Collapsed:Visibility.Visible; };
            var inside=Overlay(hint,box);
            var container=Box(Surface,13,StrongLine,icon==null?(UIElement)inside:Prefix(Space(Icon(icon,18,Muted),0,0,8),inside));
            container.Padding=Inset(11,1);
            container.Height=40;
            box.GotKeyboardFocus+=delegate { container.BorderBrush=Paint(Accent); };
            box.LostKeyboardFocus+=delegate { container.BorderBrush=Paint(StrongLine); };
            return Overlay(container);
        }
        static string ShortSize(long length)
        {
            return length>=1048576? (length/1048576.0).ToString("0.#")+" MB" : (length>=1024? (length/1024.0).ToString("0.#")+" KB":length+" B");
        }
    }
}
