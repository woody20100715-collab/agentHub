using System;
using System.Diagnostics;
using System.IO;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace Prism
{
    sealed partial class Scene
    {
        const int FilmEnd=450;
        const double Duration=6.65;
        static bool overlay;
        static readonly float[] shade=Vignette();
        static float[] Vignette()
        {
            float[] field=new float[Count];
            int offset=0;
            for(int row=0;row<Height;row++) {
                double vertical=(row-CenterY)*.0014;
                for(int col=0;col<Width;col++,offset++) {
                    double horizontal=(col-CenterX)*.00115;
                    field[offset]=(float)Math.Exp(-2.51*(vertical*vertical+horizontal*horizontal));
                }
            }
            return field;
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static float Display(float strength)
        {
            float address=strength*8192;
            if (address<=0) return 0;
            if (address>=65535) return 255;
            int index=(int)address;
            return tone[index]+(tone[index+1]-tone[index])*(address-index);
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static byte ToByte(float value)
        {
            return value>=255? (byte)255:value<=0?(byte)0:(byte)(value+.5f);
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static ColorEnergy Linear(ColorEnergy low,ColorEnergy high,float weight)
        {
            low.Red+=(high.Red-low.Red)*weight;
            low.Green+=(high.Green-low.Green)*weight;
            low.Blue+=(high.Blue-low.Blue)*weight;
            return low;
        }
        readonly ColorEnergy[] integrated=new ColorEnergy[Count];
        void Integrate(double time)
        {
            double motion=1-Ease(3.13,3.67,time)+Ease(4.93,5.52,time);
            int passes=motion>.04?5:1;
            if(passes>1) Array.Clear(integrated,0,Count);
            for(int pass=0;pass<passes;pass++){
                double exposure=passes==1?time:time+motion*(pass-2)/890;
                var orbit=new Orbit(exposure);
                Array.Clear(layer,0,Count);
                Streams(exposure,ref orbit);
                Threads(exposure,ref orbit);
                Depart(exposure,ref orbit);
                if(passes==1) break;
                double weight=pass==2?.40:pass==1 || pass==3?.20:.10;
                for(int index=0;index<Count;index++) integrated[index]+=layer[index]*weight;
            }
            if(passes>1) Array.Copy(integrated,layer,Count);
        }
        void Project(double time)
        {
            float reveal=(float)Ease(5.57,6.58,time);
            float camera=(float)(4.0*Ease(5.48,6.58,time));
            int refocus=Math.Min(3,(int)camera);
            byte[] soft=overlay?null:desktop.Value[refocus],sharp=overlay?null:desktop.Value[refocus+1];
            camera-=refocus;
            float outFade=(float)(1-Ease(6.05,Duration,time));
            float energyScale=(float)(.86-.77*Ease(2.84,3.65,time)+.68*Ease(5.08,5.88,time));
            float background=(float)(.34+.60*Ease(.01,1.59,time)+.28*Bell((time-2.54)/.45)+.33*Bell((time-5.21)/.42));
            int jitter=((int)(time*60)*3371)%65536;
            for(int index=0;index<GlowCount;index++){
                float lift=energyScale*(.97f-.46f*reveal);
                flame[index]=halo[index]*(.41f*lift)+mist[index]*(.53f*lift)+radiance[index]*(1.16f*lift);
            }
            for(int row=0;row<Height;row++){
                float sourceY=(row-1.5f)*.25f;
                int lowY=Math.Max(0,(int)sourceY);
                int highY=Math.Min(BloomHeight-1,lowY+1);
                int offset=row*Width;
                float vertical=Math.Max(0,sourceY-lowY);
                for(int col=0;col<Width;col++,offset++){
                    float sourceX=(col-1.5f)*.25f;
                    int lowX=Math.Max(0,(int)sourceX);
                    int highX=Math.Min(BloomWidth-1,lowX+1);
                    float horizontal=Math.Max(0,sourceX-lowX);
                    ColorEnergy upper=Linear(flame[lowY*BloomWidth+lowX],flame[lowY*BloomWidth+highX],horizontal);
                    ColorEnergy lower=Linear(flame[highY*BloomWidth+lowX],flame[highY*BloomWidth+highX],horizontal);
                    ColorEnergy exposed=layer[offset]+Linear(upper,lower,vertical);
                    float ambient=shade[offset]*background;
                    float grain=(noise[offset]*1.04f+noise[offset+jitter]*.47f)*(overlay?.28f:1f);
                    float red=(3.2f+6.7f*ambient+grain)*(1-reveal);
                    float green=(4.1f+8.8f*ambient+grain)*(1-reveal);
                    float blueValue=(7.5f+13.9f*ambient+grain)*(1-reveal);
                    int start=offset*3;
                    if(!overlay && reveal>0) {
                        red+=(soft[start]+camera*(sharp[start]-soft[start]))*reveal;
                        green+=(soft[start+1]+camera*(sharp[start+1]-soft[start+1]))*reveal;
                        blueValue+=(soft[start+2]+camera*(sharp[start+2]-soft[start+2]))*reveal;
                    }
                    Pixels[start]=ToByte(red+(1-red/255f)*Display(exposed.Red)*outFade);
                    Pixels[start+1]=ToByte(green+(1-green/255f)*Display(exposed.Green)*outFade);
                    Pixels[start+2]=ToByte(blueValue+(1-blueValue/255f)*Display(exposed.Blue)*outFade);
                }
            }
        }
        public void Render(double time)
        {
            if (time>=Duration) {
                if(overlay) Array.Clear(Pixels,0,Pixels.Length);
                else Array.Copy(desktop.Value[4],Pixels,Pixels.Length);
                return;
            }
            Integrate(time);
            var orbit=new Orbit(time);
            Distant(time,ref orbit);
            Echoes(time,ref orbit);
            Afterglow(time);
            Mark(time,ref orbit);
            double meet=Bell((time-.612)/.074);
            if(meet>.0001) {
                double line=-31+215*(time-.612);
                Glint(0,line,1.75,meet*2.0,pearl);
                Spark(0,line,24,pearl*(meet*330));
                Spark(0,line,49,ice*(meet*530));
            }
            Bloom();
            Project(time);
        }
        static void Main(string[] options)
        {
            CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
            if(options.Length>0 && options[0]=="overlay") {
                overlay=true;
                options=new string[]{"0",((int)Math.Ceiling(Duration*60)).ToString()};
            }
            var stopwatch=Stopwatch.StartNew();
            int concurrency=Math.Min(6,Math.Max(1,Environment.ProcessorCount/3));
            if(options.Length>0 && options[0]=="frames") {
                Directory.CreateDirectory("frames");
                var view=new Scene();
                for(int arg=1;arg<options.Length;arg++) {
                    double seconds=double.Parse(options[arg],CultureInfo.InvariantCulture);
                    view.Render(seconds);
                    File.WriteAllBytes("frames/"+options[arg]+".rgb",view.Pixels);
                }
            } else {
                var workers=new Scene[concurrency];
                for(int index=0;index<concurrency;index++) workers[index]=new Scene();
                int first=options.Length>0?int.Parse(options[0]):0;
                int end=options.Length>1?int.Parse(options[1]):FilmEnd;
                using (Stream stream=Console.OpenStandardOutput()){
                    for(int group=first;group<end;group+=concurrency){
                        int count=Math.Min(concurrency,end-group);
                        Parallel.For(0,count,position=>workers[position].Render((group+position)/60.0));
                        for(int slot=0;slot<count;slot++) stream.Write(workers[slot].Pixels,0,Count*3);
                        if (group%60==0) Console.Error.WriteLine("Frame "+group+" of "+end);
                    }
                }
            }
            Console.Error.WriteLine("Rendered in "+stopwatch.Elapsed.TotalSeconds.ToString("0.00")+" seconds");
        }
    }
}
