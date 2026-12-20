using System;
namespace Prism
{
    sealed partial class Scene
    {
        void Threads(double time,ref Orbit orbit)
        {
            if(time>3.92 || time<.012) return;
            var random=new Random(103);
            for(int lane=0;lane<38;lane++){
                bool warm=lane%2==0;
                double side=random.NextDouble();
                double phase=Tau*random.NextDouble();
                double band=random.NextDouble();
                double rotation=random.NextDouble();
                double finish=2.68+.44*rotation;
                double release=Ease(finish-.21,finish+.43,time);
                double strength=(1-Ease(finish-.05,finish+.37,time))*Ease(0,.34,time);
                double trackHead=orbit.Front-.025-.048*rotation;
                double bright=.095+.35*Math.Pow(band,5);
                if(lane<=3) {bright=.48;side=lane<2?.51:.14;trackHead=orbit.Front+.004;}
                GlowPoint dot=new GlowPoint { Warm=warm,Branch=side,Field=band,Width=0,Height=0 };
                var color=warm?ColorEnergy.Lerp(amber,pearl,rotation*.54):ColorEnergy.Lerp(blue,silver,rotation*.66);
                var core=ColorEnergy.Lerp(color,white,.42);
                int count=2550;
                double priorX=0,priorY=0;
                double arcHead=.52+.41*Sine(phase+time*1.58);
                for(int sample=0;sample<count;sample++){
                    double position=sample/(double)count;
                    if(position>trackHead+.08 && orbit.Transfer<.001) break;
                    double across,down,depth,level;
                    Path(ref dot,ref orbit,time,position,out across,out down,out depth,out level);
                    if(release>0) {
                        double angle=release*1.69;
                        double newX=(across*Cosine(angle)-down*Sine(angle))*(1-release*.86);
                        down=(across*Sine(angle)+down*Cosine(angle))*(1-release*.86);
                        across=newX;
                    }
                    double dx=across-priorX,dy=down-priorY;
                    priorX=across;priorY=down;
                    if(sample==0 || across>991 || across<-991 || down>559 || down<-559) continue;
                    double distance=Math.Sqrt(dx*dx+dy*dy);
                    double trace=Ease(-.005,.01,trackHead-position)*(1-Ease(.04,.44,trackHead-position));
                    double winding=Bell((position-arcHead)/.19);
                    double close=Mix(trace,winding,orbit.Transfer);
                    double fade=Ease(0,.04,position)*(1-Ease(.94,1,position));
                    double energy=level*bright*strength*fade*(.2+.8*close)*distance;
                    double blur=.39+Math.Max(0,Math.Abs(depth)-120)*.0019;
                    double pulse=Mix(Bell((position-trackHead+.009)/.017),Bell((position-arcHead)/.035),orbit.Transfer);
                    if(energy>.0001) {
                        Spark(across,down,blur,color*(energy*(1+3.22*pulse)));
                        if(lane<4) Spark(across,down,2.65,core*(energy*(.74+3.80*pulse)));
                    }
                    double headPosition=Mix(trackHead-.009,arcHead,orbit.Transfer);
                    if (lane<2 && sample==(int)(count*headPosition) && headPosition>0 && headPosition<1)
                        Glint(across,down,1.17+orbit.Transfer*.23,fade*strength*(.65+1.60*close),core);
                }
            }
        }
    }
}
