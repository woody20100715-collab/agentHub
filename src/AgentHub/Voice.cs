using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace AgentHub
{
    internal partial class Desk
    {
        VoiceTake dictation;
        LocalSpeech decoder;
        bool voicePreload=true;
        readonly DispatcherTimer voiceIdle=new DispatcherTimer { Interval=TimeSpan.FromMinutes(10) };

        void InitializeVoice()
        {
            voiceLanguage=NormalizeVoice(voiceLanguage);
            waveRefresh.Tick+=delegate { if (voiceWave!=null) voiceWave.InvalidateVisual(); };
            voiceIdle.Tick+=delegate { if (dictation==null) ReleaseDecoder(); };
            StateChanged+=delegate {
                if (WindowState==WindowState.Minimized && dictation!=null) {
                    dictation.Send=false;
                    StopVoice();
                }
            };
            Loaded+=delegate { if (voicePreload && !closing) PrepareDecoder(); };
        }
        LocalSpeech PrepareDecoder()
        {
            voiceIdle.Stop();
            if (decoder==null || decoder.Language!=voiceLanguage || !decoder.Available) {
                ReleaseDecoder();
                decoder=new LocalSpeech(voiceLanguage);
            }
            if (dictation==null) voiceIdle.Start();
            return decoder;
        }
        void ReleaseDecoder()
        {
            voiceIdle.Stop();
            var old=decoder;
            decoder=null;
            if (old!=null) old.Dispose();
        }
        void StartVoice()
        {
            BeginVoice(Microphone.Capture);
        }
        void BeginVoice(Action<WaitHandle,Action<byte[]>> record)
        {
            if (closing || showingPreferences || modalLayer.IsVisible || dictation!=null || input==null) return;
            if (active.Run!=null) { Notice("当前任务结束后可开始听写");return; }
            ClearNotice();
            CloseOverlay();
            var take=new VoiceTake(active,input.SelectionStart,input.SelectionLength,PrepareDecoder());
            voiceIdle.Stop();
            dictation=take;
            DisplayVoiceBar();
            Listen(take,record);
        }
        async void Listen(VoiceTake take,Action<WaitHandle,Action<byte[]>> record)
        {
            try {
                var capture=Task.Factory.StartNew(delegate { take.Capture(record); },
                    CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default);
                var decode=Task.Factory.StartNew(delegate {
                    take.Decode(delegate(string phrase,bool interim) {
                        if (take.Cancelled || Dispatcher.HasShutdownStarted) return;
                        Dispatcher.BeginInvoke(DispatcherPriority.Normal,new Action(delegate {
                            if (closing || take.Cancelled || take!=dictation || active!=take.Owner) return;
                            if (interim && take.Finishing) return;
                            take.Preview=interim?phrase:"";
                            if (!interim) AppendPhrase(take,phrase);
                            UpdateVoiceBar();
                        }));
                    });
                },CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default);
                await Task.WhenAll(capture,decode);
            } catch (Exception) {
                take.EngineError="听写中断，请重新点击麦克风。";
            } finally { take.SignalStop();take.Release(); }
            if (closing || take!=dictation || take.Cancelled) return;
            // Dispatch after the phrase callbacks that were queued before DONE.
            await Dispatcher.InvokeAsync(new Action(delegate { CompleteVoice(take); }),DispatcherPriority.Background);
        }
        static bool WesternWord(char c)
        {
            return (c<0x3000 && Char.IsLetterOrDigit(c)) || c=='_';
        }
        static bool NeedSpace(char a,char b)
        {
            return (WesternWord(a) || a=='.' || a=='!' || a=='?' || a==',' || a==';' || a==':') && WesternWord(b);
        }
        static void AppendPhrase(VoiceTake take,string phrase)
        {
            string text=phrase.Trim();
            if (text.Length==0) return;
            if (take.Text.Length!=0 && NeedSpace(take.Text[take.Text.Length-1],text[0])) take.Text.Append(' ');
            take.Text.Append(text);
            if (take.Text.Length+take.Original.Length-take.Length>=20000) {
                take.LimitReached=true;
                take.Send=false;
                take.Finishing=true;
                take.SignalStop();
            }
        }
        void StopVoice() { FinishVoice(false); }
        void FinishVoice(bool send)
        {
            var take=dictation;
            if (take==null || take.Finishing) return;
            take.Finishing=true;
            take.Send=send;
            take.SignalStop();
            UpdateVoiceBar();
        }
        void CancelVoice()
        {
            var take=dictation;
            if (take==null) return;
            dictation=null;
            take.Cancelled=true;
            take.SignalStop();
            waveRefresh.Stop();
            ReleaseDecoder();
            if (closing) return;
            DisplayVoiceBar();
            if (active==take.Owner && !showingPreferences && input!=null && input.Text==take.Original) {
                input.Focus();input.Select(take.Start,take.Length);
            }
        }
        void CompleteVoice(VoiceTake take)
        {
            if (closing || take.Cancelled || dictation!=take) return;
            dictation=null;
            DisplayVoiceBar();
            if (take.EngineError!="" || !voicePreload) ReleaseDecoder();
            else voiceIdle.Start();
            if (active!=take.Owner || showingPreferences || input==null) return;
            string error=take.CaptureError!=""?take.CaptureError:take.EngineError;
            string spoken=take.Text.ToString().Trim();
            bool changed=active.Draft!=take.Original || input.Text!=take.Original;
            if (spoken=="") {
                if (!changed) { input.Focus();input.Select(take.Start,take.Length); }
                Notice(error!=""?error:"没有听清，请靠近麦克风再试一次");
                return;
            }
            int start=changed?input.Text.Length:take.Start;
            int length=changed?0:take.Length;
            string before=input.Text.Substring(0,start),after=input.Text.Substring(start+length);
            if (before.Length!=0 && NeedSpace(before[before.Length-1],spoken[0])) spoken=" "+spoken;
            if (after.Length!=0 && NeedSpace(spoken[spoken.Length-1],after[0])) spoken+=" ";
            int available=input.MaxLength-before.Length-after.Length;
            if (spoken.Length>available) {
                int limit=Math.Max(0,available);
                if (limit>0 && Char.IsHighSurrogate(spoken[limit-1])) limit--;
                spoken=spoken.Substring(0,limit);
                take.LimitReached=true;
            }
            input.Focus();
            if (spoken.Length!=0) {
                input.Select(start,length);
                input.SelectedText=spoken;
                input.Select(start+spoken.Length,0);
                int line=input.GetLineIndexFromCharacterIndex(input.CaretIndex);
                if (line>=0 && line<input.LineCount) input.ScrollToLine(line);
            }
            if (take.LimitReached) { Notice("已到输入长度上限，请检查文字后分段发送");return; }
            if (error!="") { Notice(error);return; }
            if (changed) { Notice("草稿有变化，听写内容已附在末尾，请检查后发送");return; }
            if (take.Send && !modalLayer.IsVisible && menuLayer==null && WindowState!=WindowState.Minimized)
                Submit();
        }
        void ShutDownVoice()
        {
            CancelVoice();
            ReleaseDecoder();
            waveRefresh.Stop();
        }
    }
}
