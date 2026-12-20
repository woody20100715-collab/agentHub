using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace AgentHub
{
    internal partial class Desk
    {
        // A sample here represents 32 ms of actual sound, independent of UI frame rate.
        sealed class SoundTrace
        {
            readonly double[] history=new double[160];
            int cursor;
            double level;
            public void Push(byte[] bytes)
            {
                long sum=0;
                for (int i=0;i<bytes.Length;i+=2) {
                    int value=(short)(bytes[i] | bytes[i+1]<<8);
                    sum+=(long)value*value;
                }
                double rms=Math.Sqrt(2.0*sum/bytes.Length);
                double value01=Math.Max(0,Math.Min(1,(20*Math.Log10(Math.Max(1,rms)/32768.0)+54)/43));
                lock (history) {
                    level=value01>level?value01:level*.42+value01*.58;
                    history[cursor]=level;
                    cursor=(cursor+1)%history.Length;
                }
            }
            public void Read(double[] levels)
            {
                lock (history) {
                    for (int i=0;i<levels.Length;i++) levels[i]=history[(cursor+history.Length-levels.Length+i)%history.Length];
                }
            }
        }

        sealed class VoiceWave : FrameworkElement
        {
            readonly SoundTrace trace;
            readonly Brush ink;
            double[] levels=new double[0];
            public VoiceWave(SoundTrace value)
            {
                trace=value;Height=28;ClipToBounds=true;IsHitTestVisible=false;
                ink=Paint(darkTheme?"#E0E1E5":"#363A42");
                AutomationProperties.SetName(this,"麦克风输入波形");
            }
            protected override void OnRender(DrawingContext context)
            {
                double width=ActualWidth;
                if (width<3) return;
                int count=Math.Max(2,Math.Min(160,(int)Math.Floor((width-2)/5.6)+1));
                if (levels.Length!=count) levels=new double[count];
                trace.Read(levels);
                for (int i=0;i<count;i++) {
                    double x=(double)i/(count-1);
                    double height=3.2+levels[i]*15;
                    context.PushOpacity(.33+.58*x+.06*levels[i]);
                    context.DrawRoundedRectangle(ink,null,new Rect(x*(width-2),(ActualHeight-height)*.5,2,height),1,1);
                    context.Pop();
                }
            }
        }

        Border normalComposer,voiceComposer;
        VoiceWave voiceWave;
        TextBlock liveCaption,finishCaption;
        Button voiceFinish,voiceSend;
        readonly DispatcherTimer waveRefresh=new DispatcherTimer(DispatcherPriority.Render) {
            Interval=TimeSpan.FromMilliseconds(32)
        };
        void SetupVoiceBar()
        {
            var cancel=Btn(Icon("close",16,TextInk,1.65),CancelVoice,32,32,darkTheme?"#36373A":"#E6E7EA",16,null,"取消听写");
            cancel.ToolTip="取消听写  Esc";
            voiceWave=new VoiceWave(dictation.Trace);
            finishCaption=Label("正在转写…",13,Secondary);
            var middle=Overlay(voiceWave,finishCaption);
            var mark=Box(darkTheme?"#E6E6E9":"#36373A",1);
            mark.Width=mark.Height=10;
            voiceFinish=Btn(mark,StopVoice,32,32,darkTheme?"#36373A":"#E6E7EA",16,null,"停止听写");
            voiceFinish.ToolTip="停止并保留文字";
            voiceSend=Btn(Icon("up",19,"#FFFFFF",2.2),delegate { FinishVoice(true); },32,32,
                darkTheme?"#78A8FF":"#3979E9",16,null,"转写后发送");
            voiceSend.ToolTip="听写完成后发送";
            var row=Columns(32,-1,32,44);
            Put(row,cancel);
            Put(row,Space(middle,13,0,13),1);
            Put(row,voiceFinish,2);
            Put(row,RightOf(voiceSend),3);
            row.Height=50;
            liveCaption=Body("",13.5,TextInk,21);
            liveCaption.MaxHeight=44;
            liveCaption.TextTrimming=TextTrimming.CharacterEllipsis;
            AutomationProperties.SetName(liveCaption,"听写预览");
            var contents=Stack(Space(liveCaption,15,10,16),Space(row,8,0,6));
            voiceComposer.Child=contents;
            UpdateVoiceBar();
        }
        void UpdateVoiceBar()
        {
            if (dictation==null || voiceWave==null) return;
            string text=dictation.Text.ToString();
            if (dictation.Preview.Length>0 && !dictation.Finishing) {
                if (text.Length>0 && NeedSpace(text[text.Length-1],dictation.Preview[0])) text+=" ";
                text+=dictation.Preview;
            }
            liveCaption.Visibility=text.Length>0?Visibility.Visible:Visibility.Collapsed;
            if (text.Length>0) {
                int start=Math.Max(0,text.Length-Math.Max(14,(int)((ChatWidth-2*ChatMargin-48)/14)*2-2));
                if (Char.IsLowSurrogate(text[start])) start++;
                liveCaption.Text=start==0?text:"…"+text.Substring(start);
            }
            bool finishing=dictation.Finishing;
            voiceWave.Visibility=finishing?Visibility.Collapsed:Visibility.Visible;
            finishCaption.Visibility=finishing?Visibility.Visible:Visibility.Collapsed;
            voiceFinish.IsEnabled=voiceSend.IsEnabled=!finishing;
            if (finishing) waveRefresh.Stop();
        }
        void DisplayVoiceBar()
        {
            if (normalComposer==null || voiceComposer==null) return;
            bool listening=dictation!=null && dictation.Owner==active;
            normalComposer.Visibility=listening?Visibility.Collapsed:Visibility.Visible;
            voiceComposer.Visibility=listening?Visibility.Visible:Visibility.Collapsed;
            if (listening) {
                SetupVoiceBar();
                waveRefresh.Interval=TimeSpan.FromMilliseconds(reducedMotion?96:32);
                if (!dictation.Finishing) waveRefresh.Start();
            } else {
                waveRefresh.Stop();
                voiceComposer.Child=null;
                voiceWave=null;liveCaption=finishCaption=null;voiceSend=voiceFinish=null;
            }
        }
    }
}
