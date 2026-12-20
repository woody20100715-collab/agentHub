using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

[assembly: System.Reflection.AssemblyCopyright("Copyright © 2026 woody20100715-collab. All rights reserved.")]

// Private 64-bit CPU worker. Its only data channel is the parent's anonymous
// pipes. No audio files, device access or network services are used here.
internal static class VoiceDecoder
{
    const string Api="sherpa-onnx-c-api.dll";
    [DllImport(Api,CallingConvention=CallingConvention.Cdecl)]
    static extern IntPtr SherpaOnnxGetVersionStr();
    [DllImport(Api,CallingConvention=CallingConvention.Cdecl)]
    static extern IntPtr SherpaOnnxCreateOfflineRecognizer(ref Config value);
    [DllImport(Api,CallingConvention=CallingConvention.Cdecl)]
    static extern void SherpaOnnxDestroyOfflineRecognizer(IntPtr recognizer);
    [DllImport(Api,CallingConvention=CallingConvention.Cdecl)]
    static extern IntPtr SherpaOnnxCreateOfflineStream(IntPtr recognizer);
    [DllImport(Api,CallingConvention=CallingConvention.Cdecl)]
    static extern void SherpaOnnxDestroyOfflineStream(IntPtr stream);
    [DllImport(Api,CallingConvention=CallingConvention.Cdecl)]
    static extern void SherpaOnnxAcceptWaveformOffline(IntPtr stream,int rate,[In] float[] buffer,int size);
    [DllImport(Api,CallingConvention=CallingConvention.Cdecl)]
    static extern void SherpaOnnxOfflineStreamSetOption(IntPtr stream,string key,string value);
    [DllImport(Api,CallingConvention=CallingConvention.Cdecl)]
    static extern void SherpaOnnxDecodeOfflineStream(IntPtr recognizer,IntPtr stream);
    [DllImport(Api,CallingConvention=CallingConvention.Cdecl)]
    static extern IntPtr SherpaOnnxGetOfflineStreamResult(IntPtr stream);
    [DllImport(Api,CallingConvention=CallingConvention.Cdecl)]
    static extern void SherpaOnnxDestroyOfflineRecognizerResult(IntPtr result);

    // sherpa-onnx v2.0.4, c-api.h. All other models remain zero initialized.
    [StructLayout(LayoutKind.Sequential)]
    struct Whisper {
        public string Encoder, Decoder, Language, Task;
        public int Padding,TokenTime,SegmentTime;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct SenseVoice { public string Model,Language; public int Itn; }
    [StructLayout(LayoutKind.Sequential)]
    struct Canary { public IntPtr Encoder,Decoder,Source,Target; public int Pnc; }
    [StructLayout(LayoutKind.Sequential)]
    struct Nano {
        public IntPtr Encoder,Llm,Embedding,Tokenizer,SystemPrompt,UserPrompt;
        public int Length; public float Temperature,TopP; public int Seed;
        public IntPtr Language; public int Itn; public IntPtr Hotwords;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Qwen {
        public IntPtr Conv,Encoder,Decoder,Tokenizer;
        public int Total,Length; public float Temperature,TopP; public int Seed;
        public IntPtr Hotwords;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Models {
        public IntPtr Encoder,Decoder,Joiner,Paraformer,Nemo;
        public Whisper Whisper;
        public IntPtr Tdnn;
        public string Tokens;
        public int Threads,Debug;
        public string Provider,ModelType;
        public IntPtr Unit,Vocab,Telespeech;
        public SenseVoice Sense;
        public IntPtr Preprocessor,MoonEncoder,MoonDecoder,MoonCache,MoonMerged;
        public IntPtr FireEncoder,FireDecoder,Dolphin,Zipformer;
        public Canary Canary;
        public IntPtr Wenet,Omni,Med;
        public Nano Nano;
        public IntPtr RedCtc;
        public Qwen Qwen;
        public IntPtr CohereEncoder,CohereDecoder,CohereLanguage;
        public int CoherePunctuation,CohereItn;
        public IntPtr Bert,Kaldi;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Config {
        public int Rate,Dimension;
        public Models Models;
        public IntPtr LanguageModel;
        public float Scale;
        public string Method;
        public int Paths;
        public IntPtr Hotwords;
        public float Score;
        public IntPtr Rules,Archives;
        public float Penalty;
        public IntPtr Dict,Lexicon,RuleFsts,Graph;
        public int Active;
    }

    static string ReadUtf8(IntPtr value)
    {
        if (value==IntPtr.Zero) return "";
        int count=0;
        while (count<65536 && Marshal.ReadByte(value,count)!=0) count++;
        if (count==65536) throw new InvalidDataException();
        byte[] bytes=new byte[count];
        Marshal.Copy(value,bytes,0,count);
        return Encoding.UTF8.GetString(bytes).Trim();
    }
    static string Transcribe(IntPtr recognizer,float[] samples,string language)
    {
        IntPtr stream=SherpaOnnxCreateOfflineStream(recognizer);
        if (stream==IntPtr.Zero) throw new InvalidDataException();
        try {
            if (!String.IsNullOrEmpty(language)) SherpaOnnxOfflineStreamSetOption(stream,"language",language);
            SherpaOnnxOfflineStreamSetOption(stream,"max_tokens_per_second","12");
            SherpaOnnxAcceptWaveformOffline(stream,16000,samples,samples.Length);
            SherpaOnnxDecodeOfflineStream(recognizer,stream);
            var result=SherpaOnnxGetOfflineStreamResult(stream);
            if (result==IntPtr.Zero) throw new InvalidDataException();
            try { return ReadUtf8(Marshal.ReadIntPtr(result)); }
            finally { SherpaOnnxDestroyOfflineRecognizerResult(result); }
        } finally { SherpaOnnxDestroyOfflineStream(stream); }
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Detector {
        public string Model;
        public float Threshold,MinSilence,MinSpeech;
        public int Window;
        public float MaxSpeech;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct VadConfig {
        public Detector Silero;
        public int Rate,Threads;
        public string Provider;
        public int Debug;
        public Detector Ten;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Segment { public long Start; public IntPtr Data; public int Count; }

    [DllImport(Api,CallingConvention=CallingConvention.Cdecl)]
    static extern IntPtr SherpaOnnxCreateVoiceActivityDetector(ref VadConfig config,float seconds);
    [DllImport(Api,CallingConvention=CallingConvention.Cdecl)]
    static extern void SherpaOnnxDestroyVoiceActivityDetector(IntPtr detector);
    [DllImport(Api,CallingConvention=CallingConvention.Cdecl)]
    static extern void SherpaOnnxVoiceActivityDetectorAcceptWaveform(IntPtr detector,[In] float[] buffer,int count);
    [DllImport(Api,CallingConvention=CallingConvention.Cdecl)]
    static extern int SherpaOnnxVoiceActivityDetectorDetected(IntPtr detector);
    [DllImport(Api,CallingConvention=CallingConvention.Cdecl)]
    static extern int SherpaOnnxVoiceActivityDetectorEmpty(IntPtr detector);
    [DllImport(Api,CallingConvention=CallingConvention.Cdecl)]
    static extern IntPtr SherpaOnnxVoiceActivityDetectorFront(IntPtr detector);
    [DllImport(Api,CallingConvention=CallingConvention.Cdecl)]
    static extern void SherpaOnnxDestroySpeechSegment(IntPtr segment);
    [DllImport(Api,CallingConvention=CallingConvention.Cdecl)]
    static extern void SherpaOnnxVoiceActivityDetectorPop(IntPtr detector);
    [DllImport(Api,CallingConvention=CallingConvention.Cdecl)]
    static extern void SherpaOnnxVoiceActivityDetectorFlush(IntPtr detector);
    [DllImport(Api,CallingConvention=CallingConvention.Cdecl)]
    static extern void SherpaOnnxVoiceActivityDetectorReset(IntPtr detector);

    static Config CreateConfig(string language,bool fast) {
        var models=new Models {Threads=Math.Min(4,Math.Max(1,Environment.ProcessorCount/2)),Provider="cpu"};
        if (fast) {
            models.ModelType="sense_voice";
            models.Tokens="sense-tokens.txt";
            models.Sense=new SenseVoice { Model="sense-voice-small.int8.onnx",Language=language,Itn=1 };
        } else {
            models.ModelType="whisper";
            models.Tokens="tokens.txt";
            models.Whisper=new Whisper {Encoder="encoder.onnx",Decoder="decoder.onnx",Task="transcribe",Language=language};
        }
        return new Config {Rate=16000,Dimension=80,Method="greedy_search",Models=models};
    }
    static void Publish(StreamWriter writer,string text,bool interim) {
        writer.WriteLine((interim?"LIVE ":"TEXT ")+Convert.ToBase64String(Encoding.UTF8.GetBytes(text)));
    }
    sealed class LiveCaption {
        const int Prefix=6*512;
        readonly float[] audio=new float[22*16000];
        readonly Stopwatch clock=new Stopwatch();
        int count,next;

        public void Reset() {
            Array.Clear(audio,0,count);
            count=next=0;
            clock.Reset();
        }
        public void Feed(float[] frame,int speechSamples,bool latest,IntPtr recognizer,StreamWriter output) {
            if (speechSamples==0 && clock.IsRunning) Reset();
            if (speechSamples==0 && count==Prefix) {
                Array.Copy(audio,frame.Length,audio,0,Prefix-frame.Length);
                count-=frame.Length;
            }
            if (count+frame.Length>audio.Length) return;
            Array.Copy(frame,0,audio,count,frame.Length);
            count+=frame.Length;
            if (speechSamples==0) return;
            if (!clock.IsRunning) {
                clock.Start();
                next=16000;
            }
            if (!latest || count<next || clock.ElapsedMilliseconds<700) return;
            var clip=new float[count+3200];
            Array.Copy(audio,0,clip,1280,count);
            var took=Stopwatch.StartNew();
            string text=Transcribe(recognizer,clip,"");
            if (text.Length>0) Publish(output,text,true);
            next=count+Math.Max(16000+count/5,(int)Math.Min(320000,took.ElapsedMilliseconds*64));
            clock.Restart();
        }
    }
    static void Drain(IntPtr detector,IntPtr recognizer,StreamWriter writer) {
        while (SherpaOnnxVoiceActivityDetectorEmpty(detector)==0) {
            var address=SherpaOnnxVoiceActivityDetectorFront(detector);
            if (address==IntPtr.Zero) throw new InvalidDataException();
            float[] audio;
            try {
                var segment=(Segment)Marshal.PtrToStructure(address,typeof(Segment));
                if (segment.Count<1 || segment.Count>28*16000) throw new InvalidDataException();
                // Leave a small margin on either side of cut speech.
                audio=new float[segment.Count+3200];
                Marshal.Copy(segment.Data,audio,1280,segment.Count);
            } finally {
                SherpaOnnxDestroySpeechSegment(address);
                SherpaOnnxVoiceActivityDetectorPop(detector);
            }
            Publish(writer,Transcribe(recognizer,audio,""),false);
        }
    }
    static int Run(IntPtr detector,IntPtr recognizer,bool fast) {
        using (var reader=new BinaryReader(Console.OpenStandardInput()))
        using (var writer=new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false))) {
            writer.AutoFlush=true;
            writer.WriteLine("READY");
            var frame=new float[512];
            var preview=fast?new LiveCaption():null;
            int speechSamples=0;
            while (true) {
                // Each message is 1 to 512 mono PCM samples. Zero drains the
                // final utterance without waiting for an end-of-speech timeout.
                int length=reader.ReadInt32();
                if (length==-1) return 0;
                const int PreviewFlag=1024;
                bool live=length>PreviewFlag;
                if (live) length-=PreviewFlag;
                if (length<0 || length>frame.Length) return 4;
                if (length==0) {
                    SherpaOnnxVoiceActivityDetectorFlush(detector);
                    Drain(detector,recognizer,writer);
                    SherpaOnnxVoiceActivityDetectorReset(detector);
                    if (preview!=null) preview.Reset();
                    speechSamples=0;
                    Array.Clear(frame,0,frame.Length);
                    writer.WriteLine("DONE");
                    continue;
                }
                var data=reader.ReadBytes(length*2);
                if (data.Length!=length*2) return 4;
                for (int i=0;i<length;i++) frame[i]=(short)(data[2*i] | data[2*i+1]<<8)/32768f;
                if (length<frame.Length) Array.Clear(frame,length,frame.Length-length);
                SherpaOnnxVoiceActivityDetectorAcceptWaveform(detector,frame,frame.Length);
                speechSamples=SherpaOnnxVoiceActivityDetectorDetected(detector)!=0 ? speechSamples+frame.Length : 0;
                if (preview!=null) preview.Feed(frame,speechSamples,live,recognizer,writer);
                if (speechSamples>=16000*21) {
                    // Continuous speech without a natural pause must not exceed
                    // Whisper's input limit or the VAD ring buffer.
                    SherpaOnnxVoiceActivityDetectorFlush(detector);
                    if (preview!=null) preview.Reset();
                    speechSamples=0;
                }
                Drain(detector,recognizer,writer);
                writer.WriteLine("OK");
            }
        }
    }
    static int Main(string[] args)
    {
        if (args.Length!=2 || args[0]!="--dictation" || !Console.IsInputRedirected || !Console.IsOutputRedirected) return 1;
        try {
            if (ReadUtf8(SherpaOnnxGetVersionStr()).TrimStart('v')!="2.0.4") return 2;
            string lang=args[1];
            bool fast=Array.IndexOf(new[]{"auto","zh","en","ko","ja","yue"},lang)>=0;
            var config=CreateConfig(lang=="multi" || lang=="auto"?"":lang,fast);
            var vadConfig=new VadConfig {
                Silero=new Detector {Model="silero_vad.onnx",Threshold=.26f,MinSilence=.45f,
                    MinSpeech=.16f,Window=512,MaxSpeech=13f},
                Rate=16000,Threads=1,Provider="cpu"
            };
            IntPtr recognizer=SherpaOnnxCreateOfflineRecognizer(ref config);
            if (recognizer==IntPtr.Zero) return 3;
            try {
                var detector=SherpaOnnxCreateVoiceActivityDetector(ref vadConfig,32f);
                if (detector==IntPtr.Zero) return 3;
                try { return Run(detector,recognizer,fast); }
                finally { SherpaOnnxDestroyVoiceActivityDetector(detector); }
            } finally { SherpaOnnxDestroyOfflineRecognizer(recognizer); }
        } catch (EndOfStreamException) {return 0;}
          catch (Exception) {return 5;}
    }
}
