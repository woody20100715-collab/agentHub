using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AgentHub
{
    internal partial class Desk
    {
        void WallpaperPreferences(StackPanel panel)
        {
            bool selected=wallpaper!=null;
            panel.Children.Add(Subtitle("为窗口设置一张背景照片，让侧栏和对话呈现磨砂玻璃效果。"));
            var choose=Press(photoBusy?"正在加载…":selected?"更换照片":"导入照片",PickPhoto,!selected,"photo",32);
            choose.IsEnabled=!photoBusy;
            var actions=Row(choose);
            if (selected || (photoError!="" && System.IO.File.Exists(PhotoPath))) {
                var remove=Press("移除背景",RemovePhoto,false,null,32);
                remove.IsEnabled=!photoBusy;
                actions.Children.Add(Space(remove,9));
            }
            panel.Children.Add(Space(Pair(Label("背景照片",14,TextInk,true),actions),0,23,0,13));
            var preview=Box(Surface,16,StrongLine);
            preview.Height=192;
            preview.AllowDrop=true;
            preview.Cursor=Cursors.Hand;
            preview.MouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs args) {
                if (photoBusy) return;
                args.Handled=true;
                PickPhoto();
            };
            preview.PreviewDragOver+=delegate(object sender,DragEventArgs args) {
                args.Effects=!photoBusy && args.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;
                args.Handled=true;
            };
            preview.Drop+=delegate(object sender,DragEventArgs args) {
                args.Handled=true;
                if (photoBusy) return;
                var paths=args.Data.GetData(DataFormats.FileDrop) as string[];
                if (paths==null || paths.Length!=1) { Notice("请一次拖入一张照片");return; }
                LoadPhoto(paths[0]);
            };
            ImageBrush picture=null;
            if (selected) {
                picture=PhotoBrush(wallpaper.Original);
                picture.Opacity=PhotoStrength;
                preview.Child=Box(null,15);
                ((Border)preview.Child).Background=picture;
                AutomationProperties.SetName(preview,"背景照片预览");
            } else {
                var symbol=Box(Tint,21,null,Icon("photo",22,Secondary,1.7));
                symbol.Width=symbol.Height=42;
                var prompt=Stack(CenterOf(symbol),
                    Space(CenterOf(Label(photoBusy?"正在处理照片…":"点击选择照片，或拖放到这里",14,TextInk,true)),0,11),
                    Space(CenterOf(Label("支持 JPG、PNG、BMP、TIFF 和 GIF",12.5,Muted)),0,5));
                prompt.VerticalAlignment=VerticalAlignment.Center;
                preview.Child=prompt;
            }
            panel.Children.Add(preview);
            if (photoError!="") panel.Children.Add(Space(Body(photoError,13,ProblemInk,21),0,9));
            var value=Label(photoTransparency+"%",13.5,TextInk,true);
            var reset=ActionIcon("reload","重置透明度",null,26,15,Secondary);
            var slider=new Slider {
                Style=(Style)FindResource("PhotoLevel"),Minimum=0,Maximum=100,Value=photoTransparency,
                SmallChange=1,LargeChange=10,TickFrequency=1,IsSnapToTickEnabled=true,
                Foreground=Paint(ToggleColor),Background=Paint(darkTheme?"#575C65":"#C8CBD1"),
                IsEnabled=selected && !photoBusy
            };
            AutomationProperties.SetName(slider,"背景透明度");
            AutomationProperties.SetHelpText(slider,"0% 显示照片，100% 隐藏照片");
            reset.IsEnabled=slider.IsEnabled && photoTransparency!=DefaultPhotoTransparency;
            reset.Click+=delegate { slider.Value=DefaultPhotoTransparency; };
            slider.ValueChanged+=delegate {
                if (wallpaper==null) return;
                photoTransparency=(int)Math.Round(slider.Value);
                value.Text=photoTransparency+"%";
                reset.IsEnabled=photoTransparency!=DefaultPhotoTransparency;
                if (picture!=null) picture.Opacity=PhotoStrength;
                UpdatePhotoStrength();
                SaveSoon();
            };
            panel.Children.Add(Space(Pair(Label("背景透明度",13.5,TextInk,true),Row(value,Space(reset,6))),0,18,0,3));
            panel.Children.Add(slider);
            panel.Children.Add(Pair(Label("清晰",12,Muted),Label("透明",12,Muted)));
            panel.Children.Add(Space(Rule(),0,19));
            string note=statePath==""?"本次未开启本地保存，关闭应用后不会保留背景。":
                "照片仅保存在本机，不随对话导出。移除背景会保留原图。";
            panel.Children.Add(Space(Body(note,12.5,Muted,20),0,13));
        }
    }
}
