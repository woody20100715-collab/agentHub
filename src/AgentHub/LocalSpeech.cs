using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using IOPath=System.IO.Path;

namespace AgentHub
{
    internal partial class Desk
    {
        // One worker stays warm between recordings. Only its background consumer
        // touches the pipes. The microphone never waits for model inference.
        sealed class LocalSpeech : IDisposable
        {
            readonly object gate=new object();
            readonly TaskJob job=new TaskJob();
            readonly Task load;
            readonly string directory;
            public readonly string Language;
            Process child;
            BinaryWriter writer;
            StreamReader reader;
            volatile bool retired;
            public volatile bool Ready;
            public string Failure="";
            public static string Location {
                get { return IOPath.Combine(IOPath.GetDirectoryName(typeof(Desk).Assembly.Location),"voice"); }
            }
            public LocalSpeech(string language)
            {
                Language=language;
                directory=Location;
                load=Task.Run(new Action(LaunchWorker));
            }
            public bool Available {
                get {
                    lock (gate) {
                        return !retired && (!load.IsCompleted || (Ready && child!=null && !child.HasExited));
                    }
                }
            }
            void LaunchWorker()
            {
                try {
                    if (!Environment.Is64BitOperatingSystem) {
                        Failure="离线听写需要 64 位 Windows。";return;
                    }
                    var exe=IOPath.Combine(directory,"VoiceDecoder.exe");
                    var files=FastVoice(Language)?new[]{"sense-voice-small.int8.onnx","sense-tokens.txt"}:
                        new[]{"encoder.onnx","decoder.onnx","tokens.txt"};
                    var required=new[]{"VoiceDecoder.exe","sherpa-onnx-c-api.dll","onnxruntime.dll","silero_vad.onnx"};
                    foreach (var item in System.Linq.Enumerable.Concat(required,files)) {
                        if (!File.Exists(IOPath.Combine(directory,item))) {
                            Failure="听写文件不完整，请将 voice 文件夹和主程序一起解压。";return;
                        }
                    }
                    var info=new ProcessStartInfo {
                        FileName=exe,WorkingDirectory=directory,Arguments="--dictation "+Language,
                        UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,
                        RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
                        StandardOutputEncoding=new UTF8Encoding(false)
                    };
                    CleanEnvironment(info);
                    var process=Process.Start(info);
                    if (process==null) throw new IOException();
                    lock (gate) {
                        if (retired) { Terminate(process);return; }
                        child=process;
                        if (!job.Attach(process)) throw new IOException();
                        process.ErrorDataReceived+=delegate { };
                        process.BeginErrorReadLine();
                        reader=process.StandardOutput;
                        writer=new BinaryWriter(process.StandardInput.BaseStream);
                    }
                    if (ReadResponse(45000)!="READY") throw new InvalidDataException();
                    Ready=true;
                } catch (Exception) {
                    if (!retired) Failure="离线识别引擎启动失败，请检查 voice 文件夹是否完整。";
                    Dispose();
                }
            }
            string ReadResponse(int timeout)
            {
                var line=reader.ReadLineAsync();
                if (!line.Wait(timeout)) throw new TimeoutException();
                if (line.Result==null) throw new EndOfStreamException();
                return line.Result;
            }
            void Exchange(byte[] frame,bool live,Action<string,bool> onText)
            {
                const int PreviewFlag=1024;
                writer.Write(frame==null?0:frame.Length/2+(live?PreviewFlag:0));
                if (frame!=null) writer.Write(frame);
                writer.Flush();
                for (;;) {
                    string response=ReadResponse(30000);
                    if (response==(frame==null?"DONE":"OK")) return;
                    bool interim=response.StartsWith("LIVE ",StringComparison.Ordinal);
                    if (!interim && !response.StartsWith("TEXT ",StringComparison.Ordinal)) throw new InvalidDataException();
                    string text=Encoding.UTF8.GetString(Convert.FromBase64String(response.Substring(5))).Trim();
                    onText(text,interim);
                }
            }
            public void Consume(BlockingCollection<byte[]> frames,Func<bool> cancelled,WaitHandle stop,Action<string,bool> onText)
            {
                load.GetAwaiter().GetResult();
                if (cancelled()) return;
                if (!Ready) throw new IOException(Failure);
                bool fast=FastVoice(Language);
                foreach (var frame in frames.GetConsumingEnumerable()) {
                    if (cancelled()) return;
                    Exchange(frame,fast && frames.Count==0 && !stop.WaitOne(0),onText);
                }
                if (!cancelled()) Exchange(null,false,onText);
            }
            static void Terminate(Process process)
            {
                if (process==null) return;
                try { if (!process.HasExited) process.Kill(); } catch (Exception) { }
                process.Dispose();
            }
            public void Dispose()
            {
                lock (gate) {
                    if (retired) return;
                    retired=true;
                    job.Dispose();
                    Terminate(child);
                    child=null;
                }
            }
        }

        sealed class VoiceTake
        {
            public readonly Session Owner;
            public readonly string Original;
            public readonly int Start,Length;
            public readonly StringBuilder Text=new StringBuilder();
            public string Preview="";
            public readonly LocalSpeech Engine;
            public readonly SoundTrace Trace=new SoundTrace();
            public bool Finishing,Send,LimitReached;
            public volatile bool Cancelled;
            public string CaptureError="",EngineError="";
            readonly ManualResetEvent stop=new ManualResetEvent(false);
            readonly BlockingCollection<byte[]> frames=new BlockingCollection<byte[]>(1024);
            readonly object gate=new object();
            bool disposed;

            public VoiceTake(Session session,int start,int length,LocalSpeech engine)
            {
                Owner=session;Original=session.Draft;Start=start;Length=length;Engine=engine;
            }
            public void SignalStop()
            {
                lock (gate) { if (!disposed) stop.Set(); }
            }
            public void Capture(Action<WaitHandle,Action<byte[]>> record)
            {
                try {
                    record(stop,delegate(byte[] data) {
                        if (Cancelled) return;
                        if (data.Length==0 || data.Length>1024 || data.Length%2!=0) throw new InvalidDataException();
                        Trace.Push(data);
                        if (!frames.TryAdd(data)) throw new IOException("识别积压过多，已停止录音。请分段听写。");
                    });
                } catch (IOException ex) { CaptureError=ex.Message; }
                  catch (Exception) { CaptureError="无法录音，请检查 Windows 麦克风权限和默认输入设备。"; }
                finally { frames.CompleteAdding(); }
            }
            public void Decode(Action<string,bool> accept)
            {
                try { Engine.Consume(frames,()=>Cancelled,stop,accept); }
                catch (Exception ex) {
                    if (!Cancelled) {
                        EngineError=Engine.Failure!=""?Engine.Failure:
                            ex is TimeoutException?"本地语音识别超时，请重试。":"听写引擎已中断，请重新点击麦克风。";
                        SignalStop();
                    }
                }
            }
            public void Release()
            {
                lock (gate) { disposed=true;stop.Dispose();frames.Dispose(); }
            }
        }
    }
}
