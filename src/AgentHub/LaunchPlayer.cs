using System;
using System.Diagnostics;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace AgentHub
{
    internal partial class Desk
    {
        bool launchEnabled=true;
        LaunchPlayer opening;

        sealed class LaunchPlayer : Grid
        {
            readonly Desk owner;
            readonly WriteableBitmap picture=new WriteableBitmap(OrbitFrames.Width,OrbitFrames.Height,96,96,PixelFormats.Pbgra32,null);
            readonly Int32Rect frameRect=new Int32Rect(0,0,OrbitFrames.Width,OrbitFrames.Height);
            readonly BlurEffect refocus=new BlurEffect { RenderingBias=RenderingBias.Performance };
            readonly Stopwatch clock=new Stopwatch();
            readonly DispatcherTimer watchdog=new DispatcherTimer { Interval=TimeSpan.FromSeconds(3) };
            readonly Action complete;
            bool paused;
            int currentFrame=-1,lastChecked=-1;
            volatile bool stopped;

            public LaunchPlayer(Desk desk,Action finished)
            {
                owner=desk;
                complete=finished;
                Background=new SolidColorBrush(Color.FromRgb(3,4,8));
                Focusable=true;
                FocusVisualStyle=null;
                ClipToBounds=true;
                Cursor=Cursors.Arrow;
                Panel.SetZIndex(this,Int32.MaxValue);
                RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.Linear);
                AutomationProperties.SetName(this,Translate("agentHub 启动动画，播放完成后进入应用"));
                PreviewMouseDown+=ConsumeInput;
                PreviewMouseUp+=ConsumeInput;
                PreviewMouseWheel+=ConsumeInput;
                PreviewTouchDown+=ConsumeInput;
                PreviewTouchUp+=ConsumeInput;
                Loaded+=Play;
            }
            static void ConsumeInput(object sender,RoutedEventArgs args) { args.Handled=true; }
            void Play(object sender,RoutedEventArgs args)
            {
                Loaded-=Play;
                if (stopped) return;
                Focus();
                owner.StateChanged+=WindowChanged;
                owner.IsVisibleChanged+=VisibilityChanged;
                watchdog.Tick+=CheckFrame;
                WindowChanged(owner,EventArgs.Empty);
                var worker=new Thread(Animate) { IsBackground=true,Name="agentHub startup" };
                worker.SetApartmentState(ApartmentState.STA);
                worker.Start();
            }
            void VisibilityChanged(object sender,DependencyPropertyChangedEventArgs args)
            {
                WindowChanged(sender,EventArgs.Empty);
            }
            void WindowChanged(object sender,EventArgs args)
            {
                lock (clock) {
                    paused=!owner.IsVisible || owner.WindowState==WindowState.Minimized;
                    if (paused) {
                        clock.Stop();
                        watchdog.Stop();
                    } else {
                        if (currentFrame>=0) clock.Start();
                        lastChecked=currentFrame;
                        watchdog.Start();
                        Monitor.PulseAll(clock);
                    }
                }
            }
            void CheckFrame(object sender,EventArgs args)
            {
                if (!stopped && !paused && lastChecked==currentFrame) complete();
                lastChecked=currentFrame;
            }
            public void Stop()
            {
                lock (clock) {
                    stopped=true;
                    clock.Stop();
                    Monitor.PulseAll(clock);
                }
                watchdog.Stop();
                watchdog.Tick-=CheckFrame;
                owner.StateChanged-=WindowChanged;
                owner.IsVisibleChanged-=VisibilityChanged;
                if (owner.front.Effect==refocus) owner.front.Effect=null;
                Loaded-=Play;
            }
            bool WaitUntil(double seconds)
            {
                lock (clock) {
                    while (!stopped) {
                        if (paused) { Monitor.Wait(clock);continue; }
                        double delay=seconds-clock.Elapsed.TotalSeconds;
                        if (delay<=0) return true;
                        Monitor.Wait(clock,(int)Math.Ceiling(delay*1000));
                    }
                }
                return false;
            }
            void Animate()
            {
                try {
                    using (var stream=typeof(OrbitFrames).Assembly.GetManifestResourceStream("Orbit.frames")) {
                        var frames=new OrbitFrames(stream);
                        int index=0;
                        while (!stopped && index<OrbitFrames.Count) {
                            frames.Decode(index);
                            if (!WaitUntil((double)index/OrbitFrames.Rate)) return;
                            Dispatcher.Invoke(DispatcherPriority.Render,new Action(delegate {
                                if (!stopped) Present(frames.Pixels,index);
                            }));
                            lock (clock) index=Math.Max(index+1,(int)(clock.Elapsed.TotalSeconds*OrbitFrames.Rate));
                        }
                        WaitUntil(OrbitFrames.Duration);
                    }
                } catch (Exception error) {
                    Debug.WriteLine(error.Message);
                } finally {
                    if (!stopped && !Dispatcher.HasShutdownStarted)
                        Dispatcher.BeginInvoke(DispatcherPriority.Normal,complete);
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
            }
            void Present(int[] pixels,int index)
            {
                picture.WritePixels(frameRect,pixels,OrbitFrames.Width*4,0);
                currentFrame=index;
                if (index==0) {
                    Background=new ImageBrush(picture) { Stretch=Stretch.UniformToFill };
                    lock (clock) if (!paused) clock.Start();
                }
                double seconds=(double)index/OrbitFrames.Rate;
                if (seconds<5.48 || (RenderCapability.Tier>>16)<1) return;
                double radius=30*Math.Min(1,ActualWidth/OrbitFrames.Width)*(1-OrbitFrames.Ease(5.48,6.58,seconds));
                refocus.Radius=radius;
                if (radius>=.5 && owner.front.Effect==null) owner.front.Effect=refocus;
                if (radius<.5 && owner.front.Effect==refocus) owner.front.Effect=null;
            }
        }
        void StartOpening(bool preview)
        {
            if (opening!=null || closing || (!preview && (!launchEnabled || reducedMotion))) return;
            var previous=preview && IsKeyboardFocusWithin?Keyboard.FocusedElement as UIElement:null;
            LaunchPlayer player=null;
            player=new LaunchPlayer(this,delegate {
                if (player!=opening) return;
                StopOpening();
                if (previous!=null && previous.IsVisible && IsActive) previous.Focus();
                if (!preview && loadWarning!="") Notice(loadWarning);
            });
            opening=player;
            surface.Children.Add(player);
        }
        void StopOpening()
        {
            if (opening==null) return;
            var player=opening;
            opening=null;
            player.Stop();
            surface.Children.Remove(player);
        }
        void OpeningPreferences(StackPanel panel)
        {
            var play=Press("预览",delegate { StartOpening(true); },false,null,30);
            var enabled=NotificationToggle(launchEnabled,delegate(bool value) { launchEnabled=value; });
            AutomationProperties.SetName(enabled,Translate("启动时播放动画"));
            enabled.IsEnabled=!reducedMotion;
            panel.Children.Add(GroupTitle("启动"));
            panel.Children.Add(SettingRow("启动动画",reducedMotion?"已开启「减少动态效果」，启动时会跳过动画。":
                "启动时播放「星轨」，粒子散开后显示主界面。",Row(play,Space(enabled,16))));
        }
    }
}
