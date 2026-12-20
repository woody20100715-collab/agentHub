using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Prism
{
    sealed partial class Scene
    {
        const int ShapeScale=3, ShapeWidth=460*ShapeScale, ShapeHeight=408*ShapeScale;
        static readonly byte[] shape=File.ReadAllBytes("assets/shape.bin");
        static readonly SurfacePixel[] surface=MakeSurface();
        static readonly GlowPoint[] mainCloud=Seeds(115000);
        static readonly GlowPoint[] satellites=Seeds(31500,91);
        static readonly GlowPoint[] air=Seeds(5200,168);
        struct GlowPoint
        {
            public double TargetX,TargetY,Position,Density,Angle,Width,Height,Speed,Phase,Energy;
            public double Field,Branch,Shade,Sharpness,Variation,Spin,Loft,Flow;
            public bool Warm,Flare;
        }
        static double Gaussian(Random generator)
        {
            return Math.Sqrt(-2*Math.Log(1-generator.NextDouble()))*Cosine(Tau*generator.NextDouble());
        }
        static GlowPoint[] Seeds(int count,int seed=17)
        {
            var random=new Random(seed);
            var data=new GlowPoint[count];
            for(int index=0;index<count;index++) {
                int pixel;
                do {pixel=random.Next(shape.Length);} while(shape[pixel]<128);
                double horizontal=(pixel%ShapeWidth+random.NextDouble())/ShapeScale-230;
                double vertical=(pixel/ShapeWidth+random.NextDouble())/ShapeScale-204;
                double fraction=random.NextDouble();
                double variation=random.NextDouble();
                double side=random.NextDouble();
                double strength=random.NextDouble();
                double strand=random.Next(24)/23.0;
                bool warm=random.NextDouble()<.433;
                double extended=1.0+6*Math.Pow(fraction,7);
                double bright=.04+.71*Math.Pow(strength,5)+3.9*Math.Pow(strength,54);
                data[index]=new GlowPoint {
                    TargetX=horizontal, TargetY=vertical, Position=random.NextDouble(),Density=fraction,
                    Angle=random.NextDouble()*Tau, Speed=.72+random.NextDouble()*.60,
                    Width=Gaussian(random)*extended, Height=Gaussian(random)*extended, Phase=random.NextDouble()*Tau,
                    Energy=bright, Field=side, Branch=strand, Shade=random.NextDouble(), Sharpness=random.NextDouble(),
                    Variation=variation, Spin=Gaussian(random), Loft=Gaussian(random), Flow=random.NextDouble(),
                    Warm=warm, Flare=strength>.99945
                };
            }
            return data;
        }
        struct Orbit
        {
            public double Transfer,Radius,Pitch,Slope,CosTilt,SinTilt,Rotation,Collapse;
            public double Expansion,Front,Phase,Focus,Scale;
            public Orbit(double time)
            {
                Transfer=Ease(1.08,2.24,time);
                Radius=405-48*Ease(1.55,2.63,time)-72*Ease(2.6,3.60,time);
                Pitch=.25+.65*Ease(1.42,2.62,time)+.095*Ease(2.50,3.08,time);
                Slope=Math.Sqrt(1-Pitch*Pitch);
                double tilt=-.36+.54*Ease(1.40,3.16,time);
                CosTilt=Cosine(tilt);
                SinTilt=Sine(tilt);
                Collapse=Ease(2.35,3.50,time);
                Rotation=1.2+time*1.27+1.06*Collapse;
                Expansion=1-Ease(2.05,3.19,time);
                Front=.033+1.13*Ease(-.12,1.57,time);
                Phase=time*2.18;
                Focus=56+166*Sine(time*1.75)-145*Ease(.82,1.8,time);
                Scale=1.041-.041*Ease(3.42,4.86,time);
            }
        }

        static void Path(ref GlowPoint point,ref Orbit trajectory,double time,double position,
                         out double across,out double down,out double depth,out double level)
        {
            double direction=point.Warm?-1:1;
            double side=point.Branch-.5;
            double wavelength=position*Tau;
            double head=trajectory.Front-position;
            double envelope=Ease(-.09,.03,head)*(1-.62*Ease(.25,1.04,head));
            double radial=0,vertical=0,distance=0;
            if (trajectory.Transfer<1) {
                double path=position*2-1;
                double acrossLane=path*1110;
                double phase=wavelength*1.22-trajectory.Phase*1.04+1.16+direction*.39;
                double weave=Sine(phase*.90+side*.76);
                double sweep=Sine(phase-1.4+side*1.05);
                double fold=Cosine(phase*.60+.8+point.Field*1.2);
                double width=(.78+.34*fold)*(.66+.38*Ease(.02,.42,head));
                double field=point.Field-.50;
                double distortion=point.Width*3.5+point.Height*2;
                double spread=(side*118+field*12)*width;
                double yWave=138*weave+side*65*Cosine(phase*1.65)+27*sweep;
                double ridge=48*Sine(wavelength*.49+trajectory.Phase*.52+side-2.4);
                radial=direction*acrossLane;
                vertical=direction*(-acrossLane*.125+yWave+ridge+spread+distortion+(point.Warm?12:0));
                distance=260*Cosine(phase*.81-.52)+160*side+point.Height*12;
            }
            double aRing=0,bRing=0,zRing=0;
            if(trajectory.Transfer>0) {
                double sign=point.Warm?Math.PI:0;
                double angle=sign+(position-.5)*3.97+trajectory.Rotation
                    +.16*Sine(2.0*trajectory.Phase+side*2.5)+side*.45+point.Width*.006;
                double twist=angle*2+sign+trajectory.Phase*.51+side*3.2;
                double cosine=Cosine(angle),sine=Sine(angle);
                double lobe=Cosine(twist);
                double rim=trajectory.Radius+(22+15*trajectory.Expansion)*lobe+
                    (point.Field-.5)*11+side*54+point.Width*2.6;
                double fold=42*Sine(twist)+side*77+point.Height*4.5;
                double orbitalX=rim*cosine,orbitalY=rim*sine*trajectory.Pitch-fold*trajectory.Slope;
                aRing=orbitalX*trajectory.CosTilt-orbitalY*trajectory.SinTilt;
                bRing=orbitalX*trajectory.SinTilt+orbitalY*trajectory.CosTilt-16;
                zRing=rim*sine*trajectory.Slope+fold*trajectory.Pitch;
            }
            depth=Mix(distance,zRing,trajectory.Transfer);
            double focal=1850.0/(1850-depth);
            across=Mix(radial,aRing,trajectory.Transfer)*focal;
            down=Mix(vertical,bRing,trajectory.Transfer)*focal;
            level=Mix(envelope,1.0,trajectory.Transfer);
        }
        static double SettledTime(double across,double down)
        {
            return down>72?3.38+.38*(across+125)/250:
                2.95+.28*(across+125)/250+.17*(down+152)/210;
        }
        static double ExitTime(double across,double down)
        {
            return 4.93+.45*(across+128)/256-.13*(down+159)/315+.075*Sine(.026*down+.016*across);
        }

        void Streams(double time,ref Orbit trajectory)
        {
            if(time>=3.99) return;
            for(int index=0;index<mainCloud.Length;index++) {
                DrawStreamPoint(time,ref mainCloud[index],ref trajectory);
            }
        }

        void DrawStreamPoint(double time,ref GlowPoint point,ref Orbit trajectory)
        {
            double position=point.Position;
            if(time<1.1 && position>trajectory.Front+.09) return;
            double finish=SettledTime(point.TargetX,point.TargetY)+point.Flow*.17+.13*point.Density;
            if(time>finish+.13) return;
            double local=Ease(finish-.94-.23*point.Field,finish,time);
            double across,down,depth,energy;
            Path(ref point,ref trajectory,time,position,out across,out down,out depth,out energy);
            if (energy<.0008) return;
            if(local>0) {
                double spin=local*(1.76+.35*point.Flow);
                double cos=Cosine(spin),sin=Sine(spin);
                double radius=1-local;
                double scatter=21*local*radius;
                double rotX=across*cos-down*sin,rotY=across*sin+down*cos;
                across=radius*rotX+point.TargetX*trajectory.Scale*local+point.Width*scatter;
                down=radius*rotY+point.TargetY*trajectory.Scale*local+point.Height*scatter;
                depth=depth*radius+scatter*point.Loft*7;
            }
            double focus=Math.Abs(depth-trajectory.Focus*(1-local)*.48)*(1-local*.32);
            double blur=Math.Max(0,focus-97)*.0058;
            double size=.335+.31*point.Sharpness+blur;
            double sparkle=.74+.26*Sine(point.Phase+time*(2.6+point.Variation*5.4));
            double filament=.4+.6*Math.Pow(Cosine(point.Branch*11+.65),2);
            double head=trajectory.Front-position;
            double accent=1+3.7*Bell(head/.045)*(1-trajectory.Transfer);
            energy*=point.Energy*(.64+.45*point.Field)*sparkle*filament*accent;
            energy*=Ease(.006,.19,time)*Mix(2.86,2.45,trajectory.Transfer)*(1-.89*Ease(.55,1,local))*(1-Ease(finish-.07,finish+.13,time));
            double hot=Limit(point.Shade*.74+.02+.20*local);
            ColorEnergy color=point.Warm?ColorEnergy.Lerp(amber,pearl,hot):ColorEnergy.Lerp(azure,silver,hot);
            if (point.Flare && blur<.85)
                Glint(across,down,.36+point.Flow*.37,energy*.16,color);
            else Spark(across,down,size,color*energy);
        }
    }
}
