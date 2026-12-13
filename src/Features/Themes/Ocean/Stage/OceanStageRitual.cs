using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace GlassDesk
{
    internal sealed partial class OceanStageArt
    {
        private readonly DrawingGroup[] rings=new DrawingGroup[3];
        private static readonly Typeface Script=new Typeface(new FontFamily("STXingkai, KaiTi, STKaiti, SimSun"),
            FontStyles.Normal,FontWeights.Normal,FontStretches.Normal);
        private void Glyph(string ch,double x,double y,double height,Brush ink)
        {
            var text=new FormattedText(ch,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,Script,height,ink,1.0);
            var shape=text.BuildGeometry(P(0,0));
            Rect frame=shape.Bounds;
            if(frame.IsEmpty)return;
            c.PushTransform(new TranslateTransform(x-frame.Left-frame.Width*.5,y-frame.Top-frame.Height*.5));
            c.DrawGeometry(ink,null,shape);
            c.Pop();
        }

        // Keep the glyph outlines, linework and trigrams in local coordinates for the whole film.
        private DrawingGroup Ring(int layer)
        {
            if(rings[layer]!=null)return rings[layer];
            var old=c;
            var group=new DrawingGroup();
            using(c=group.Open())
            {
                int n=layer==0?12:8;
                double r=layer==0?406:layer==1?308:216;
                var ice=B(0xe8f6ff);var blue=B(0x3fd8ff);
                foreach(double q in new[]{r+32,r+25,r-24,r-30,r-39})
                    c.DrawEllipse(null,Line(q>r?ice:blue,q==r+25?2.25:1.25),P(0,0),q,q);
                for(int j=0;j<n*12;j++)
                {
                    double a=Tau*j/(n*12);
                    double b=r+34+(j%12==0?24:j%3==0?12:5);
                    Dash(j%3==0?ice:blue,j%3==0?2.5:1.2,(r+33)*C(a),(r+33)*S(a),b*C(a),b*S(a));
                }
                const string Hours="子丑寅卯辰巳午未申酉戌亥";
                for(int j=0;j<n;j++)
                {
                    c.PushTransform(new RotateTransform(j*360.0/n));
                    if(layer==0)
                    {
                        Glyph(Hours[j].ToString(),0,-r,41,ice);
                        foreach(int sign in new[]{-1,1})
                        {
                            Dash(blue,1,29*sign,-r,68*sign,5-r);
                            Dash(ice,2,39*sign,6-r,57*sign,8-r);
                        }
                    }
                    else if(layer==1)
                    {
                        int code=new[]{7,3,5,1,0,4,2,6}[j];
                        for(int l=0;l<3;l++)
                        {
                            double y=-r+(l-1)*12;
                            if((code & (1<<l))==0)
                            {
                                Dash(ice,6,-36,y,-6,y);
                                Dash(ice,6,36,y,6,y);
                            }
                            else Dash(ice,6,-36,y,36,y);
                        }
                        Stroke(blue,1.8,new Path(56,7-r,false).Q(86,13-r,103,19-r));
                        Stroke(blue,1.8,new Path(-56,7-r,false).Q(-86,13-r,-103,19-r));
                    }
                    else
                    {
                        double sub=r-39;
                        Stroke(ice,2,new Path(0,-sub,false).L(sub*.707,sub*.707));
                        Stroke(blue,1,new Path(0,10-sub,false).L(sub*.67,sub*.67));
                        Fill(ice,new Path(-7,-r).L(0,-r-18).L(7,-r).L(0,12-r));
                        Stroke(blue,2,new Path(-46,6-r,false).L(0,-r-16).L(46,6-r).L(0,20-r).L(-46,6-r));
                    }
                    c.PushTransform(new RotateTransform(180.0/n));
                    Fill(blue,new Path(0,-r-17).L(9,-r).L(0,17-r).L(-9,-r));
                    Oval(ice,0,-r,4,4);
                    c.Pop();c.Pop();
                }
            }
            c=old;group.Freeze();
            return rings[layer]=Plate(group,1.32);
        }
        private void Formation(double x,double y,double scale,double tilt,double alpha,double speed)
        {
            if(alpha<.01 || scale<.01)return;
            Place(x,y,scale,scale*tilt,0);
            c.PushOpacity(Unit(alpha));
            for(int l=0;l<3;l++)
            {
                double angle=speed*(l==0?-11:l==1?23:-43);
                c.PushTransform(new RotateTransform(angle));
                c.DrawDrawing(Ring(l));
                c.Pop();
            }
            c.Pop(); c.Pop();
            foreach(double r in new[]{433.0,334,246,117})
            {
                double rx=scale*r,ry=rx*tilt;
                Aura(x,y,rx,ry,alpha*(r>400?3.3:1.85),0);
            }
        }
        private void Aura(double x,double y,double rx,double ry,double power,double start)
        {
            double px=x+rx*C(start),py=y+ry*S(start);
            for(int j=1;j<=96;j++)
            {
                double a=start+Tau*j/96;
                double xx=x+rx*C(a),yy=y+ry*S(a);
                light.Beam(px,py,xx,yy,power*(.78+.22*C(8*a-start*8)));
                px=xx;py=yy;
            }
        }

        private Point StarPath(double q)
        {
            q=Unit(q);
            double x=shipX+size*5+(gateX-shipX-size*5)*q+S(q*Math.PI)*w*(.236-.197*C(4.2*q));
            double y=Mix(shipY-size*126,gateY,q)-S(q*Math.PI)*(323+74*C(q*5));
            return P(x,y);
        }
        private void Herald()
        {
            double u=(t-1.06)/2.92,alpha=E(.85,1.47)*E(4.58,3.97);
            if(alpha<.01)return;
            Point tip=StarPath(u);
            for(int j=0;j<4;j++)
            {
                Point prev=tip;
                for(int i=1;i<=58;i++)
                {
                    double v=i/58.0,q=u-v*.63;
                    if(q<0)break;
                    Point p=StarPath(q);
                    double a=(1-v)*alpha;
                    p.X+=S(v*7-t*4+j*1.75)*32*S(v*3.14);
                    p.Y+=C(v*9-t*3+j*1.75)*28*S(v*3.14);
                    Dash(B(j==0?0xfaffff:0x6ee9ff,a),j==0?3*a+.4:1.4,prev.X,prev.Y,p.X,p.Y);
                    light.Beam(prev.X,prev.Y,p.X,p.Y,(j==0?6:1.2)*a);
                    prev=p;
                }
            }
            BeginSpray();
            for(int i=0;i<135;i++)
            {
                double v=Frac(R(i)+t*.52);
                if(v*.51>u)continue;
                Point p=StarPath(u-.51*v);
                double x=p.X+(R(i+513)-.5)*v*176,y=p.Y+(R(i+65)-.5)*v*184;
                Oval(B(0xbffbff,(1-v)*alpha),x,y,1.6,1.6);
                light.Dot(x,y,4*(1-v)*alpha);
            }
            EndSpray();
            Glow(tip.X,tip.Y,101,67,0x3fd8ff,.66*alpha);
            Spark(tip.X,tip.Y,21+3*C(9*t),alpha,0xe8f6ff);
            light.Dot(tip.X,tip.Y,200*alpha);
        }
        private void Temple()
        {
            double reveal=E(3.79,5.06);
            double r=k*(.45+.91*reveal+.38*E(5.65,7.45)+close);
            double alpha=E(3.76,4.21)*E(8.95,6.04);
            double energy=Beat(5.96,.32);
            double x=gateX,y=gateY;
            double spin=(t-3.5)*(quiet?.55:1);
            Glow(x,y,620*r,125*r,0x069dff,.69*alpha);
            Formation(x,y,r*(.05+.95*reveal),.22,alpha,spin);
            if(alpha>.01)
            {
                for(int i=0;i<37;i++)
                {
                    double a=i*Tau/37-.58*spin;
                    double px=x+392*r*C(a),py=y+86*r*S(a);
                    double length=(.25+.75*R(i+500))*(153+96*C(3*t+i)+energy*200)*reveal;
                    double gain=alpha*(.25+.53*R(i));
                    Glow(px,py-9,4,47,0x3fd8ff,gain);
                    Dash(B(0xc4faff,gain),1.3,px,py,px,py-length);
                    light.Beam(px,py,px,py-length,1.44*gain);
                }
            }
            double rise=E(4.45,5.86),skyAlpha=rise*E(8.55,6.39);
            double sy=y-326*rise;
            if(skyAlpha>.001)
            {
                Glow(x,sy,548*k,526*k,0x0c60c4,skyAlpha*.54);
                Formation(x,sy,(.17+.69*rise+.44*E(5.93,8.1))*k,.28+.72*rise,skyAlpha*.83,-spin);
            }
            double power=E(4.06,5.66)*E(6.6,5.99);
            Glow(x,y,236+577*energy,36+161*energy,0x64eaff,power);
            Glow(x,y,(81+127*energy)*k,718,0x26beff,power*.74);
            if(power>.01)
            {
                Dash(B(0xebffff,power),2+14*energy,x,y,x,sy);
                light.Beam(x,y,x,sy,power*(9+40*energy));
                if(!quiet && t>5.36)
                    Bolt(x+w*.17*C(4*t),-80,x,y,3,345,power*E(5.36,5.84));
            }
        }
    }
}
