using System;
using System.Collections.Generic;

namespace Prism
{
    sealed partial class Scene
    {
        struct SurfacePixel
        {
            public double Across,Down,Strength,Bevel,NormalX,NormalY,Recess,Ready,Dissolve;
            public bool Type;
        }
        static double DistanceInk(double across,double down,int dx,int dy)
        {
            int column=(int)((across+230)*3+dx);
            int row=(int)((down+204)*3+dy);
            return shape[row*ShapeWidth+column]/255.0;
        }
        static SurfacePixel[] MakeSurface()
        {
            List<SurfacePixel> points=new List<SurfacePixel>();
            for(int row=-175;row<176;row++) {
                for(int column=-145;column<146;column++) {
                    double strength=0;
                    for(int offsetY=-1;offsetY<=1;offsetY++)
                        for(int offsetX=-1;offsetX<=1;offsetX++) strength+=DistanceInk(column,row,offsetX,offsetY)/9;
                    if(strength<.012) continue;
                    double gradientX=0,gradientY=0,bevel=0,depth=0;
                    int[] steps={3,7,11,18,26,38,60};
                    foreach(int distance in steps) {
                        double localX=0,localY=0,occ=0;
                        for(int sample=0;sample<32;sample++) {
                            double angle=sample*Tau/32;
                            double cosine=Cosine(angle),sine=Sine(angle);
                            double ink=DistanceInk(column,row,(int)Math.Round(cosine*distance),(int)Math.Round(sine*distance));
                            localX-=cosine*ink/10;localY-=sine*ink/10;
                            occ+=1-ink;
                        }
                        double weight=distance<7?.32:distance<12?.23:distance<19?.10:distance<28?.06:.03;
                        gradientX+=weight*localX;
                        gradientY+=weight*localY;
                        bevel+=weight*occ/16;
                        depth+=occ/32.0/steps.Length;
                    }
                    points.Add(new SurfacePixel {
                        Across=column,Down=row,Strength=strength,NormalX=gradientX,NormalY=gradientY,
                        Bevel=Limit(bevel),Recess=Limit(depth),Type=row>72,
                        Ready=SettledTime(column,row),Dissolve=ExitTime(column,row)
                    });
                }
            }
            return points.ToArray();
        }
        void Mark(double time,ref Orbit orbit)
        {
            if(time<2.72 || time>5.82) return;
            double firstSweep=Mix(-260,344,Ease(3.57,4.89,time));
            double settle=Ease(3.05,3.92,time);
            for(int index=0;index<surface.Length;index++){
                SurfacePixel point=surface[index];
                double birth=Ease(point.Ready-.075,point.Ready+.28,time);
                double leave=Ease(point.Dissolve-.065,point.Dissolve+.185,time);
                if (birth<.001 || leave>=.999) continue;
                double across=point.Across,down=point.Down;
                double wave=across-.52*down-17;
                double burn=Bell((wave-firstSweep)/15)+.48*Bell((wave-firstSweep+33)/51);
                double transition=Bell((time-point.Ready-.12)/.11)+1.5*Bell((time-point.Dissolve-.019)/.078);
                double opacity=point.Strength*birth*(1-leave);
                double slide=(time-4)*19;
                double studio=down+.49*across+6*Sine(across*.017)+80+slide+point.NormalY*61+point.NormalX*75;
                double chrome=Limit(.43+.37*Sine(across*.016-down*.014+1.04)+.09*point.NormalY);
                double crown=Bell((studio+40)/32);
                double mirror=Bell((studio-14)/22);
                double foot=Bell((studio-62)/43);
                double reflection=1.28+1.32*crown-.84*mirror+.74*foot-.36*point.Recess;
                double rim=1-point.Bevel*.95;
                double spec=Math.Pow(Limit(.44-.61*point.NormalY-.54*point.NormalX),6);
                double highlight=2.46*spec+burn*1.61+3.42*point.Bevel*point.Bevel*point.Bevel;
                var body=ColorEnergy.Lerp(new ColorEnergy(.38,.61,1),new ColorEnergy(1,.841,.616),chrome);
                var color=body*(rim*reflection+.05)+white*(highlight+transition*.57);
                if(point.Type) color=ColorEnergy.Lerp(silver,pearl,Limit(.5+across/285))*(1.94+.29*burn+.38*transition);
                else color=ColorEnergy.Lerp(color,white*(rim*reflection+.11+highlight),.24*settle);
                if(transition>.001) color+=ColorEnergy.Lerp(ice,gold,Limit(across/245+.4))*transition*.9;
                Sample(across*orbit.Scale,down*orbit.Scale,color*opacity);
            }
            double skim=Bell((time-4.047)/.091);
            Glint(-76.4*orbit.Scale,-104.2*orbit.Scale,1.38,1.78*skim,pearl);
            double tip=Bell((time-4.334)/.113);
            Glint(92.4*orbit.Scale,-135.6*orbit.Scale,1.19,1.66*tip,silver);
        }
        void Depart(double time,ref Orbit orbit)
        {
            if(time<4.67 || time>6.73) return;
            for(int index=0;index<mainCloud.Length;index++) {
                var point=mainCloud[index];
                double local=time-ExitTime(point.TargetX,point.TargetY)-point.Flow*.188+.043;
                if(local<-.04 || local>1.31) continue;
                double fly=Limit(local/1.04);
                double launch=fly*fly*(2.2-1.2*fly);
                double spread=fly*(1.12-.12*fly);
                double across=point.TargetX,down=point.TargetY;
                double height=down+42;
                double baseAngle=Math.Atan2(height,across)+point.Spin*.38;
                double angle=baseAngle+.42*Sine(point.Angle+fly*3.26)+.64*fly;
                double reach=launch*(335+point.Field*655);
                double swirl=fly*(31+116*point.Variation);
                double cross=swirl*point.Loft+Sine(4*baseAngle+point.Phase+5*fly)*swirl*.24;
                double speed=point.Speed;
                double offsetX=(Cosine(angle)*reach+point.Width*18*spread+229*launch)*speed;
                double offsetY=(Sine(angle)*reach*.74+point.Height*10*spread-150*spread+cross)*speed;
                double depth=launch*(point.Sharpness-.34)*1390+point.Spin*105*spread;
                double projection=1450/Math.Max(440,1450-depth);
                across=(across*orbit.Scale+offsetX)*projection;
                down=(down*orbit.Scale+offsetY)*projection;
                if (Math.Abs(across)>990 || Math.Abs(down)>578) continue;
                double power=Ease(-.045,.045,local)*(1-Ease(.28+point.Field*.18,1.04+point.Variation*.23,local));
                power*=1-Ease(6.17,6.64,time);
                double size=.38+.30*point.Shade+Math.Abs(depth)*.0018;
                double twinkle=1+.23*Sine(point.Phase+local*11);
                var color=point.Warm?ColorEnergy.Lerp(amber,pearl,point.Shade):ColorEnergy.Lerp(blue,silver,point.Shade);
                power*=twinkle*(point.Energy*1.38+.023);
                if (point.Flare) Glint(across,down,.4+.51*point.Variation,power*.24,color);
                else Spark(across,down,size,color*power);
            }
        }
        void Distant(double time,ref Orbit orbit)
        {
            double alpha=Ease(0,.88,time)*(1-Ease(4.87,6.1,time));
            if(alpha<.0001) return;
            for(int index=0;index<air.Length;index++) {
                var point=air[index];
                double angle=point.Angle+time*(.031+.16*point.Flow)+.055*Sine(point.Phase+time);
                double radius=1040*Math.Sqrt(point.Position)+45*Sine(point.Phase+time*.8);
                double across=radius*Cosine(angle);
                double down=.73*radius*Sine(angle);
                if(Math.Abs(down)>552 || Math.Abs(across)>978) continue;
                double brightness=(.065+.115*point.Variation)*(.56+.44*Sine(point.Shade*8+time*point.Speed*2.26));
                brightness*=alpha*Ease(117,309,radius)*(1-Ease(446,1160,radius));
                var color=point.Warm?gold:ice;
                if(point.Density>.967) Spark(across,down,2.1+6.0*point.Sharpness,color*(brightness*point.Energy*18));
                else Spark(across,down,.4+.8*point.Variation,color*(brightness*point.Energy*1.2));
            }
        }
        void Echoes(double time,ref Orbit orbit)
        {
            double presence=Ease(.88,1.94,time)*(1-Ease(4.62,5.8,time));
            if(presence<.001) return;
            for(int index=0;index<satellites.Length;index++) {
                var point=satellites[index];
                double progress=point.Position;
                double wind=point.Warm?Math.PI:0;
                double rotate=orbit.Rotation+wind+(.5-progress)*5.6+.1*point.Spin;
                double release=Ease(2.56,4.3,time);
                double trail=Ease(3.08,4.71,time);
                double radius=orbit.Radius+point.Width*8.6+point.Spin*26+13*Cosine(rotate*4+time*1.3);
                radius+=release*(92+point.Height*21)+147*trail;
                radius*=1+.12*Sine(rotate*2+point.Branch+time*.84);
                double across=radius*Cosine(rotate);
                double down=radius*Sine(rotate)*orbit.Pitch+point.Height*6.3;
                double exposure=presence*point.Energy*(.25+.34*point.Field)*(.185+.815*Bell((progress-.58)/.244));
                exposure*=.68+.32*Sine(time*point.Speed*4+point.Phase);
                exposure*=1-.67*release;
                double blur=.33+.31*point.Flow+.44*trail;
                var hueEnergy=ColorEnergy.Lerp(point.Warm?amber:azure,point.Warm?pearl:ice,point.Shade);
                Spark(across*orbit.CosTilt-down*orbit.SinTilt,across*orbit.SinTilt+down*orbit.CosTilt,blur,hueEnergy*exposure);
            }
        }
        void Afterglow(double time)
        {
            double presence=Ease(2.56,3.31,time)*(1-Ease(4.84,5.70,time));
            if(presence<=.000001) return;
            double gather=Ease(2.70,3.82,time);
            double drift=Ease(3.22,5.13,time);
            double letGo=Ease(4.93,5.82,time);
            double spiral=2.4+1.18*gather+.84*drift+.34*letGo;
            double radius=391-119*gather+18*drift+243*letGo;
            for(int index=0;index<satellites.Length;index++) {
                var point=satellites[index];
                double change=point.Field-.5;
                double branch=point.Branch-.5;
                double lane=point.Position*3.9;
                double angle=spiral+(point.Warm?Math.PI:0)-lane+.22*branch*(1-gather)+.022*point.Spin;
                double flex=Cosine(3*angle+.96*time+branch*3.4);
                double coil=4.1*flex+branch*7+point.Width*.89+point.Height*1.86;
                if(point.Flow>.87) coil+=point.Spin*(10+lane*5.1);
                double edge=radius+coil*(.8+.86*lane+3.92*(1-gather)+5.8*letGo)+14*change;
                double across=Cosine(angle)*edge;
                double down=Sine(angle)*edge*(1-.18*(1-gather))-.47*(1-gather)*across-10;
                double fade=Ease(-.02,.17,lane)*(1-Ease(.63,3.24,lane));
                double wave=Bell((lane-.20)/.17)+.15*Bell((lane-1.92)/.24);
                double energy=presence*fade*(.58+.42*Cosine(point.Phase+time*2.7));
                energy*=point.Energy*(.15+.42*(1-gather)+.50*wave);
                var source=point.Warm?ColorEnergy.Lerp(amber,pearl,point.Shade):ColorEnergy.Lerp(blue,silver,point.Shade);
                if(point.Flare) Glint(across,down,.62,.73*energy,source);
                else if(energy>.002) Spark(across,down,.46+.42*point.Sharpness,source*energy);
            }
        }
    }
}
