using System;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AgentHub
{
    internal sealed class OrbitFrames
    {
        internal const int Width=1920,Height=1080,Rate=60,Count=399;
        internal const double Duration=(double)Count/Rate;
        readonly Stream data;
        readonly int[] offsets=new int[Count+1];
        readonly byte[] compressed;
        readonly int[] alpha=new int[256];
        internal readonly int[] Pixels=new int[Width*Height];

        internal OrbitFrames(Stream stream)
        {
            if (stream==null) throw new InvalidDataException("Orbit.frames");
            data=stream;
            int capacity=0;
            using (var header=new BinaryReader(data,System.Text.Encoding.ASCII,true)) {
                if (header.ReadUInt32()!=0x31304841 || header.ReadInt32()!=Width || header.ReadInt32()!=Height ||
                    header.ReadInt32()!=Rate || header.ReadInt32()!=Count) throw new InvalidDataException();
                for (int index=0;index<=Count;index++) {
                    offsets[index]=header.ReadInt32();
                    if (index==0) continue;
                    int length=offsets[index]-offsets[index-1];
                    if (length<=0 || length>Width*Height*4) throw new InvalidDataException();
                    capacity=Math.Max(capacity,length);
                }
                if (offsets[0]!=data.Position || offsets[Count]!=data.Length) throw new InvalidDataException();
            }
            compressed=new byte[capacity];
        }
        internal static double Ease(double start,double end,double time)
        {
            double progress=Math.Max(0,Math.Min(1,(time-start)/(end-start)));
            return progress*progress*(3-2*progress);
        }
        internal void Decode(int index)
        {
            int length=offsets[index+1]-offsets[index];
            data.Position=offsets[index];
            int filled=0;
            while (filled<length) {
                int read=data.Read(compressed,filled,length-filled);
                if (read==0) throw new EndOfStreamException();
                filled+=read;
            }
            using (var input=new MemoryStream(compressed,0,length,false,true)) {
                var decoder=new JpegBitmapDecoder(input,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.None);
                var image=decoder.Frames[0];
                if (image.PixelWidth!=Width || image.PixelHeight!=Height) throw new InvalidDataException();
                var converted=new FormatConvertedBitmap(image,PixelFormats.Pbgra32,null,0);
                converted.CopyPixels(Pixels,Width*4,0);
            }
            double reveal=Ease(5.57,6.58,(double)index/Rate);
            if (reveal>0) Reveal(reveal);
        }
        void Reveal(double reveal)
        {
            for (int level=0;level<alpha.Length;level++)
                alpha[level]=(255-(int)Math.Round((255-level)*reveal))<<24;
            for (int offset=0;offset<Pixels.Length;offset++) {
                int color=Pixels[offset]&0xffffff;
                int brightness=Math.Max(color>>16,Math.Max((color>>8)&255,color&255));
                Pixels[offset]=color|alpha[brightness];
            }
        }
    }
}
