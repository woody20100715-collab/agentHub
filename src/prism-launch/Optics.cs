using System;
using System.IO;
using System.Runtime.CompilerServices;

namespace Prism
{
    struct ColorEnergy
    {
        public float Red, Green, Blue;
        public ColorEnergy(double red,double green,double blue)
        {
            Red=(float)red; Green=(float)green; Blue=(float)blue;
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ColorEnergy operator*(ColorEnergy color,double strength)
        {
            float amount=(float)strength;
            color.Red*=amount; color.Green*=amount; color.Blue*=amount;
            return color;
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ColorEnergy operator+(ColorEnergy first,ColorEnergy second)
        {
            first.Red+=second.Red; first.Green+=second.Green; first.Blue+=second.Blue;
            return first;
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ColorEnergy Lerp(ColorEnergy left,ColorEnergy right,double amount)
        {
            return left*(1-amount)+right*amount;
        }
    }

    sealed partial class Scene
    {
        internal const int Width=1920, Height=1080;
        const int Count=Width*Height;
        const double Tau=Math.PI*2;
        const double CenterX=Width*.5,CenterY=Height*.5;
        const int Padding=64;
        const int BloomWidth=Width/4,BloomHeight=Height/4;
        const int GlowCount=BloomWidth*BloomHeight;
        static readonly ColorEnergy amber=new ColorEnergy(1.0,.43,.155);
        static readonly ColorEnergy gold=new ColorEnergy(1.0,.695,.385);
        static readonly ColorEnergy pearl=new ColorEnergy(1,.91,.79);
        static readonly ColorEnergy ice=new ColorEnergy(.50,.75,1.0);
        static readonly ColorEnergy silver=new ColorEnergy(.82,.92,1.0);
        static readonly ColorEnergy azure=new ColorEnergy(.105,.405,1.0);
        static readonly ColorEnergy blue=new ColorEnergy(.17,.50,1.0);
        static readonly ColorEnergy white=new ColorEnergy(1,1,1);
        readonly ColorEnergy[] layer=new ColorEnergy[Count];
        readonly ColorEnergy[] flame=new ColorEnergy[GlowCount];
        readonly ColorEnergy[] blurTemp=new ColorEnergy[GlowCount];
        readonly ColorEnergy[] halo=new ColorEnergy[GlowCount];
        readonly ColorEnergy[] mist=new ColorEnergy[GlowCount];
        readonly ColorEnergy[] radiance=new ColorEnergy[GlowCount];
        static readonly float[] falloff=MakeFalloff();
        static readonly float[] tone=MakeTone();
        static readonly Lazy<byte[][]> desktop=new Lazy<byte[][]>(ReadDesktop);
        static readonly float[] noise=MakeNoise();
        public readonly byte[] Pixels=new byte[Count*3];

        static float[] MakeNoise()
        {
            var random=new Random(704);
            float[] grain=new float[Count+65536];
            for(int index=0;index<grain.Length;index++) grain[index]=(float)(random.NextDouble()+random.NextDouble()-1);
            return grain;
        }
        static byte[][] ReadDesktop()
        {
            var stages=new byte[5][];
            int level=0;
            foreach(var radius in new int[]{30,14,6,2,0}) {
                stages[level]=File.ReadAllBytes("assets/home"+radius+".bin");
                if (stages[level].Length!=Count*3) throw new InvalidDataException();
                level++;
            }
            return stages;
        }
        static float[] MakeFalloff()
        {
            var table=new float[8193];
            for(int index=0;index<table.Length;index++) table[index]=(float)Math.Exp(-index/1024.0);
            return table;
        }
        static float[] MakeTone()
        {
            float[] output=new float[65537];
            for(int index=0;index<output.Length;index++) {
                double intensity=index/8192.0;
                output[index]=(float)(255*Math.Pow(1.0-Math.Exp(-intensity),.65));
            }
            return output;
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static double Limit(double value) {return value<=0?0:value>=1?1:value;}
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static double Ease(double from,double to,double value)
        {
            double progress=Limit((value-from)/(to-from));
            return progress*progress*(3-2*progress);
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static double Mix(double from,double to,double value) {return from+(to-from)*value;}
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static double Bell(double distance) {return Math.Exp(-distance*distance);}
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static double Sine(double value) { return Math.Sin(value); }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static double Cosine(double value) { return Math.Cos(value); }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static void Add(ColorEnergy[] buffer,int index,ColorEnergy color,float weight)
        {
            buffer[index].Red+=color.Red*weight;
            buffer[index].Green+=color.Green*weight;
            buffer[index].Blue+=color.Blue*weight;
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void Sample(double across,double down,ColorEnergy energy)
        {
            double localX=CenterX+across,localY=CenterY+down;
            if(localX<0 || localY<0 || localX>=Width-1 || localY>=Height-1) return;
            int left=(int)localX,top=(int)localY;
            int baseIndex=top*Width+left;
            float weightX=(float)(localX-left),weightY=(float)(localY-top);
            Add(layer,baseIndex,energy,(1-weightX)*(1-weightY));
            Add(layer,baseIndex+1,energy,weightX*(1-weightY));
            Add(layer,baseIndex+Width,energy,(1-weightX)*weightY);
            Add(layer,baseIndex+Width+1,energy,weightX*weightY);
        }
        void Spark(double across,double down,double radius,ColorEnergy energy)
        {
            if(radius<.54) {Sample(across,down,energy);return;}
            across+=CenterX; down+=CenterY;
            if(across < -Padding || across>=Width+Padding || down < -Padding || down>=Height+Padding) return;
            double cutoff=radius*2.95;
            int startX=Math.Max(0,(int)(across-cutoff));
            int endX=Math.Min(Width-1,(int)(across+cutoff));
            int startY=Math.Max(0,(int)(down-cutoff));
            int endY=Math.Min(Height-1,(int)(down+cutoff));
            double inverse=512.0/(radius*radius);
            double total=1.0/(radius*radius*Tau);
            ColorEnergy source=energy*total;
            for(int row=startY;row<=endY;row++) {
                double distanceY=row-down;
                double valueY=distanceY*distanceY*inverse;
                int location=row*Width+startX;
                for(int column=startX;column<=endX;column++,location++) {
                    double distanceX=column-across;
                    int weight=(int)(distanceX*distanceX*inverse+valueY);
                    if (weight<8192) Add(layer,location,source,falloff[weight]);
                }
            }
        }
        void Glint(double across,double down,double size,double power,ColorEnergy color)
        {
            if(power<.002) return;
            var light=color*power;
            Spark(across,down,Math.Max(.66,size*1.3),light*(30*size*size));
            Spark(across,down,size*4.0,light*(33*size*size));
            Spark(across,down,size*11.0,light*(35*size*size));
            int extent=(int)(size*31);
            for(int offset=-extent;offset<=extent;offset++) {
                double radius=Math.Abs(offset)/size;
                double horizontal=.82*Bell(radius/5.5)+.16*Bell(radius/18);
                double vertical=.62*Bell(radius/4.0)+.11*Bell(radius/10);
                Sample(across+offset,down+offset*.06,light*horizontal);
                Sample(across-offset*.06,down+offset,light*vertical);
            }
        }
        static void BoxFilter(ColorEnergy[] source,ColorEnergy[] target,ColorEnergy[] swap,int radius)
        {
            float scale=1f/(2*radius+1);
            for(int row=0;row<BloomHeight;row++) {
                int from=row*BloomWidth,limit=from+BloomWidth;
                ColorEnergy value=new ColorEnergy();
                for(int pixel=from-radius;pixel<limit;pixel++) {
                    int add=pixel+radius,remove=pixel-radius-1;
                    if(add<limit) value+=source[add];
                    if(remove>=from) value+=source[remove]*(-1);
                    if(pixel>=from) swap[pixel]=value*scale;
                }
            }
            for(int column=0;column<BloomWidth;column++) {
                ColorEnergy value=new ColorEnergy();
                for(int row=-radius;row<BloomHeight;row++) {
                    int pixel=column+row*BloomWidth;
                    if(row+radius<BloomHeight) value+=swap[pixel+radius*BloomWidth];
                    if(row>radius) value+=swap[pixel-(radius+1)*BloomWidth]*(-1);
                    if(row>=0) target[pixel]=value*scale;
                }
            }
        }
        void Bloom()
        {
            for(int row=0;row<BloomHeight;row++) {
                int index=row*BloomWidth;
                for(int column=0;column<BloomWidth;column++,index++) {
                    int origin=row*4*Width+column*4;
                    ColorEnergy sum=new ColorEnergy();
                    for(int step=0;step<4;step++,origin+=Width) {
                        sum+=layer[origin]+layer[origin+1]+layer[origin+2]+layer[origin+3];
                    }
                    flame[index]=sum*(1.0/16);
                }
            }
            BoxFilter(flame,halo,blurTemp,1);
            BoxFilter(halo,halo,blurTemp,1);
            BoxFilter(halo,mist,blurTemp,4);
            BoxFilter(mist,mist,blurTemp,5);
            BoxFilter(mist,radiance,blurTemp,15);
            BoxFilter(radiance,radiance,blurTemp,18);
            BoxFilter(radiance,radiance,blurTemp,19);
        }
    }
}
