using System;
using System.Windows;
using System.Windows.Media;

namespace GlassDesk
{
    internal sealed partial class OceanStageArt
    {
        private readonly OceanMist sky=new OceanMist();
        private readonly OceanTide sea=new OceanTide();
        private readonly OceanRadiance light=new OceanRadiance();
        private double shipX,shipY,size,stern,chase,rush;
        private double horizon,gateX,gateY,k,close,storm,hit,dim;
        private double E(double start,double end) { return Ease(start,end,t); }
        private static double Frac(double x) { return x-Math.Floor(x); }
        private double Beat(double at,double spread)
        {
            double p=(t-at)/spread;
            return Math.Exp(-p*p);
        }
        internal void Prepare(bool reducedFlash)
        {
            if(dragon==null)dragon=new OceanDragonHead();
            FarShip(reducedFlash);
            for(int i=0;i<3;i++)Ring(i);
            for(int i=0;i<5;i++)Word(i);
        }
        internal void Paint(DrawingContext dc,double width,double height,double seconds,bool reducedFlash)
        {
            if(dc==null || width<=0 || height<=0 || double.IsNaN(width+height+seconds)
                || double.IsInfinity(width+height) || width/height>32)return;
            c=dc; quiet=reducedFlash; w=900*width/height;
            t=Math.Max(0,Math.Min(16,seconds));
            k=Math.Min(1.10,w/1450);
            double turn=E(3.15,5.52), climb=E(5.79,7.45), push=E(.05,3.21);
            close=E(8.05,9.98);
            hit=Beat(10.78,quiet?.37:.145);
            dim=E(10.03,10.53)*E(10.79,10.59);
            storm=E(2.67,5.65)*E(11.76,10.92);
            chase=turn*E(8.52,6.52);
            rush=E(2.25,4.96)*E(7.20,5.37);
            double bank=-1.6*S(t*1.11)-6.2*Beat(4.38,.57)+4.3*Beat(5.94,.62)
                         -3.0*Beat(7.96,.76)+4.3*Beat(9.7,.93)+hit*2.1*S(t*47);
            bank*=E(13.78,11.3)*(quiet?.23:1)*Math.Min(1,2600/w);
            double shake=quiet?0:Beat(5.98,.22)*6+hit*13;
            bool end=t>=11.45;
            double retreat=E(11.66,15.85);
            horizon=end?499+78*retreat:590-28*push-107*turn+57*climb+201*close;
            double mx=w*(end?.398-.051*retreat:.646+.04*push+.215*turn+.22*climb);
            double my=end?228+70*retreat:281-36*push-123*turn-80*climb;
            double radius=(end?204-44*retreat:135+10*push-36*turn)*Math.Sqrt(k);
            double pan=end?310-137*retreat:119-147*push-233*turn+284*climb+176*close;
            double zoom=end?1.12-.29*retreat:.91+.20*push+.27*turn-.39*climb+.37*close;
            gateX=w*(.587-.09*turn+.033*climb);
            gateY=horizon+93+26*turn-22*climb+94*close;
            shipX=w*(end?.342+.095*retreat:.236+.161*push+.099*turn-.122*climb-.22*close);
            shipY=horizon+(end?202-107*retreat:116+89*push+115*turn-38*climb+544*close)
                +S(t*2.9)*(4+8*chase);
            stern=end?.71-.52*retreat:Mix(.04+.9*turn,OceanShip.DistantRig.Bearing,E(5.79,6.68));
            size=(end?2.06-1.13*retreat:1.41+2.20*push-1.57*turn-.78*climb+1.52*close)*Math.Sqrt(k);
            double cover=E(10.82,11.27)*E(12.84,11.74);
            c.PushClip(new RectangleGeometry(new Rect(0,0,width,height)));
            c.PushTransform(new ScaleTransform(height/900,height/900));
            c.DrawRectangle(B(0x060b14),null,new Rect(0,0,w,900));
            c.PushTransform(new RotateTransform(bank,w*.5,450));
            c.PushTransform(new TranslateTransform(shake*S(t*58),shake*C(t*52)));
            light.Reset(w);
            if(cover<1)
            {
                sky.Draw(c,w,t,horizon,mx,my,radius,pan,zoom,1-storm,quiet);
                sea.Draw(c,w,t,horizon,Mix(mx,gateX,storm),.94-.31*storm,rush,storm,quiet);
                Stars(pan);
                if(!end)
                {
                    if(t<5.08) Herald();
                    if(t>3.51 && t<9.7) Temple();
                    if(t>5.78) Serpent();
                    if(t>5.82 && t<9.3) Breakers();
                }
                if(shipY-size*158<1030)Vessel();
                if(end) Home(mx,my,radius);
                if(dim>.001)Veil(0x020614,(quiet?.22:.52)*dim);
                if(cover>.001){ Veil(0x060b14,cover); light.Attenuate(cover); }
            }
            if(t>=8.44 && t<13.5)Thundergate(cover);
            light.Composite(c,(quiet?.38:.78)*(1-.48*dim));
            c.Pop(); c.Pop();
            if(end) Title();
            c.Pop();c.Pop();
            c=null;
        }
        private void Veil(int color,double alpha)
        {
            c.DrawRectangle(B(color,alpha),null,new Rect(-330,-330,w+660,1560));
        }
        private void Stars(double pan)
        {
            BeginSpray();
            for(int i=0;i<(quiet?120:307);i++)
            {
                double z=R(1033+i);
                double x=Frac(R(i+813)+pan*(.31+z)*.00067)*(w+320)-160;
                double y=Frac(R(i+3981)-t*(.016+z*.032))*(horizon+120)-120;
                double p=(.46+.35*C(i+2.2*t))*Ease(horizon,horizon*.73,y);
                double r=.32+1.46*z*z*z;
                Oval(B(i%3==2?0x3fd8ff:0xe8f6ff,p),x,y,r,r);
                if(z>.90)light.Dot(x,y,p*8);
            }
            EndSpray();
        }
    }
}
