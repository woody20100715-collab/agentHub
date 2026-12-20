using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace AgentHub
{
    internal partial class Desk
    {
        sealed class GlassRegion
        {
            public FrameworkElement Target;
            public ImageBrush Photo;
            public double Strength;
        }
        readonly List<GlassRegion> glassRegions=new List<GlassRegion>();
        ImageBrush backgroundPhoto;
        bool waitingForWallpaper;
        bool PhotoVisible { get { return wallpaper!=null && (photoTransparency<100 || showingPreferences); } }
        double PhotoStrength { get { return (100-photoTransparency)/100.0; } }

        static ImageBrush PhotoBrush(BitmapSource image)
        {
            return new ImageBrush(image) {
                Stretch=Stretch.UniformToFill,AlignmentX=AlignmentX.Center,AlignmentY=AlignmentY.Center
            };
        }
        void RefreshWallpaper()
        {
            if (closing) return;
            if (modalLayer.IsVisible || menuLayer!=null || writingImport) {
                waitingForWallpaper=true;
                return;
            }
            double scroll=transcript==null?0:transcript.VerticalOffset;
            bool bottom=transcript==null || transcript.ScrollableHeight-scroll<30;
            Redraw();
            if (!showingPreferences && !bottom && transcript!=null) transcript.ScrollToVerticalOffset(scroll);
        }
        void PrepareWallpaper()
        {
            waitingForWallpaper=false;
            glassRegions.Clear();
            backgroundPhoto=PhotoVisible?PhotoBrush(wallpaper.Original):null;
            if (backgroundPhoto!=null) backgroundPhoto.Opacity=PhotoStrength;
            surface.Background=backgroundPhoto;
            windowEdge.Background=Paint(PhotoVisible?Surface:SidebarColor);
        }
        void UpdatePhotoStrength()
        {
            if (backgroundPhoto==null) return;
            backgroundPhoto.Opacity=PhotoStrength;
            foreach (var region in glassRegions) region.Photo.Opacity=PhotoStrength*region.Strength;
        }
        Brush GlassEdge { get { return Paint(darkTheme?"#36FFFFFF":"#8AFFFFFF"); } }
        string GlassText { get { return darkTheme?"#FCFCFF":"#16171C"; } }
        string GlassSecondary { get { return darkTheme?"#E9EBF0":"#2A2C33"; } }
        Brush WelcomeShade()
        {
            var shade=new RadialGradientBrush {
                Center=new Point(.5,.5),GradientOrigin=new Point(.5,.5),RadiusX=.5,RadiusY=.5
            };
            var color=Col(darkTheme?"#7804101B":"#B5FFFFFF");
            shade.GradientStops.Add(new GradientStop(color,0));
            shade.GradientStops.Add(new GradientStop(color,.28));
            color.A=(byte)(color.A*.42);
            shade.GradientStops.Add(new GradientStop(color,.64));
            color.A=0;
            shade.GradientStops.Add(new GradientStop(color,1));
            shade.Freeze();
            return shade;
        }
        Brush WindowTint(double shade)
        {
            var brush=new SolidColorBrush(Col(Surface)) { Opacity=shade };
            brush.Freeze();
            return brush;
        }
        Brush Frost(FrameworkElement target,double tint)
        {
            var image=new ImageBrush(wallpaper.Blurred) {
                Stretch=Stretch.Fill,ViewboxUnits=BrushMappingMode.RelativeToBoundingBox,
                Opacity=PhotoStrength*(1-tint)
            };
            glassRegions.Add(new GlassRegion { Target=target,Photo=image,Strength=1-tint });
            var pane=new DrawingGroup();
            var shape=new RectangleGeometry(new Rect(0,0,1,1));
            pane.Children.Add(new GeometryDrawing(Paint(Surface),null,shape));
            pane.Children.Add(new GeometryDrawing(image,null,shape));
            var gloss=new LinearGradientBrush(Col(darkTheme?"#10FFFFFF":"#23FFFFFF"),Col("#00FFFFFF"),new Point(0,0),new Point(.7,1));
            pane.Children.Add(new GeometryDrawing(gloss,null,shape));
            return new DrawingBrush(pane) { Stretch=Stretch.Fill };
        }
        void FrostCard(Border target,double tint)
        {
            if (!PhotoVisible) return;
            target.Background=Frost(target,tint);
            target.BorderBrush=GlassEdge;
        }
        void AlignGlass()
        {
            if (backgroundPhoto==null || glassRegions.Count==0 || closing) return;
            double width=surface.ActualWidth,height=surface.ActualHeight;
            if (width<1 || height<1) return;
            double naturalWidth=wallpaper.Original.PixelWidth,naturalHeight=wallpaper.Original.PixelHeight;
            double scale=Math.Max(width/naturalWidth,height/naturalHeight);
            double imageWidth=naturalWidth*scale,imageHeight=naturalHeight*scale;
            double insetX=(imageWidth-width)*.5,insetY=(imageHeight-height)*.5;
            foreach (var region in glassRegions) {
                var target=region.Target;
                if (!target.IsVisible || target.ActualWidth<1 || target.ActualHeight<1 || !surface.IsAncestorOf(target)) continue;
                var bounds=target.TransformToAncestor(surface).TransformBounds(new Rect(target.RenderSize));
                if (bounds.Bottom<0 || bounds.Top>height || bounds.Left>width || bounds.Right<0 || bounds.IsEmpty) continue;
                var portion=new Rect((bounds.X+insetX)/imageWidth,(bounds.Y+insetY)/imageHeight,
                    bounds.Width/imageWidth,bounds.Height/imageHeight);
                if (portion!=region.Photo.Viewbox) region.Photo.Viewbox=portion;
            }
        }
    }
}
