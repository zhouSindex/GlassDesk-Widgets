using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GlassDesk
{
    // A layered ink landscape. Only the transforms and waterfall highlights move.
    // Textures are deterministic, allocated lazily and owned by this one playback.
    internal sealed class OceanMist
    {
        private BitmapSource moon, veil, vapour, mist, distant, left, right, templeCliff, fallsCliff;
        private DrawingGroup hall, grove;
        private Brush sky, corona, halo, reflection;
        private Pen spray;
        private static double Sat(double p){return p<0?0:p>1?1:p;}
        private static double Fade(double p){p=Sat(p);return p*p*(3-2*p);}
        private static double Noise(int index)
        {
            unchecked
            {
                uint u=(uint)index*0x9e3779b9u;
                u=(u^(u>>16))*0x7feb352du;
                u=(u^(u>>15))*0x846ca68bu;
                return (u^(u>>16))/4294967296.0;
            }
        }

        private static Color Rgb(int v,double a)
        {
            return Color.FromArgb((byte)(255*Sat(a)),(byte)(v>>16),(byte)(v>>8),(byte)v);
        }
        private static Brush Ink(int v,double a)
        {
            var b=new SolidColorBrush(Rgb(v,a)); b.Freeze(); return b;
        }
        private static Pen Line(int v,double a,double weight)
        {
            var p=new Pen(Ink(v,a),weight); p.Freeze(); return p;
        }
        private static Brush Light(int v,double strength)
        {
            var b=new RadialGradientBrush();
            b.GradientStops.Add(new GradientStop(Rgb(v,strength),0));
            b.GradientStops.Add(new GradientStop(Rgb(v,strength*.61),.28));
            b.GradientStops.Add(new GradientStop(Rgb(v,strength*.16),.61));
            b.GradientStops.Add(new GradientStop(Rgb(v,0),1));
            b.Freeze(); return b;
        }
        private static void Pixel(byte[] data,int i,double r,double g,double b,double a)
        {
            a=Sat(a);
            data[i]=(byte)(Math.Min(255,Math.Max(0,b))*a);
            data[i+1]=(byte)(Math.Min(255,Math.Max(0,g))*a);
            data[i+2]=(byte)(Math.Min(255,Math.Max(0,r))*a);
            data[i+3]=(byte)(255*a);
        }
        private static BitmapSource Plate(byte[] data,int width)
        {
            var bitmap=BitmapSource.Create(width,data.Length/(width*4),96,96,PixelFormats.Pbgra32,null,data,width*4);
            bitmap.Freeze();
            return bitmap;
        }

        // Periodic midpoint displacement. Each octave adds finer disruptions to a
        // coarse ink wash; the same field is sampled along the strata in the rocks.
        private sealed class Field
        {
            private readonly float[] data=new float[512*512];
            internal double At(int x,int y){return data[(x&511)+((y&511)<<9)];}
            internal Field(int seed)
            {
                const int cell=128;
                for(int y=0;y<512;y+=cell)
                for(int x=0;x<512;x+=cell)
                    data[x+y*512]=(float)(Noise(++seed)-.5);
                double gain=.86;
                for(int d=cell/2;d>0;d>>=1)
                {
                    for(int y=d;y<512;y+=d*2)
                    for(int x=d;x<512;x+=d*2)
                        data[x+y*512]=(float)(.25*(At(x-d,y-d)+At(x+d,y-d)+At(x-d,y+d)+At(x+d,y+d))+(Noise(++seed)-.5)*gain);
                    for(int y=0;y<512;y+=d)
                    for(int x=(y+d)%(2*d);x<512;x+=d*2)
                        data[x+y*512]=(float)(.25*(At(x-d,y)+At(x+d,y)+At(x,y-d)+At(x,y+d))+(Noise(++seed)-.5)*gain);
                    gain*=.62;
                }
            }
        }

        private static byte[] Lunar(Field f)
        {
            const int width=416;
            var buffer=new byte[width*width*4];
            for(int y=0;y<width;y++)
            for(int x=0;x<width;x++)
            {
                double u=(x-207.5)/206.5,v=(y-207.5)/206.5,r=u*u+v*v;
                if(r>1.006) continue;
                double z=Math.Sqrt(Sat(1-r));
                int k=x+476+(int)(f.At(y+51,x+72)*39);
                int q=y+158+(int)(f.At(x+213,y+102)*39);
                double m=f.At(k,q)+.25*f.At(3*k,3*q)+.095*f.At(7*x,7*y);
                double crater=Fade((m+.16)*3.2);
                double lava=.49*crater+.35*Fade((m+.34)*7)+.16*Noise(x+512*y);
                double diffuse=.82-.35*v+.21*u-.31*lava-.17*crater;
                double relief=diffuse+.17*Fade((z-.55)*3)+.48*Fade(1-z*2.7);
                Pixel(buffer,(x+y*width)*4,115+145*relief,193+69*relief,220+44*relief,Fade(100*(1.006-r)));
            }
            return buffer;
        }
        private static byte[] Air(Field f,int mode,int width,int height)
        {
            var buffer=new byte[width*height*4];
            for(int y=0;y<height;y++)
            for(int x=0;x<width;x++)
            {
                double vx=(x+.5)*2/width-1,vy=(y+.5)*2/height-1;
                double grain=Noise(x+y*width+145);
                int n=(x+y*width)*4;
                double edge=Fade((1-vy*vy)*3)*Fade((1-vx*vx)*4);
                double a=f.At(x+32,y+152),b=f.At(y+245,x+261);
                int u=x+(int)(b*31),v=y+(int)(a*28);
                double field=f.At(u,v)+.36*f.At(2*x,3*y)+.13*f.At(5*u,7*v)+.053*grain;
                if(mode==0)
                {
                    double axis=.45*vx+.32+vy*.74;
                    double aurora=Sat(1.12-2.9*Math.Abs(axis+.57*a));
                    double glow=Sat(field*.84+.24)*aurora;
                    Pixel(buffer,n,34+glow*84,68+glow*102,120+glow*110,
                        edge*(.067+.32*glow+.077*b+.036*grain));
                }
                else if(mode==1)
                {
                    // Moonlit cloud banks, with a brighter curved upper lip.
                    double d=.34-2.3*vy*vy-.51*vx*vx+.96*field+.22*b;
                    double body=Fade(d*1.82);
                    double rim=Fade(d*7)*Fade((.32-d)*4);
                    double light=Sat(.43-.71*vy+.46*b-.66*body+rim*.28+.09*grain);
                    Pixel(buffer,n,10+75*light,26+108*light,49+115*light,
                        edge*(body*.44+rim*.34)*Sat(1.19-1.05*vx*vx));
                }
                else
                {
                    double d=.58-2.5*vy*vy-.77*vx*vx+.91*field+.37*b;
                    double a0=Fade(.12+d*1.07);
                    double lit=Sat(.34+.39*a+.42*field+.12*grain);
                    Pixel(buffer,n,80+lit*66,145+lit*63,171+lit*63,a0*edge*.64);
                }
            }
            return buffer;
        }


        private static double Peak(double x,double radius,double height)
        {
            x/=radius;
            return height/(1+x*x);
        }

        // Each side faces inwards. Ridgelines bend below their summits, revealing
        // moonlit planes broken up by fine, near-vertical brush marks.
        private static byte[] Ridge(Field f,int layer,int width,int height)
        {
            var data=new byte[width*height*4];
            var crest=new double[width];
            int seed=107*layer;
            for(int x=0;x<width;x++)
            {
                double a=f.At(x+seed,117)+.36*f.At(3*x,26+seed)+.12*f.At(x*8,127+seed);
                double b=f.At(x*2+seed,314);
                double h;
                switch(layer)
                {
                    case 1:
                        h=74+Peak(x-76,87,220)+Peak(x-266,53,270)+Peak(x-342,24,156)
                            +Peak(x-404,41,199)+Peak(x-468,34,170)+Peak(x-553,63,109);
                        break;
                    case 2:
                        h=51+Peak(x-154,52,240)+Peak(x-306,84,205)+Peak(x-385,29,250)
                            +Peak(x-443,29,136)+Peak(x-517,33,113)+Peak(x-581,27,80);
                        break;
                    case 3:
                        h=16+Peak(x-63,61,312)+Peak(x-197,60,302)+Peak(x-309,40,235)
                            +Peak(x-386,24,117)+Peak(x-439,39,90)+Peak(x-516,37,34);
                        break;
                    case 4:
                        h=15+Peak(x-97,72,256)+Peak(x-213,34,188)+Peak(x-269,42,342)
                            +Peak(x-317,32,180)+Peak(x-361,18,142)+Peak(x-427,44,120)
                            +Peak(x-491,43,47);
                        break;
                    default:
                        h=36+60*f.At(x,276)+Peak(x-211,68,62)+Peak(x-750,44,51)+Peak(x-609,26,33);
                        break;
                }
                h+=(layer==0?68:147)*a+(layer==0?17:33)*b;
                if(layer==1) h*=.647;
                if(layer==2) h*=.74;
                if(layer==3) h+=(320+19*b-h)*Fade((78-Math.Abs(x-305))*.036);
                if(layer==4)
                {
                    h*=.84;
                    h+=(246+16*b-h)*Fade((39-Math.Abs(x-340))*.05);
                }
                if(layer!=0) h*=Fade((width-14-x)/130.0)*Fade((x-10)/64.0);
                crest[x]=Math.Min(height-6,Math.Max(0,h));
            }
            double depth=layer==0?.33:layer<3?.26:-.03;
            double gain=layer==0?.21:layer<3?.72:1;
            for(int y=0;y<height;y++)
            for(int x=0;x<width;x++)
            {
                double a=f.At(x+seed,2*y),b=f.At(y+seed,3*x);
                int h=height-y;
                int u=x+(int)(gain*(a*26+b*10+f.At(x,y+438)*10));
                if(u<0) u=0;
                if(u>=width) u=width-1;
                double z=crest[u]-h;
                if(z<=0) continue;
                int v=x+(int)(f.At(x+seed,y+179)*42);
                double ridge=f.At(v*3+seed,y/3)+.38*f.At(v*8+seed,y)+.17*b;
                double light=Fade((ridge+.1)*3.9)*(.115+.11*Fade(1-z*.008));
                double slope=crest[u]-crest[Math.Min(width-1,u+8)];
                double rim=Sat(slope*.02)*Fade(1-z*.011)*.22+Fade(1-z*.2)*.14;
                double fog=Fade(1-h/(height*.57)+.45*a+.3*b)*.54;
                double exposure=Sat(depth+fog+gain*(light+rim+.115*a+.05*Noise(x+width*y)));
                if(layer>=3) exposure*=.73;
                double opacity=Fade(layer==0?z*.24:z)*Fade(h*5.2/height)*(layer==0?.65:1);
                if(layer>0) opacity*=Fade(Math.Min(x,width-1-x)*.045);
                Pixel(data,4*(y*width+x),3+65*exposure*exposure,12+129*exposure,24+151*exposure,opacity);
            }
            return data;
        }
        private static void Eave(DrawingContext d,Brush ink,Pen edge,double y,double r)
        {
            var shape=new StreamGeometry();
            using(var c=shape.Open())
            {
                c.BeginFigure(new Point(-r,y-4),true,true);
                c.QuadraticBezierTo(new Point(-.75*r,y+1),new Point(0,y-13),true,true);
                c.QuadraticBezierTo(new Point(.75*r,y+1),new Point(r,y-4),true,true);
                c.QuadraticBezierTo(new Point(.87*r,y+1),new Point(.48*r,y+1),true,true);
                c.LineTo(new Point(-.48*r,y+1),false,true);
                c.QuadraticBezierTo(new Point(-.87*r,y+1),new Point(-r,y-4),true,true);
            }
            shape.Freeze();
            d.DrawGeometry(ink,edge,shape);
        }

        private static DrawingGroup Temple()
        {
            var g=new DrawingGroup();
            var dark=Ink(0x041425,1);
            var edge=Line(0x78d7f0,.8,.72);
            var post=Line(0x041425,1,1.5);
            var window=Ink(0xa7fcff,.88);
            var lamp=Light(0x68ecff,.61);
            using(var d=g.Open())
            {
                for(int j=-1;j<=1;j++)
                {
                    double x=j*31,s=j==0?1:j<0?.43:.31;
                    d.PushTransform(new MatrixTransform(s,0,0,s,x,4));
                    d.DrawRectangle(dark,null,new Rect(-26,-12,52,27));
                    d.DrawLine(post,new Point(0,-85),new Point(0,-119));
                    for(int i=0;i<5;i++)
                    {
                        double y=-14-i*17,r=29-2.5*i;
                        d.DrawRectangle(dark,null,new Rect(-.46*r,y,.92*r,17));
                        for(int k=-2;k<=2;k++)
                        {
                            double p=.155*r*k;
                            if(Noise(i*7+k)<.34) continue;
                            d.DrawRectangle(window,null,new Rect(p-1,y+3,1.6,5));
                            d.DrawEllipse(lamp,null,new Point(p,y+5),6,6);
                        }
                        Eave(d,dark,edge,y,r);
                    }
                    for(int k=0;k<4;k++)
                        d.DrawEllipse(dark,null,new Point(0,-97-4*k),3-.5*k,1.6);
                    d.DrawEllipse(window,null,new Point(0,-119),1,1);
                    d.DrawEllipse(lamp,null,new Point(0,-119),10,10);
                    d.Pop();
                }
            }
            g.Freeze();
            return g;
        }

        private static DrawingGroup Pine()
        {
            var g=new DrawingGroup();
            var dark=Ink(0x031223,1);
            var dry=Ink(0x051b2d,.89);
            using(var d=g.Open())
            {
                Point last=new Point(-6,12);
                for(int i=0;i<11;i++)
                {
                    Point top=new Point(i*2+Math.Sin(i*.56)*6,-5*i);
                    d.DrawLine(Line(0x031223,1,5-i*.37),last,top);
                    last=top;
                    if(i<3)continue;
                    double x=top.X+((i%2)*2-1)*(12-i)*3;
                    Point tip=new Point(x,top.Y-6);
                    d.DrawLine(Line(0x031223,1,1.8),top,tip);
                    double r=(13-i)*1.8;
                    for(int j=0;j<16;j++)
                    {
                        double u=2*Noise(i*31+j)-1;
                        double y=tip.Y+4*u*u-5*Noise(i*19+j);
                        d.DrawEllipse(j%3==0?dry:dark,null,new Point(tip.X+r*u,y),r*.34,3*Noise(17*j+i)+.7);
                    }
                }
            }
            g.Freeze();
            return g;
        }

        private void Prepare()
        {
            var f=new Field(140733);
            var rows=new byte[9][];
            Parallel.For(0,9,delegate(int n)
            {
                switch(n)
                {
                    case 0: rows[n]=Lunar(f); break;
                    case 1: rows[n]=Air(f,0,856,396); break;
                    case 2: rows[n]=Air(f,1,704,288); break;
                    case 3: rows[n]=Air(f,2,768,304); break;
                    case 4: rows[n]=Ridge(f,0,1024,184); break;
                    default: rows[n]=n<7?Ridge(f,n-4,720,460):Ridge(f,n-4,640,520);break;
                }
            });
            moon=Plate(rows[0],416); veil=Plate(rows[1],856);
            vapour=Plate(rows[2],704); mist=Plate(rows[3],768);
            distant=Plate(rows[4],1024); left=Plate(rows[5],720); right=Plate(rows[6],720);
            templeCliff=Plate(rows[7],640); fallsCliff=Plate(rows[8],640);
            hall=Temple();grove=Pine();
            var gradient=new LinearGradientBrush();
            gradient.StartPoint=new Point(.5,0); gradient.EndPoint=new Point(.5,1);
            gradient.GradientStops.Add(new GradientStop(Rgb(0x03060f,1),0));
            gradient.GradientStops.Add(new GradientStop(Rgb(0x060b14,1),.34));
            gradient.GradientStops.Add(new GradientStop(Rgb(0x0c2343,1),.61));
            gradient.GradientStops.Add(new GradientStop(Rgb(0x174769,1),.8));
            gradient.GradientStops.Add(new GradientStop(Rgb(0x408da8,1),.94));
            gradient.GradientStops.Add(new GradientStop(Rgb(0x86cada,1),1));
            gradient.Freeze();
            sky=gradient; corona=Light(0x91f3ff,.95); halo=Light(0x3fd8ff,.49);
            reflection=Light(0xcaeeff,.8);
            spray=Line(0xe8f6ff,.26,.85);
        }

        private void Tree(DrawingContext d,double x,double y,double scale)
        {
            d.PushTransform(new MatrixTransform(scale,0,0,Math.Abs(scale),x,y));
            d.DrawDrawing(grove);
            d.Pop();
        }
        private void Shore(DrawingContext d,double x,double y,double sx,double sy,bool tower,double t)
        {
            d.PushTransform(new MatrixTransform(sx,0,0,sy,x-305*sx,y-520*sy));
            if(tower)
            {
                d.PushTransform(new TranslateTransform(305,199));
                d.DrawDrawing(hall);
                d.Pop();
                Tree(d,249,212,-.76);
                Tree(d,353,207,.88);
                Tree(d,326,210,.43);
            }
            else
            {
                Tree(d,306,202,.63);
                Tree(d,325,286,.57);
            }
            d.DrawImage(tower?templeCliff:fallsCliff,new Rect(0,0,640,520));
            if(tower)
            {
                d.PushOpacity(.42);
                d.DrawImage(mist,new Rect(38+3*t,183,472,127));
                d.Pop();
            }
            else
            {
                d.DrawEllipse(halo,null,new Point(341,364),48,138);
                d.DrawEllipse(corona,null,new Point(341,362),20,117);
                for(int i=0;i<24;i++)
                {
                    double u=Noise(i*31+31),start=275+8*Noise(71+i);
                    double x0=333+u*15;
                    double p=(t*1.39+Noise(573+i))%1;
                    double v=111*p*p;
                    d.DrawLine(spray,new Point(x0+v*.029,start+v),new Point(x0+v*.029+1,start+v+15+12*p));
                    d.DrawLine(spray,new Point(x0,start),new Point(x0+1+u*2,start+55+34*Noise(328+i)));
                    double splash=(u-.5)*p;
                    d.DrawEllipse(reflection,null,new Point(345+56*splash,423-65*p*(1-p)),1.35,1.35);
                }
                d.DrawEllipse(reflection,null,new Point(345,423),47,16);
            }
            d.Pop();
        }
        internal void Draw(DrawingContext d,double w,double t,double horizon,double moonX,double moonY,
            double moonRadius,double pan,double zoom,double strength,bool reduced)
        {
            if(moon==null) Prepare();
            var frame=new Rect(-280,-280,w+560,horizon+282);
            d.PushClip(new RectangleGeometry(frame));
            d.DrawRectangle(sky,null,frame);
            t*=reduced ? .21 : 1;
            double drift=t*4.6;
            d.DrawImage(veil,new Rect(-205+pan*.062,-143,w+410,horizon+215));
            var p=new Point(moonX,moonY);
            double r=moonRadius;
            if(strength>0&&r>0)
            {
                d.DrawEllipse(halo,null,p,r*4.1,r*4.1);
                d.DrawEllipse(corona,null,p,r*2.16,r*2.16);
                d.DrawEllipse(reflection,null,new Point(moonX,horizon),r*3.3,r*.8);
                if(strength<1) d.PushOpacity(Sat(strength));
                d.DrawImage(moon,new Rect(moonX-r,moonY-r,r*2,r*2));
                if(strength<1) d.Pop();
            }
            d.DrawImage(vapour,new Rect(-w*.22+drift+pan*.09,horizon-471,w*.69,180));
            d.DrawImage(vapour,new Rect(w*.58+drift+pan*.09,horizon-328,w*.68,145));
            d.DrawImage(mist,new Rect(w*.06+drift+pan*.12,horizon-244,w*.76,148));
            d.DrawImage(distant,new Rect(-302+pan*.05,horizon-181,w+604,184));
            d.DrawImage(mist,new Rect(-w*.05+pan*.08-drift*.37,horizon-124,w*.87,86));
            double s=(.8+.2*zoom);
            double sx=Math.Min(1.08,w/1530)*s,sy=Math.Max(.54,sx);
            d.DrawImage(left,new Rect(w*.165+pan*.16-400*sx,horizon-460*sy,720*sx,460*sy));
            d.PushTransform(new MatrixTransform(-1,0,0,1,w,0));
            d.DrawImage(right,new Rect(w*.13-pan*.16-400*sx,horizon-460*sy,720*sx,460*sy));
            d.Pop();
            d.DrawImage(mist,new Rect(-w*.15+pan*.19+drift,horizon-217,w*.63,226));
            d.DrawImage(mist,new Rect(w*.52+pan*.19-drift,horizon-221,w*.59,196));
            sx=Math.Min(1.05,w/1480)*(.5+.5*zoom); sy=Math.Max(.57,sx);
            Shore(d,w*.096+pan*.34,horizon,sx,sy,true,t);
            Shore(d,w*.93+pan*.34,horizon,-sx,sy,false,t);
            d.DrawImage(mist,new Rect(-w*.12+pan*.32+drift*1.5,horizon-123,w*.52,155));
            d.DrawImage(mist,new Rect(w*.69+pan*.32-drift*1.5,horizon-146,w*.52,162));
            if(strength<1) d.DrawRectangle(Ink(0x020711,.94*(1-strength)),null,frame);
            d.Pop();
        }
    }
}
