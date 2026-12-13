using System;
using System.Windows;
using System.Windows.Media;

namespace GlassDesk
{
    internal sealed partial class OceanStageArt
    {
        private OceanShip.DistantRig fullRig,reducedRig;
        private OceanShip.DistantRig FarShip(bool reduced)
        {
            if(reduced)return reducedRig ?? (reducedRig=new OceanShip.DistantRig(true));
            return fullRig ?? (fullRig=new OceanShip.DistantRig(false));
        }
        private void Vessel()
        {
            bool distant=t>=6.68 && t<11.45;
            // Distance, unlike instantaneous speed, cannot run backwards in deceleration.
            double travel=.48*3.18*E(2.25,7.20);
            double roll=(quiet?.62:1)*(1.4*S(t*2.91)-3.9*S(t*3.85)*chase+2.4*C(t*2.35));
            Place(shipX,shipY,size,size,roll);
            double side=C(stern*Math.PI*.5), end=S(stern*Math.PI*.5);
            double half=82*side+14*end;
            double line=1+8*end;
            Glow(-6,4,half*1.68,22,0x031335,1);
            for(int j=0;j<39;j++)
            {
                double p=Frac(R(j+215)+t*.44);
                double x=(R(j+167)-.56)*half*1.76;
                double y=line+72*p*p;
                double len=1+R(j+971)*half*.63;
                Dash(B(j%4==0?0x96edff:0x020b25,(1-p)*.67),1.6+p,x-len*.5,y,x+len*.5,y+.5);
            }
            // Perspective V-shaped wake with torn sheets of foam.
            BeginSpray();
            for(int sign=-1;sign<=1;sign+=2)
            {
                double x=-76*side+sign*end*12;
                double dx=-420*side+sign*282*end;
                double dy=43+177*end+sign*23*side;
                double bend=64*S(t*2.3)*end;
                double tail=420*side+end*288;
                for(int j=0;j<(quiet || distant?59:119);j++)
                {
                    double p=Frac(R(517+j)+t*(.39+.22*R(j+382))+travel);
                    double v=p*p;
                    double u=R(j+317);
                    double xx=x+dx*v+bend*2*v*(1-v)+sign*(u-.43)*(11+tail*v*.48);
                    double yy=6+dy*v+R(j+421)*(9+11*p)+7*p*S(u*6+t*3);
                    double len=.006+.052*p*R(j+29);
                    double a=(1-v)*(.72+.23*C(8*p+u*12))*(1-Math.Abs(u-.5));
                    double rad=(1.6+12*v)*(.3+R(j+583));
                    if(j%3==0)
                    {
                        Oval(B(j%6==0?0x1fa6cd:0xc4ffff,a*.72),xx,yy,rad*1.63,rad*.65);
                        Oval(B(0xefffff,a),xx-rad,yy-rad*.48,rad*.62,rad*.37);
                        Oval(B(0x84ffff,a),xx+rad*1.2,yy+rad*.58,rad*.42,rad*.29);
                    }
                    else
                    {
                        Dash(B(j%3==1?0x52efff:0xffffff,a),.47+2.8*p,xx,yy,xx+len*dx,yy+len*dy);
                        Oval(B(0xe2ffff,a),xx-rad,yy,rad*.25,rad*.2);
                    }
                }
            }
            EndSpray();
            // A shallow, moving waterline clips the keel. The transom stays above the spray.
            var waterline=new Path(-145,-171).L(146,-171).L(146,line);
            for(int x=140;x>=-150;x-=10)
                waterline.L(x,line+1.5*S(x*.15-t*5)+.93*S(x*.35+t*4));
            c.PushClip(waterline.Finish());
            if(distant)FarShip(quiet).Draw(c,t,quiet);
            else OceanShip.DrawHero(c,t,stern,quiet);
            c.Pop();
            Glow(0,line+1,half*1.43,6,0x52cfff,.47);
            BeginSpray();
            for(int sideSign=-1;sideSign<=1;sideSign+=2)
            {
                double x=sideSign*(half-6*end);
                double amount=quiet?.45:1;
                int n=quiet || distant?29:96;
                double spray=(1.09+.41*S(t*4.61+sideSign)+rush*.89)*amount;
                for(int i=0;i<n;i++)
                {
                    double p=Frac(R(i+127)+t*(.94+.76*R(i)));
                    double u=R(i+72)*R(i+42);
                    double sx=x+sideSign*((12+end*19)*p+u*p*51+R(i+8)*9)-side*27*p;
                    double y=line+end*10*p+4*R(i+85)-4*p*(1-p)*(2+spray*u*33);
                    double rad=(.23+R(i+7)*.84)*(.65+p);
                    if(i%8==0)Dash(B(0xd6fcff,(1-p)*.87),.58,sx,y,sx+sideSign*5*p,y+spray*3.6*(2*p-1));
                    else Oval(B(i%3==0?0x56edff:0xf2ffff,.94-p*.74),sx,y,rad,rad*.81);
                }
                Fill(V("bow",0xffffff,0x6bffff,0x0d72a0,.21,.98,.9,0),new Path(x-sideSign*14,line+1)
                     .Q(x+sideSign*10,line-12*spray,x+sideSign*28,line-3*spray)
                     .Q(x+sideSign*15,line-6*spray,x+sideSign*9,line+5).L(x-sideSign*22,line+7));
            }
            for(int i=0;i<(quiet?36:77);i++)
            {
                double u=R(i+357)*2-1;
                double p=Frac(R(i+894)+t*.8);
                double x=u*(half+p*8);
                double y=line-1+R(i+89)*3.9+1.18*S(x*.21-t*6)+end*p*p*14;
                double a=(1-p)*(.65+.26*S(x+t));
                double rad=.65+R(i+144)*2.6;
                Oval(B(0x39d6ff,a),x,y,rad*2.7,rad);
                Oval(B(0xf1ffff,a),x+rad,y-.84*rad,rad*1.25,rad*.43);
            }
            for(int i=0;i<30;i++)
            {
                double x=(R(i+842)*2-1)*half;
                double y=line+R(i+82)*2.6+1.5*S(x*.15-t*5)+.93*S(x*.35+t*4);
                Dash(B(i%3==0?0x77eaff:0xffffff,.76),.47+R(i)*.53,x-4,y,x+4,y+S(i+t));
            }
            EndSpray();
            c.Pop();
        }

    }
}
