using System;
using System.Windows;
using System.Windows.Media;

namespace GlassDesk
{
    // X points to the bowsprit, Z to starboard, H up from the waterline.
    // Yards, cloth, hull and standing rigging share the same camera.
    internal static class OceanShip
    {
        private static Color C(uint c)
        {
            return Color.FromArgb(c>0xffffff ? (byte)(c>>24):(byte)255,(byte)(c>>16),(byte)(c>>8),(byte)c);
        }
        private static Brush Ink(uint color)
        {
            var b=new SolidColorBrush(C(color)); b.Freeze(); return b;
        }
        private static Brush Wash(double x,double y,params uint[] stops)
        {
            var b=new LinearGradientBrush { StartPoint=new Point(0,0),EndPoint=new Point(x,y) };
            for(int i=0;i<stops.Length;i++) b.GradientStops.Add(new GradientStop(C(stops[i]),i/(double)(stops.Length-1)));
            b.Freeze(); return b;
        }
        private static Brush Bloom(uint c)
        {
            Color a=C(c);
            var b=new RadialGradientBrush(a,Color.FromArgb(0,a.R,a.G,a.B)); b.Freeze(); return b;
        }
        private static Pen Stroke(uint c,double w)
        {
            var pen=new Pen(Ink(c),w) { StartLineCap=PenLineCap.Round, EndLineCap=PenLineCap.Round, LineJoin=PenLineJoin.Round };
            pen.Freeze(); return pen;
        }
        private static readonly Pen Gold=Stroke(0xffcf74,.69), LightRim=Stroke(0xffffdb,.48), Seam=Stroke(0x65944930,.23),
            Hem=Stroke(0xc9ffecd0,.39), Thread=Stroke(0xb3483326,.23), Shroud=Stroke(0xe6292632,.52),
            Stay=Stroke(0xbedfc7a1,.31), Ratline=Stroke(0x98513733,.19), Carve=Stroke(0xcfefab50,.35),
            Wood=Stroke(0x421d29,1.47), Dark=Stroke(0x102332,.69), Copper=Stroke(0xbd6434,.57),
            LampDetail=Stroke(0x492835,.38), Trim=Stroke(0x07536a,1.27), FoamLine=Stroke(0xdff4ffff,.61);
        private static readonly Brush Hull=Wash(0,1,0x12273b,0x193a51,0x0a233a,0x081e35,0x107188),
            Stern=Wash(.28,.85,0x527084,0x143448,0x0a192d,0x10405a),
            Keel=Wash(0,1,0x37dee3,0x097090,0x09334b), GoldPlate=Wash(.42,.81,0xfff4bd,0xf2a945,0xffdc8d,0x995427),
            Lamps=Wash(0,1,0xff913e,0xffffa9,0xffbe53), Flame=Ink(0xfff9bd), GoldInk=Ink(0xffc46f), Umber=Ink(0x552b2a),
            Deck=Wash(0,1,0xf0b262,0xa55b30,0x402330), Cobalt=Ink(0x07355c),
            Canvas=Wash(.89,.32,0xbd7153,0xf4ce94,0xfff6cc,0xfffff3,0xffe5b5,0xd58856),
            Topsail=Wash(.91,.35,0xdb8760,0xffe3ad,0xffffe4,0xffefc2,0xffd79a),
            Foresail=Wash(.88,.26,0xb47555,0xffdfa2,0xfff5c8,0xffeacf,0xe9a766),
            Seaming=Wash(0,1,0x0afffffa,0x6ffffffd,0x03ffecd7),
            Sun=Bloom(0xc2ffad2e), WhiteSun=Bloom(0xfff9ffd5),
            Flax=Ink(0x89fff9bd), Red=Wash(.94,.12,0x9e2445,0xff654a,0xff4235,0xb52a40,0xf25436),
            SailShade=Ink(0x39aa522f), Jewel=Wash(.83,.31,0x14485a,0x2a8f95,0x1d6070),
            Foam=Ink(0xfffeff), Spray=Ink(0x93acf7ff), BowWave=Wash(0,1,0xbaffffff,0xc528dfef,0x513073a9);

        // The full-screen voyage is lit by a blue moon. Do not recolor the desktop.
        private static readonly Brush Silk=Wash(.9,.42,0x12466d,0x87c8da,0xdeffff,0x8bbfcf,0x22496a,0x0d2443),
            MistSilk=Wash(.91,.24,0x12365c,0x48849c,0x95cee1,0xf1fffe,0x4081a5),
            Banner=Wash(.94,.1,0x76e7fd,0x0d7288,0x082a4b,0x31c6dc,0x0d496a),
            Fold=Ink(0x55203055);
        private static readonly Pen BlueSeam=Stroke(0x69205d76,.21);

        // Tiny profile and cinematic orbit use the same world-space stations.
        private struct Camera
        {
            internal DrawingContext D;
            internal double Time, Wind, S, Co, Elevation;
            internal bool Detail, Distant;
            internal Camera(DrawingContext d,double t,double view,bool reduced,bool detail)
            {
                D=d; view=Math.Max(0,Math.Min(1,view)); Time=t; Wind=reduced?.32:1; Detail=detail; Distant=false;
                S=Math.Sin(view*Math.PI*.5); Co=Math.Cos(view*Math.PI*.5);
                Elevation=detail ? .068+.078*S : .045;
            }
            internal Point P(double x,double h,double z)
            {
                double depth=S*x-Co*z;
                double perspective=535/(535+depth-Elevation*h);
                return new Point((Co*x+S*z)*perspective,(-h-Elevation*depth)*perspective);
            }
            internal void Segment(Pen pen,double x1,double h1,double z1,double x2,double h2,double z2)
            {
                D.DrawLine(pen,P(x1,h1,z1),P(x2,h2,z2));
            }
            internal void Dot(Brush b,Point p,double radius) { D.DrawEllipse(b,null,p,radius,radius); }
            internal void Glow(Point p,double k)
            {
                D.DrawEllipse(Sun,null,p,6*k,6*k);
                D.DrawEllipse(WhiteSun,null,p,2*k,2*k);
                Dot(Flame,p,.55*k);
            }
        }
        private static void Quad(DrawingContext d,Brush b,Pen pen,Point a,Point e,Point f,Point g)
        {
            var path=new StreamGeometry();
            using(var c=path.Open())
            {
                c.BeginFigure(a,true,true);
                c.LineTo(e,true,false); c.LineTo(f,true,false); c.LineTo(g,true,false);
            }
            path.Freeze(); d.DrawGeometry(b,pen,path);
        }
        private static Point Mid(Point a,Point b,double fraction)
        {
            return new Point(a.X+(b.X-a.X)*fraction,a.Y+(b.Y-a.Y)*fraction);
        }
        private static void Diamond(DrawingContext d,Point p,double w,double h,Brush ink)
        {
            Quad(d,ink,null,new Point(p.X,p.Y-h),new Point(p.X+w,p.Y),new Point(p.X,p.Y+h),new Point(p.X-w,p.Y));
        }

        // Each hull strake follows the same flared plan and sheer curves.
        private static readonly double[] Station={-82,-73,-57,-28,0,29,53,74,86};
        private static readonly double[] Breadth={14,16,18,19,19,18,15,8,0};
        private static readonly double[] Rail={27,26,21,18,17,17.5,18,21,25};
        private static void RailPoint(int i,double v,out double x,out double h,out double z)
        {
            double s=Station[i];
            x=s*(1-.025*v-.059*v*v*v);
            h=Rail[i]-(Rail[i]+12)*v;
            z=Breadth[i]*(1+.1*v-.44*v*v);
        }
        private static Point StationPoint(Camera cam,int i,double v,double side)
        {
            double x,h,z;
            RailPoint(i,v,out x,out h,out z);
            return cam.P(x,h,z*side);
        }
        private static Point RailAnchor(Camera cam,double x,double side)
        {
            int i=1;
            while(i<Station.Length-1 && x>Station[i])i++;
            double f=(x-Station[i-1])/(Station[i]-Station[i-1]);
            return Mid(StationPoint(cam,i-1,0,side),StationPoint(cam,i,0,side),f);
        }
        private static void HullStrip(Camera cam,double top,double bottom,double near,double far,Brush color,Pen edge,int last)
        {
            var g=new StreamGeometry();
            using(var c=g.Open())
            {
                c.BeginFigure(StationPoint(cam,0,top,far),true,true);
                for(int i=1;i<=last;i++)c.LineTo(StationPoint(cam,i,top,far),true,true);
                if(bottom-top>.2)
                    for(int j=1;j<8;j++)c.LineTo(StationPoint(cam,last,top+(bottom-top)*j/8,near),true,true);
                for(int i=last;i>=0;i--)c.LineTo(StationPoint(cam,i,bottom,near),true,true);
                if(bottom-top>.2)
                    for(int j=7;j>0;j--)c.LineTo(StationPoint(cam,0,top+(bottom-top)*j/8,far),true,true);
            }
            g.Freeze();cam.D.DrawGeometry(color,edge,g);
        }

        private static void Chain(Camera cam,Pen pen,double layer,int last)
        {
            Point a=StationPoint(cam,0,layer,1);
            for(int i=1;i<=last;i++)
            {
                Point b=StationPoint(cam,i,layer,1);
                cam.D.DrawLine(pen,a,b);a=b;
            }
        }
        private static void Cabin(Camera cam)
        {
            var d=cam.D;
            double glow=.99+cam.Wind*.13*Math.Cos(cam.Time*3.48);
            // Side gallery and tiered quarterdeck.
            Quad(d,Stern,Carve,cam.P(-85,33,15),cam.P(-59,27,17),cam.P(-57,19,18),cam.P(-82,24,15));
            cam.Segment(Gold,-85,33.5,15,-59,27.7,17);
            cam.Segment(Carve,-85,31.8,15,-59,26.2,17);
            cam.Segment(Gold,-82,23.5,15,-57,18.4,18);
            double sideWidth=cam.P(-59,27,17).X-cam.P(-85,33,15).X;
            double sideLight=Math.Min(1,Math.Max(0,sideWidth/17));
            for(int i=0;i<6;i++)
            {
                double x=-82+i*3.65,y=28.5-i*.96;
                var p=cam.P(x,y,16+i*.32);
                d.DrawEllipse(Sun,null,p,4*glow*sideLight,4*glow);
                d.DrawEllipse(Lamps,Carve,p,1.14*sideLight,1.45);
                if(cam.Detail)d.DrawLine(LampDetail,new Point(p.X-1.2*sideLight,p.Y),new Point(p.X+1.2*sideLight,p.Y));
            }
            double span=cam.P(-85,34,16).X-cam.P(-85,34,-16).X;
            if(span>0)
            {
                double visibility=Math.Min(1,span/18);
                var transom=new StreamGeometry();
                using(var c=transom.Open())
                {
                    c.BeginFigure(StationPoint(cam,0,0,-1),true,true);
                    for(int j=0;j<=8;j++)c.LineTo(StationPoint(cam,0,j/8.0,1),true,true);
                    for(int j=8;j>0;j--)c.LineTo(StationPoint(cam,0,j/8.0,-1),true,true);
                }
                transom.Freeze();
                d.DrawGeometry(Stern,Dark,transom);
                Quad(d,Deck,Carve,cam.P(-85,34,-16),cam.P(-59,27,-17),cam.P(-59,27,17),cam.P(-85,34,16));
                Quad(d,Hull,Gold,cam.P(-85,34,-16),cam.P(-85,34,16),cam.P(-82,22,15),cam.P(-82,22,-15));
                Quad(d,Deck,Carve,cam.P(-82,22,-15),cam.P(-82,22,15),cam.P(-81,20,15),cam.P(-81,20,-15));
                for(int i=-3;i<=3;i++)
                {
                    var center=cam.P(-84,27.7,i*4);
                    d.DrawEllipse(Sun,null,center,5*glow*visibility,5*glow);
                    Quad(d,Lamps,Carve,cam.P(-84,30.8,i*4-1.4),cam.P(-84,30.8,i*4+1.4),cam.P(-84,24.8,i*4+1.4),cam.P(-84,24.8,i*4-1.4));
                    cam.Segment(LampDetail,-84,30.8,i*4,-84,24.8,i*4);
                    cam.Segment(LampDetail,-84,28,i*4-1.4,-84,28,i*4+1.4);
                }
                for(int sign=-1;sign<=1;sign+=2){
                    cam.Segment(Gold,-82,19,0,-82,22,14*sign);
                    cam.Segment(Carve,-82,14,0,-82,19,13*sign);
                    cam.Segment(Trim,-78,5,0,-78,9,12*sign);
                    cam.Segment(Gold,-78,6,0,-78,10,12*sign);
                    cam.Segment(Gold,-85,33,0,-85,37,5*sign);
                    cam.Segment(Gold,-85,37,5*sign,-85,33,14*sign);
                }
                Compass(d,cam.P(-82,16,0),span*.104,4.1);
            }
            for(int j=-1;j<=1;j+=2)
            {
                cam.Segment(Wood,-85,33,15*j,-85,40,15*j);
                Point p=cam.P(-85,39,15*j);
                d.DrawEllipse(GoldPlate,Dark,p,1.9*cam.S+.86,2.1);
                cam.Glow(p,1.26*glow);
            }
        }
        private static void Compass(DrawingContext d,Point p,double w,double h)
        {
            d.DrawEllipse(Jewel,Carve,p,w*.67,h*.67);
            Diamond(d,p,w,h*.18,GoldPlate);
            Diamond(d,p,w*.21,h,GoldPlate);
            d.DrawEllipse(Flame,null,p,w*.145,h*.145);
        }
        private static int VisibleStations(Camera cam,int side)
        {
            // Cull the run of windows past the hull's tangent, where the far
            // end would otherwise fold over the near side during the orbit.
            double x=StationPoint(cam,0,0,side).X;
            for(int i=1;i<Station.Length;i++)
            {
                double next=StationPoint(cam,i,0,side).X;
                if(side*(next-x)<=0)return i-1;
                x=next;
            }
            return Station.Length-1;
        }
        private static void Planks(Camera cam)
        {
            var d=cam.D;
            int last=VisibleStations(cam,1),port=VisibleStations(cam,-1);
            if(port>0)HullStrip(cam,0,1,-1,-1,Hull,Dark,port);
            HullStrip(cam,0,0,1,-1,Deck,Gold,Station.Length-1);
            for(int i=2;i<=7;i++)
            {
                Point a=StationPoint(cam,i,0,1), b=StationPoint(cam,i-1,0,1);
                double h=3.5;
                d.DrawLine(Gold,new Point(a.X,a.Y-h),new Point(b.X,b.Y-h));
                for(int j=0;j<5;j++)
                {
                    Point u=Mid(a,b,j*.2);
                    d.DrawLine(Carve,u,new Point(u.X,u.Y-h));
                }
            }
            HullStrip(cam,0,1,1,1,Hull,Dark,last);
            HullStrip(cam,.56,1,1,1,Keel,null,last);
            HullStrip(cam,.09,.165,1,1,GoldPlate,null,last);
            Chain(cam,Gold,0,last);Chain(cam,Carve,.23,last);Chain(cam,Gold,.46,last);
            Chain(cam,LightRim,.53,last);
            if(cam.Detail)for(int j=0;j<5;j++)Chain(cam,Ratline,.6+.058*j,last);
            for(int i=1;i<=last;i++)
            {
                Point a=StationPoint(cam,i-1,.34,1), b=StationPoint(cam,i,.34,1);
                int count=i<3?2:4;
                for(int j=0;j<count;j++)
                {
                    Point p=Mid(a,b,(j+.5)/count);
                    double visibility=Math.Min(1,Math.Max(0,(b.X-a.X)/(count*2.8)));
                    if(visibility<.24) continue;
                    double glow=(.91+.17*cam.Wind*Math.Cos(i*15.6+j*1.7+cam.Time*3.57))*visibility;
                    d.DrawEllipse(Sun,null,p,3.2*glow,3*glow);
                    d.DrawEllipse(Flame,Carve,p,1.08*visibility+.15,1.2*visibility);
                    if(cam.Detail)
                    {
                        var v=Mid(StationPoint(cam,i-1,.12,1),StationPoint(cam,i,.12,1),(j+.5)/count);
                        d.DrawLine(LampDetail,new Point(v.X-.49,v.Y+1),new Point(v.X+.16,v.Y-1));
                    }
                }
            }
            // Golden prow, carving and long bowsprit.
            Quad(d,GoldPlate,null,cam.P(70,22,9),cam.P(91,26,0),cam.P(78,20,5),cam.P(85,17,2));
            for(int i=0;i<4;i++)Diamond(d,cam.P(70+i*3,20+i*.42,8-i),1.28,1.51,GoldPlate);
            cam.Segment(Wood,58,20,0,108,38,0);
            cam.Segment(Gold,58,20.5,0,108,38.5,0);
            cam.Segment(Shroud,108,38,0,82,10,0);
            cam.Segment(Stay,102,36,0,85,18,0);
            cam.Glow(cam.P(105,37.2,0),1.18+.17*Math.Sin(cam.Time*2.35));
        }

        private static void Flag(Camera cam,double x,double h,double length,double thickness)
        {
            double wave=cam.Time*5.1+x*.077, k=cam.Wind;
            Point a=cam.P(x,h,0),b=cam.P(x,h-thickness,0);
            var g=new StreamGeometry();
            using(var c=g.Open())
            {
                c.BeginFigure(a,true,true);
                for(int i=1;i<=12;i++)
                {
                    double u=i/12.0,s=Math.Sin(wave-u*7.4);
                    c.LineTo(cam.P(x-u*length,h+u*(1.3+2.7*k*s),-u*(.56*length+2.5*k*Math.Cos(wave-u*8.1))),true,false);
                }
                c.LineTo(cam.P(x-length*.72,h-thickness*.38+1.9*k*Math.Sin(wave-5.4),-length*.39),true,false);
                for(int i=12;i>=1;i--)
                {
                    double u=i/12.0;
                    c.LineTo(cam.P(x-u*length,h-thickness+u*(2.3+2.7*k*Math.Sin(wave-u*7.4)),-u*(.56*length+2.5*k*Math.Cos(wave-u*8.1))),true,false);
                }
                c.LineTo(b,true,false);
            }
            g.Freeze(); cam.D.DrawGeometry(cam.Detail?Banner:Red,null,g);
            cam.Dot(GoldInk,a,1.06);
        }

        // The cloth is fixed to the yard. Its full belly follows the wind,
        // with a little scallop across the loose foot and connected seam lines.
        private struct Sail
        {
            private readonly double x,h,width,length,billow,twist,left;
            private readonly Camera cam;
            internal Sail(Camera camera,double station,double elevation,double halfWidth,double drop)
            {
                cam=camera; x=station; h=elevation; width=halfWidth; length=drop;
                double phase=cam.Time*2.85+elevation*.036-station*.067;
                billow=length*(.33+cam.Wind*(.052*Math.Sin(phase)+.021*Math.Sin(phase*2.6)));
                twist=cam.Wind*Math.Cos(phase*.9);
                left=.674+cam.Wind*.022*Math.Sin(phase*.66);
            }
            internal Point P(double u,double v)
            {
                double t=4*v*(1-v);
                double belly=(.83+.17*u)*billow*t*(1-.12*u*u);
                double free=v*v*(1-u*u);
                double axis=u*width*(1+.17*v+.024*t);
                return cam.P(x+axis*left+belly+v*1.7+free*1.9,
                    h-length*v+v*u*twist*.57+free*(3.33+.78*twist)+.93*u*u,
                    axis*.759-belly*.49+twist*v*1.34);
            }
            internal void Paint(Brush fabric,bool emblem)
            {
                var d=cam.D;
                var g=new StreamGeometry();
                using(var c=g.Open())
                {
                    c.BeginFigure(P(-1,0),true,true);
                    c.QuadraticBezierTo(P(0,0),P(1,0),true,true);
                    c.QuadraticBezierTo(Arc(1),P(1,1),true,true);
                    c.QuadraticBezierTo(Middle(P(-1,1),P(0,1),P(1,1)),P(-1,1),true,true);
                    c.QuadraticBezierTo(Arc(-1),P(-1,0),true,true);
                }
                g.Freeze();
                d.DrawGeometry(fabric,Hem,g);
                var shadow=new StreamGeometry();
                using(var c=shadow.Open())
                {
                    c.BeginFigure(P(-1,0),true,true);
                    c.QuadraticBezierTo(Arc(-1),P(-1,1),true,true);
                    c.QuadraticBezierTo(P(-.38,.53),P(-.66,.05),true,true);
                }
                shadow.Freeze();
                d.DrawGeometry(cam.Detail?Fold:SailShade,null,shadow);
                var seams=new StreamGeometry();
                using(var c=seams.Open())
                {
                    int n=cam.Detail && !cam.Distant?7:3;
                    for(int j=1-n;j<n;j++)
                    {
                        double u=j/(double)n;
                        c.BeginFigure(P(u,0),false,false);
                        c.QuadraticBezierTo(Arc(u),P(u,1),true,true);
                    }
                    c.BeginFigure(P(-1,.93),false,false);
                    c.QuadraticBezierTo(Middle(P(-1,.93),P(0,.93),P(1,.93)),P(1,.93),true,true);
                }
                seams.Freeze();
                d.DrawGeometry(null,cam.Detail?BlueSeam:Seam,seams);
                if(cam.Detail)
                {
                    var gleam=new StreamGeometry();
                    using(var c=gleam.Open())
                    {
                        c.BeginFigure(P(.33,.05),true,true);
                        c.QuadraticBezierTo(Arc(.52),P(.41,.94),true,true);
                        c.QuadraticBezierTo(Arc(.35),P(.33,.05),true,true);
                    }
                    gleam.Freeze();
                    d.DrawGeometry(Seaming,null,gleam);
                }
                if(emblem)Compass(d,P(-.08,.47),.219*width,.279*length);
                d.DrawLine(Wood,P(-1.09,0),P(1.09,0));
                d.DrawLine(Gold,P(-1.09,0),P(1.09,0));
                d.DrawLine(Thread,P(-1,0),P(-1,1));
                d.DrawLine(Thread,P(1,0),P(1,1));
                d.DrawLine(Thread,P(-1.09,0),cam.P(x,h+10,0));
                d.DrawLine(Thread,P(1.09,0),cam.P(x,h+10,0));
            }
            private Point Arc(double u)
            {
                return Middle(P(u,0),P(u,.5),P(u,1));
            }
            private static Point Middle(Point start,Point mid,Point end)
            {
                return new Point(2*mid.X-(start.X+end.X)*.5,2*mid.Y-(start.Y+end.Y)*.5);
            }
        }

        private static void Triangular(Camera cam,double x,double y,double foot,double length,double depth,double offset,Brush fabric)
        {
            var d=cam.D;
            double swell=cam.Wind*Math.Sin(cam.Time*3.8+offset*.48);
            var head=cam.P(x,y,offset);
            var clew=cam.P(x+length,foot+3,offset);
            var tack=cam.P(x+1,foot-1,offset);
            var mid1=cam.P(x+.3*length+1.56*swell,(y+foot)/2,offset+depth);
            var mid2=cam.P(x+.5*length,foot+3+swell,offset+depth);
            var a=new StreamGeometry();
            using(var c=a.Open())
            {
                c.BeginFigure(head,true,true);
                c.LineTo(clew,true,false);
                c.QuadraticBezierTo(mid2,tack,true,true);
                c.QuadraticBezierTo(mid1,head,true,true);
            }
            a.Freeze();
            d.DrawGeometry(fabric,Hem,a);
            var b=new StreamGeometry();
            using(var c=b.Open())
            {
                c.BeginFigure(head,false,false);
                c.QuadraticBezierTo(mid1,tack,true,true);
                for(int i=1;i<=3;i++)
                {
                    double f=i/4.0;
                    c.BeginFigure(Mid(head,clew,f),false,false);
                    c.QuadraticBezierTo(Mid(mid1,clew,f),Mid(tack,clew,f),true,true);
                }
            }
            b.Freeze();
            d.DrawGeometry(null,cam.Detail?BlueSeam:Seam,b);
        }
        private static void Mast(Camera cam,int index)
        {
            var d=cam.D;
            double x=index==0?42:index==1?-8:-55, h=index==0?105:index==1?120:88;
            double basket=h*.63, width=index==0?25:index==1?29:20;
            double foot=index==0?30:index==1?28:35;
            cam.Segment(Wood,x,17,0,x,h,0);
            cam.Segment(Copper,x+.31,19,.53,x+.31,h,.53);
            d.DrawLine(Stay,RailAnchor(cam,x-18,-1),cam.P(x,h-8,0));
            d.DrawLine(Stay,RailAnchor(cam,x+11,-1),cam.P(x,basket,0));
            var p=cam.P(x,basket,0);
            d.DrawEllipse(Umber,Gold,p,3.8,1.41);
            Flag(cam,x,h,index==1?30:18,index==1?7.8:5.4);
            double top=h-11.5, usable=top-foot;
            var course=new Sail(cam,x,top-usable*.57,width,usable*.43);
            var topsail=new Sail(cam,x,top-usable*.245,width*.83,usable*.33);
            var royal=new Sail(cam,x,top,width*.61,usable*.25);
            course.Paint(cam.Detail?Silk:Canvas,index==1);
            topsail.Paint(cam.Detail?MistSilk:index==0?Foresail:Topsail,false);
            royal.Paint(cam.Detail?Silk:Topsail,false);
            d.DrawLine(Thread,course.P(-1,1),RailAnchor(cam,x-19,1));
            d.DrawLine(Thread,course.P(1,1),RailAnchor(cam,x+18,1));
            // Narrow vertical ladder on the shrouds.
            double baseX=x-10;
            Point a=RailAnchor(cam,baseX-6,1),b=RailAnchor(cam,baseX+4,1),join=cam.P(x,basket+2,0);
            d.DrawLine(Shroud,a,join);d.DrawLine(Shroud,b,join);
            if(cam.Detail && !cam.Distant)
            {
                d.DrawLine(Ratline,Mid(a,b,.5),join);
                for(int i=1;i<15;i++)
                {
                    double f=i*.061;
                    d.DrawLine(Ratline,Mid(a,join,f),Mid(b,join,f));
                }
            }
            cam.Glow(cam.P(x,h-2,0),.68+.1*Math.Sin(cam.Time*3+x));
        }


        private static void LowerWorks(Camera cam)
        {
            cam.Segment(Shroud,-84,33,0,-55,80,0);
            cam.Segment(Shroud,-55,83,0,-8,116,0);
            cam.Segment(Stay,-55,75,0,-8,109,0);
            cam.Segment(Shroud,-8,116,0,42,97,0);
            cam.Segment(Shroud,-8,111,0,42,23,0);
            cam.Segment(Shroud,42,97,0,108,38,0);
            cam.Segment(Stay,42,87,0,99,35,0);
            cam.Segment(Stay,42,95,0,83,22,0);
            Triangular(cam,61,78,36,44,5,-3,cam.Detail?MistSilk:Topsail);
            Triangular(cam,56,70,28,37,3,8,cam.Detail?Silk:Foresail);
            Planks(cam);
        }
        private static void Render(Camera cam)
        {
            if(cam.Detail)LowerWorks(cam);
            else
            {
                cam.D.DrawDrawing(Profile.Base);
                cam.Glow(cam.P(105,37.2,0),.78+.19*cam.Wind*Math.Sin(cam.Time*2.35));
            }
            Rigging(cam);
            if(cam.Detail) Cabin(cam);
            else
            {
                cam.D.DrawDrawing(Profile.Stern);
                double pulse=1+.29*cam.Wind*Math.Cos(cam.Time*3.48);
                cam.Glow(cam.P(-85,39,15),pulse);
                for(int i=1;i<8;i++)
                {
                    double f=.5+.5*Math.Sin(cam.Time*2.69+1.91*i);
                    var p=Mid(StationPoint(cam,i-1,.34,1),StationPoint(cam,i,.34,1),i<3?.25:.375);
                    cam.Dot(Sun,p,.4+cam.Wind*3.7*f);
                }
            }
        }
        private static void Rigging(Camera cam)
        {
            Mast(cam,0);Mast(cam,1);
            Triangular(cam,-58,75,39,-29,4,9,cam.Detail?MistSilk:Foresail);
            cam.Segment(Wood,-59,39,9,-89,41,9);
            cam.Segment(Gold,-59,39,9,-89,41,9);
            Mast(cam,2);
        }
        // At the end of the orbit the camera holds a fixed bearing. Keep the
        // small hull in two plates while the sails and pennants still catch wind.
        internal sealed class DistantRig
        {
            internal const double Bearing=.73;
            private readonly DrawingGroup hull,cabin;
            internal DistantRig(bool reduced)
            {
                hull=Build(false,reduced);cabin=Build(true,reduced);
            }
            private static DrawingGroup Build(bool aft,bool reduced)
            {
                var part=new DrawingGroup();
                using(var dc=part.Open())
                {
                    var cam=new Camera(dc,6.68*(reduced?.52:1),Bearing,reduced,true);
                    if(aft)Cabin(cam);else LowerWorks(cam);
                }
                part.Freeze();
                return OceanStageArt.Plate(part,3);
            }
            internal void Draw(DrawingContext dc,double seconds,bool reduced)
            {
                var cam=new Camera(dc,seconds*(reduced?.52:1),Bearing,reduced,true);
                cam.Distant=true;
                dc.DrawDrawing(hull);
                Rigging(cam);
                dc.DrawDrawing(cabin);
            }
        }

        internal static void DrawHero(DrawingContext d,double seconds,double view,bool reduced)
        {
            Render(new Camera(d,seconds*(reduced?.52:1),view,reduced,true));
        }

        // Keep the static portions of the small, fixed-view rig in frozen
        // groups. The orbit never needs to build or retain this profile.
        private static class Profile
        {
            internal const double View=.045;
            internal static readonly DrawingGroup Base=Layer(false), Stern=Layer(true), Wake=MakeWake();
            internal static readonly RectangleGeometry Bounds=Clip();
            private static DrawingGroup Layer(bool stern)
            {
                var group=new DrawingGroup();
                using(var d=group.Open())
                {
                    var camera=new Camera(d,0,View,false,false);
                    if(stern) Cabin(camera);
                    else LowerWorks(camera);
                }
                group.Freeze();return group;
            }
            private static RectangleGeometry Clip()
            {
                var clip=new RectangleGeometry(new Rect(0,-7,214,104));
                clip.Freeze();return clip;
            }
        }
        private static DrawingGroup MakeWake()
        {
            var g=new DrawingGroup();
            using(var d=g.Open())
            {
                d.DrawGeometry(BowWave,null,Geometry.Parse("M-3,0 C10,-4 23,-10 39,-7 Q63,-2 87,-1 L185,-7 Q202,-15 219,-8 Q205,-10 202,-4 Q207,-4 221,-2 L219,2 L6,2 Z"));
                d.DrawGeometry(null,FoamLine,Geometry.Parse("M0,0 Q23,-9 48,-7 M9,1 C21,-1 44,-9 69,-6 M176,-8 Q202,-19 212,-14 M178,-5 Q201,-11 216,-8"));
            }
            g.Freeze();return g;
        }
        internal static void Draw(DrawingContext d,double seconds,bool reduced)
        {
            double t=seconds*(reduced?.52:1),k=reduced?.36:1;
            double angle=k*(.037*Math.Sin(t*1.73)+.019*Math.Cos(t*2.8));
            double x=97+k*(4.5*Math.Sin(t*1.07)+1.4*Math.Sin(t*2.66));
            double y=93.5+k*(1.7*Math.Sin(t*2.22)+.85*Math.Sin(t*3.92));
            double c=Math.Cos(angle),s=Math.Sin(angle);
            d.PushClip(Profile.Bounds);
            d.PushTransform(new MatrixTransform(c,s,-.78*s,.78*c,x,y));
            Render(new Camera(d,t,Profile.View,reduced,false));
            d.Pop();
            double choppy=1+k*(.27*Math.Sin(t*3.91)+.09*Math.Sin(t*6.75));
            d.PushTransform(new MatrixTransform(.9,0,0,choppy,x-88,96.5));
            d.DrawDrawing(Profile.Wake); d.Pop();
            if(!reduced)for(int i=0;i<35;i++)
            {
                double u=(t*(1.16+.027*(i%19))+i*.3771)%1;
                double range=12+(i*13%27), height=3+(i*17%15);
                double dx=i%3==0 ? -69-u*range*.56:77+u*(18+.23*range);
                double radius=(.36+.23*(i%4))*Math.Sin(u*Math.PI);
                d.DrawEllipse(i%2==0?Foam:Spray,null,new Point(x+dx,90-height*4*u*(1-u)),radius,radius*1.31);
            }
            d.Pop();
        }
    }
}
