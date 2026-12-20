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
        Grid graphViewport;
        Canvas graphStage, wires, ports;
        readonly Dictionary<int,FrameworkElement> nodes=new Dictionary<int,FrameworkElement>();
        readonly Dictionary<int,Point> centers=new Dictionary<int,Point>();
        double graphW,graphH,cardW,cardH,hubSide,graphScale;
        TextBlock zoomLabel;
        const int Core=Int32.MaxValue;
        int[] firstBank,secondBank;
        LinkVisual[] links;

        FrameworkElement Graph()
        {
            graphStage=new Canvas { Background=null, ClipToBounds=false,RenderTransform=new MatrixTransform() };
            var baseDots=new DrawingGroup();
            baseDots.Children.Add(new GeometryDrawing(PhotoVisible?Brushes.Transparent:Paint(CanvasColor),null,new RectangleGeometry(new Rect(0,0,20,20))));
            string gridInk=PhotoVisible?(darkTheme?"#30FFFFFF":"#30000000"):GridPoint;
            baseDots.Children.Add(new GeometryDrawing(Paint(gridInk),null,new EllipseGeometry(new Point(10,10),.82,.82)));
            var dots=new DrawingBrush(baseDots) { TileMode=TileMode.Tile, ViewportUnits=BrushMappingMode.Absolute,
                Viewport=new Rect(0,0,20,20), Stretch=Stretch.None };
            dots.Freeze();
            graphViewport=new Grid { ClipToBounds=true, Background=dots };
            graphViewport.Children.Add(graphStage);
            var viewport=graphViewport;
            viewport.SizeChanged+=delegate { if (viewport==graphViewport) ArrangeGraph(); };
            viewport.PreviewMouseWheel+=delegate(object sender,MouseWheelEventArgs args) {
                ZoomBy(args.Delta>0?.1:-.1,args.GetPosition(graphViewport)); args.Handled=true;
            };
            AttachDrag(viewport,-1);
            var minus=ActionIcon("minus","缩小",delegate { ZoomBy(-.1,CenterPoint()); },30,17);
            var plus=ActionIcon("plus","放大",delegate { ZoomBy(.1,CenterPoint()); },30,17);
            var fit=ActionIcon("fit","适应画布",FitGraph,30,17);
            zoomLabel=Label("100%",13,Secondary,true);
            var zoom=Btn(zoomLabel,FitGraph,30,50,null,6,null,"重置缩放");
            var zoomTools=Box(Raised,18,StrongLine,Row(minus,zoom,plus,Space(Rule(true),4,6,4,6),fit));
            FrostCard(zoomTools,.67);
            zoomTools.Padding=Inset(3,1);
            var reset=Press("自动布局",delegate { active.Positions.Clear(); FitGraph(); ArrangeGraph(); },false,"clients",34);
            reset.Content=Row(Space(Icon("layout",16,Secondary),0,0,7), Label("自动布局",13,Secondary,true));
            var toolbar=Pair(LeftOf(zoomTools),reset);
            toolbar.VerticalAlignment=VerticalAlignment.Bottom;
            toolbar.Margin=Gap(15,0,15,15);
            var add=Press("添加客户端",AddClients,false,"plus",30);
            add.Padding=Inset(11,0);
            return Overlay(viewport,toolbar,TopOf(RightOf(Space(add,0,12,14))));
        }
        Point CenterPoint() { return new Point(graphW/2,graphH/2); }
        void FitGraph()
        {
            active.Pan=new Vector(0,0);active.Zoom=1; ApplyView();
        }
        void ZoomBy(double delta,Point anchor)
        {
            double prior=active.Zoom;
            active.Zoom=Math.Max(.55,Math.Min(Math.Max(1.8,1.2/graphScale),Math.Round(prior+delta,2)));
            Vector dist=anchor-CenterPoint();
            active.Pan=dist-(dist-active.Pan)*(active.Zoom/prior);
            ApplyView();
        }
        void ApplyView()
        {
            if (graphStage==null) return;
            double ratio=active.Zoom;
            double limit=Math.Max(.7,(ratio-1)*.5+.25);
            active.Pan=new Vector(Math.Max(-graphW*limit,Math.Min(graphW*limit,active.Pan.X)),Math.Max(-graphH*limit,Math.Min(graphH*limit,active.Pan.Y)));
            var change=Matrix.Identity;
            change.ScaleAt(ratio,ratio,graphW/2,graphH/2);
            change.Translate(active.Pan.X,active.Pan.Y);
            var transform=(MatrixTransform)graphStage.RenderTransform;
            if (transform.Matrix!=change) transform.Matrix=change;
            AlignGlass();
            if (zoomLabel.Tag==null || (double)zoomLabel.Tag!=ratio) {
                zoomLabel.Text=Math.Round(ratio*100)+"%";
                zoomLabel.Tag=ratio;
            }
        }
        void ArrangeGraph()
        {
            if (graphViewport==null || graphStage==null || graphViewport.ActualWidth<1 || graphViewport.ActualHeight<1) return;
            graphW=graphViewport.ActualWidth;
            graphH=Math.Max(1,graphViewport.ActualHeight-68);
            int total=active.Team.Length;
            int half=(total+1)/2;
            bool columnsLayout=total>4;
            double spacious=columnsLayout?0:Math.Max(0,Math.Min(1,(graphH-450)/145));
            cardH=Math.Round((displayModel?116:87)+23*spacious);
            hubSide=Math.Round(96+16*spacious);
            double requiredHeight=columnsLayout?(cardH+24)*half+16:(cardH+17)*2+hubSide+76;
            double requiredWidth=columnsLayout?584:(total==2?378:473);
            graphScale=Math.Min(1,Math.Min(graphW/requiredWidth,graphH/requiredHeight));
            double available=graphW/graphScale;
            cardW=columnsLayout?Math.Min(230,Math.Floor((available-192)/2)):
                (total==2?Math.Min(254,Math.Max(202,Math.Floor(available*.5))):Math.Min(226,Math.Floor((available-63)/2)));
            if (nodes.Count==0) BuildGraphElements();
            double centerY=graphH*.5;
            if (columnsLayout) {
                ArrangeColumn(firstBank,-1,centerY);
                ArrangeColumn(secondBank,1,centerY);
            } else {
                ArrangeMembers(firstBank,-1,centerY);
                ArrangeMembers(secondBank,1,centerY);
            }
            Place(Core,new Point(graphW/2,centerY));
            Connect();
            ApplyView();
        }

        void BuildGraphElements()
        {
            int total=active.Team.Length;
            int[] order=Enumerable.Range(0,total).OrderBy(position=>active.Team[position].Role==1?2:active.Team[position].Role==2?1:0).ToArray();
            firstBank=total>4?order.Where((member,position)=>position%2==0).ToArray():order.Take((total+1)/2).ToArray();
            secondBank=total>4?order.Where((member,position)=>position%2==1).ToArray():order.Skip((total+1)/2).ToArray();
            wires=new Canvas { IsHitTestVisible=false };
            ports=new Canvas { IsHitTestVisible=false };
            graphStage.Children.Add(wires);
            links=new LinkVisual[total];
            for (int index=0;index<total;index++) {
                AddNode(index,NodeCard(index));
                var stage=LatestStep(active.Team[index]);
                links[index]=CreateLink(stage!=null && stage.State==StageState.Working);
            }
            AddNode(Core,HubNode());
            graphStage.Children.Add(ports);
        }
        void AddNode(int index,FrameworkElement element)
        {
            nodes[index]=element;
            element.RenderTransform=new MatrixTransform();
            graphStage.Children.Add(element);
            AttachDrag(element,index);
        }
        void ArrangeMembers(int[] indices,int direction,double centerY)
        {
            double spacing=Math.Min(154,(graphW-36-cardW*graphScale)/2);
            double extent=centerY-(cardH/2+18)*graphScale;
            double offset=Math.Min(extent,Math.Max(graphH*.314,((cardH+hubSide)/2+39)*graphScale));
            for (int position=0;position<indices.Length;position++) {
                double xOffset=indices.Length==1?0:(position==0?-spacing:spacing);
                if (active.Team.Length==2) xOffset=direction*Math.Min(spacing,graphW*.156);
                int index=indices[position];
                Place(index,new Point(graphW/2+xOffset,centerY+direction*offset));
            }
        }
        void ArrangeColumn(int[] indices,int direction,double centerY)
        {
            double spacing=Math.Min(252,(graphH-(cardH+48)*graphScale)/(indices.Length-1));
            double offset=graphW*.5-(16+cardW/2)*graphScale;
            for (int position=0;position<indices.Length;position++) {
                int index=indices[position];
                double yOffset=(position-(indices.Length-1)*.5)*spacing;
                Place(index,new Point(graphW/2+direction*offset,centerY+yOffset));
            }
        }
        void Place(int index,Point center)
        {
            Point saved;
            if (active.Positions.TryGetValue(index,out saved)) center=new Point(graphW*saved.X,graphH*saved.Y);
            var element=nodes[index];
            if (index!=Core) {
                if (element.Width!=cardW) element.Width=cardW;
                if (element.Height!=cardH) element.Height=cardH;
            }
            Reposition(index,center);
        }
        void Reposition(int index,Point center)
        {
            var element=nodes[index];
            double scale=index==Core?graphScale*hubSide/112:graphScale;
            double halfWidth=element.Width*scale/2;
            double halfHeight=element.Height*scale/2;
            center.X=Math.Max(halfWidth+10,Math.Min(graphW-halfWidth-10,center.X));
            center.Y=Math.Max(halfHeight+10,Math.Min(graphH-halfHeight-10,center.Y));
            centers[index]=center;
            var transform=(MatrixTransform)element.RenderTransform;
            transform.Matrix=new Matrix(scale,0,0,scale,Math.Round(center.X-halfWidth),Math.Round(center.Y-halfHeight));
        }
        void AttachDrag(FrameworkElement element,int index)
        {
            bool held=false, moved=false;
            Point start=new Point(),position=new Point();
            Vector prior=new Vector();
            element.MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs args) {
                if (args.Handled) return;
                start=args.GetPosition(graphViewport); moved=false;
                if (index>=0) position=centers[index];
                prior=active.Pan;held=element.CaptureMouse();args.Handled=true;
            };
            element.MouseMove+=delegate(object sender,MouseEventArgs args) {
                if (!held || args.LeftButton!=MouseButtonState.Pressed) return;
                Vector delta=args.GetPosition(graphViewport)-start;
                if (!moved && delta.Length<4) return;
                moved=true;
                if (index==-1) { active.Pan=prior+delta;ApplyView(); }
                else {
                    Reposition(index,position+delta/active.Zoom);
                    Point center=centers[index];
                    active.Positions[index]=new Point(center.X/graphW,center.Y/graphH);
                    Connect();
                    AlignGlass();
                }
                args.Handled=true;
            };
            element.MouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs args) {
                if (!held) return;
                held=false;element.ReleaseMouseCapture(); args.Handled=true;
                if (!moved && index>=0) Assign(index==Core?0:active.Team[index].Role);
            };
            element.LostMouseCapture+=delegate { held=false; };
            if (index>=0) {
                element.Focusable=true;
                element.KeyDown+=delegate(object sender,KeyEventArgs args) {
                    if (args.Key==Key.Enter || args.Key==Key.Space) { args.Handled=true; Assign(index==Core?0:active.Team[index].Role); }
                };
            }
        }

        FrameworkElement HubNode()
        {
            var outer=Box(Ring,110,RingLine);
            const double halo=31;
            outer.Width=outer.Height=112+2*halo;
            outer.Margin=new Thickness(-halo);
            outer.IsHitTestVisible=false;
            var inner=Box(Ring,100,RingLine);
            inner.Margin=new Thickness(-halo/2);
            inner.Width=inner.Height=112+halo;
            inner.IsHitTestVisible=false;
            var title=CenterOf(Label("agentHub",15.5,TextInk,true));
            var group=Stack(CenterOf(Logo("hub",42)),Space(title,0,6));
            group.VerticalAlignment=VerticalAlignment.Center;
            var face=Box(Raised,70,StrongLine,group);
            FrostCard(face,.60);

            var result=Overlay(outer,inner,face);
            result.Height=result.Width=112;
            result.Cursor=Cursors.Hand;
            result.MouseEnter+=delegate { face.BorderBrush=Paint(Accent); };
            result.MouseLeave+=delegate { face.BorderBrush=PhotoVisible?GlassEdge:Paint(StrongLine); };
            AutomationProperties.SetName(result,Translate("agentHub，调整分工"));
            return result;
        }

        FrameworkElement NodeCard(int index)
        {
            Member member=active.Team[index];
            int role=member.Role;
            Client client=member.Resolve();
            var step=LatestStep(member);
            if (step!=null && OptionKey(step.App)!=OptionKey(client)) step=null;
            bool running=step!=null && step.State==StageState.Working;
            bool unavailable=client.Health.Link<0 || client.Health.Usable<0 || !client.Health.Install.Ready;
            bool useHealth=step==null || (unavailable && !running);
            string message=useHealth?HealthLabel(client):running && step.Action=="汇总"?"汇总中":StateName(step.State);
            string ink=useHealth?(unavailable?ProblemInk:Secondary):StageInk(step.State);
            string cardName=client.Name=="DeepSeek Harness" && client.Kind=="dsh"?"DSH":client.Name;
            var name=Tip(RawLabel(cardName,cardName.Length>13?13:16.5,TextInk,true),client.Name);
            var more=ActionIcon("more",Message("更换 {0}",client.Name),delegate { ChooseReplacement(member); },24,17.5,Muted);
            var heading=Pair(Prefix(Space(Logo(client.Kind,29),0,0,9),name),Space(more,1,0,-4));
            string choice=OptionsLabel(client);
            var model=Btn(Pair(Label(choice,12.5,Secondary),Icon("down",13,Muted)),delegate {
                if (!TeamLocked()) EditAssigned(member,null);
            },26,0,null,8,null,choice);
            model.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            model.Padding=Inset(3,0);
            AutomationProperties.SetName(model,Message("设置 {0} 的模型与思考强度",client.Name));
            Border point=Dot(running?Accent:ink==ProblemInk?ProblemInk:ink==Secondary?Secondary:Faint,7);
            FrameworkElement statusMark=point;
            if (running) {
                var halo=Dot(Highlight,13);
                halo.Child=point;statusMark=halo;
            }
            var status=Row(Space(statusMark,0,0,6),Label(message,13,ink,running));
            var footer=Pair(LeftOf(RoleBadge(role)),status);
            var contents=Rows(0,-1,0);
            Put(contents,heading);
            if (displayModel) Put(contents,Space(model,1,0,0,2),0,1);
            Put(contents,footer,0,2);
            string edge=running?ActiveEdge:StrongLine;
            var card=Box(Raised,22,edge,contents);
            FrostCard(card,darkTheme?.66:.58);
            card.Padding=Inset(running?15:16,running?11:12);
            if (running) card.BorderThickness=new Thickness(1.65);
            var result=Overlay(card);
            result.Width=cardW;result.Height=cardH;result.Cursor=Cursors.Hand;
            result.MouseEnter+=delegate { card.BorderBrush=Paint(HoverLine); };
            result.MouseLeave+=delegate { card.BorderBrush=PhotoVisible?GlassEdge:Paint(edge); };
            AutomationProperties.SetName(result,RoleTitle(role)+" · "+client.Name+" · "+Translate(message));
            return result;
        }
        sealed class LinkVisual
        {
            public Path Line;
            public PathFigure Curve;
            public BezierSegment Segment;
            public Border Begin,End,Marker;
        }

        LinkVisual CreateLink(bool running)
        {
            string color=PhotoVisible?GlassSecondary:running?SideText:Faint;
            var segment=new BezierSegment { IsStroked=true };
            var curve=new PathFigure { IsClosed=false, IsFilled=false };
            curve.Segments.Add(segment);
            var path=new Path { Data=new PathGeometry(new []{curve}),Stroke=Paint(color), StrokeThickness=running?2.1:1.6,
                StrokeDashArray=new DoubleCollection(running?new [] {2.0,2.5}:new [] {2.1,2.8}), StrokeDashCap=PenLineCap.Round };
            if (running && !reducedMotion) {
                path.BeginAnimation(System.Windows.Shapes.Shape.StrokeDashOffsetProperty,
                    new DoubleAnimation(0,4.5,TimeSpan.FromSeconds(1.35)){ RepeatBehavior=RepeatBehavior.Forever });
            }
            wires.Children.Add(path);
            var marker=Dot(color,running?9:6);
            if (running) {
                var glow=Dot(Highlight,21);
                glow.Child=CenterOf(marker);marker=glow;
            }
            marker.RenderTransform=new TranslateTransform();
            wires.Children.Add(marker);
            return new LinkVisual { Line=path,Curve=curve,Segment=segment,Begin=Port(color,9),End=Port(color,8),Marker=marker };
        }
        Border Port(string color,double size)
        {
            var port=Box(Raised,size,color);
            port.Width=port.Height=size;
            port.BorderThickness=new Thickness(1.8);
            port.RenderTransform=new TranslateTransform();
            ports.Children.Add(port);
            return port;
        }
        static void PositionPort(Border element,Point point)
        {
            var transform=(TranslateTransform)element.RenderTransform;
            transform.X=point.X-element.Width/2;
            transform.Y=point.Y-element.Height/2;
        }
        void Connect()
        {
            for (int index=0;index<links.Length;index++) {
                var link=links[index];
                Point hub=centers[Core],center=centers[index];
                Vector diff=hub-center;
                bool columnLine=active.Team.Length>4 && !active.Positions.ContainsKey(Core) && !active.Positions.ContainsKey(index);
                bool horizontal=columnLine || Math.Abs(diff.X)>Math.Abs(diff.Y)*1.65;
                Vector direction=horizontal?new Vector(Math.Sign(diff.X),0):new Vector(0,Math.Sign(diff.Y));
                Point begin=center+direction*((horizontal?cardW:cardH)*graphScale/2);
                Vector directionToHub=hub-begin;
                bool visible=diff.Length>10 && directionToHub.Length>hubSide*graphScale/2 &&
                    System.Windows.Vector.Multiply(directionToHub,diff)>0;
                var state=visible?Visibility.Visible:Visibility.Hidden;
                if (link.Line.Visibility!=state) link.Begin.Visibility=link.End.Visibility=link.Line.Visibility=state;
                if (!visible) { link.Marker.Visibility=Visibility.Hidden;continue; }
                directionToHub.Normalize();
                Point end=hub-directionToHub*(hubSide*graphScale/2);
                double distance=(end-begin).Length;
                Point first=begin+direction*Math.Min(distance*.60,101*graphScale);
                Point second=end-directionToHub*(distance*.43);
                if (columnLine) {
                    double bend=Math.Min(60*graphScale,Math.Abs(hub.X-begin.X)*.75);
                    first=begin+direction*bend;
                    second=new Point(end.X-direction.X*bend*.28,end.Y+(begin.Y-end.Y)*.55);
                }
                link.Curve.StartPoint=begin;
                link.Segment.Point1=first;
                link.Segment.Point2=second;
                link.Segment.Point3=end;
                PositionPort(link.Begin,begin);
                PositionPort(link.End,end);
                bool showMarker=distance>70*graphScale;
                link.Marker.Visibility=showMarker?Visibility.Visible:Visibility.Hidden;
                if (showMarker) PositionPort(link.Marker,new Point((begin.X+3*first.X+3*second.X+end.X)/8,
                    (begin.Y+3*first.Y+3*second.Y+end.Y)/8));
            }
        }
    }
}
