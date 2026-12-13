using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;

namespace GlassDesk
{
    internal enum OceanSurface { Dock, Files, Clock, Music, Quota, Library }

    // Reusable ocean artwork in device-independent pixels. Motion lives in OceanMotion.cs.
    internal static class OceanTheme
    {
        internal static bool Is(string key) { return string.Equals(key, "ocean", StringComparison.OrdinalIgnoreCase); }
        internal static bool Active { get { return Is(FestivalEngine.GetCurrentActiveKey()); } }
        internal static bool Reduced { get { var cfg = FestivalEngine.EffectiveSettings; return cfg != null && cfg.ReducedFlashMode; } }
        internal static bool CanPlay { get { var cfg = FestivalEngine.EffectiveSettings; return Active && cfg != null && cfg.EasterEggsEnabled; } }
        internal static void Play(Window owner) { if (CanPlay) OceanStageWindow.Play(owner, Reduced); }

        private static Color C(uint c)
        {
            return Color.FromArgb((byte)(c < 0x1000000 ? 255 : c >> 24), (byte)(c >> 16), (byte)(c >> 8), (byte)c);
        }
        internal static Brush B(uint c) { return new SolidColorBrush(C(c)); }
        internal static Pen P(uint c, double w)
        {
            return new Pen(B(c), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        }
        internal static Brush Grad(double angle, params uint[] values)
        {
            var b = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(Math.Cos(angle), Math.Sin(angle)) };
            for (int i = 0; i < values.Length; i++) b.GradientStops.Add(new GradientStop(C(values[i]), (double)i / (values.Length - 1)));
            return b;
        }
        internal static Brush V(params uint[] values) { return Grad(Math.PI * .5, values); }
        internal static void Glow(DrawingContext d, double x, double y, double rx, double ry, uint c)
        {
            Color start = C(c);
            var fade = new RadialGradientBrush(start, Color.FromArgb(0, start.R, start.G, start.B));
            d.DrawEllipse(fade, null, new Point(x,y), rx, ry);
        }
        private static void Dot(DrawingContext d, double x, double y, double radius, uint c)
        {
            d.DrawEllipse(B(c), null, new Point(x,y), radius, radius);
        }
        internal static void Fill(DrawingContext d, Brush b, string path) { d.DrawGeometry(b, null, Geometry.Parse(path)); }
        private static void Line(DrawingContext d, uint c, double w, string path) { d.DrawGeometry(null, P(c,w), Geometry.Parse(path)); }
        internal static void At(DrawingContext d, double x, double y, double sx, double sy)
        {
            d.PushTransform(new MatrixTransform(sx,0,0,sy,x,y));
        }
        internal static DrawingGroup Make(Action<DrawingContext> paint)
        {
            var g = new DrawingGroup();
            using (var d = g.Open()) paint(d);
            g.Freeze();
            return g;
        }
        private static DrawingImage Image(DrawingGroup g) { var i = new DrawingImage(g); i.Freeze(); return i; }
        internal static void Spark(DrawingContext d, double x, double y, double r, uint c)
        {
            At(d,x,y,r,r);
            Fill(d, B(c), "M0,-1 Q.06,-.09 .72,0 Q.06,.06 0,1 Q-.06,.09 -.72,0 Q-.07,-.09 0,-1Z");
            d.Pop();
        }

        private static void Beacon(DrawingContext d)
        {
            // Wind-cut basalt, sea pines, white tower with a copper lantern room.
            Glow(d,121,29,79,74,0x8affc877);
            d.DrawEllipse(V(0xfff9d9,0xffda89,0xdf8355),null,new Point(121,36),29,29);
            Line(d,0x74fff8c6,.8,"M91,23 A33,33 0 0 1 154,36 M87,30 A36,36 0 0 1 124,0");
            Line(d,0xcef4fffc,1.1,"M-2,45 Q16,41 49,42 M122,52 L172,52 M141,49 L162,49 M127,54 L157,54");
            Fill(d,V(0x158698,0x0a3f62),"M9,93 L26,82 L48,79 L68,68 L83,73 L128,64 L150,78 L165,79 L180,89 L195,93Z");
            Fill(d,V(0x1a6174,0x08264d),"M-33,95 L3,88 L34,90 L63,76 L86,78 L101,69 L138,68 L164,87 L215,97Z");
            for(int i=0;i<9;i++)
            {
                double k=.52+.37*Math.Sin(i*1.7);
                At(d, i<4?52+8*i:99+7*i, i<4?79:76,k,k);
                Fill(d,B(0x063450),"M0,-32 L6,-18 L3,-18 L10,-6 L7,-7 L12,1 L-11,1 L-6,-8 L-9,-7 L-2,-19 L-5,-18Z");
                d.Pop();
            }
            Fill(d,Grad(0,0x7cbcc4,0xfff5dc,0xe4eee8,0x6697ad),"M96,39 L111,39 L116,77 L90,77Z");
            Fill(d,Grad(0,0x933854,0xff7d64,0x9c343a),"M95,46 L112,46 L113,54 L94,54Z M92,62 L114,62 L115,69 L91,69Z");
            Fill(d,B(0x143049),"M91,37 L115,37 L112,41 L94,41Z M96,36 L96,26 L110,26 L110,36Z M100,78 L100,72 Q103,68 106,72 L106,78Z M101,61 L101,56 L105,56 L105,61Z");
            Fill(d,V(0xff7959,0x7d3047),"M93,27 L103,18 L113,27Z");
            Line(d,0x163951,1.2,"M103,21 L103,14 M93,37 L93,33 L113,33 L113,37");
            d.DrawRectangle(B(0xffeb99),null,new Rect(98,28,10,8));
            Glow(d,102,32,26,24,0xc5fff38a); Dot(d,102,32,4,0xfffee6);
            Fill(d,V(0x104c71,0x041c39),"M21,94 L43,85 L75,84 L78,78 L109,75 L122,80 L135,80 L153,92 L180,96Z");
            Line(d,0x75e4f3,1,"M45,85 L75,84 L78,78 L108,75 M79,88 L95,83 M124,80 L135,80 L150,91");
        }
        private static void Branch(DrawingContext d, int depth, double length, double angle, uint c)
        {
            d.PushTransform(new RotateTransform(angle));
            d.DrawLine(P(c, .8+depth*1.1), new Point(0,1), new Point(0,-length));
            if(depth>0)
            {
                d.PushTransform(new TranslateTransform(0,-length));
                Branch(d,depth-1,length*.73,depth%2==1?-32:27,c);
                Branch(d,depth-1,length*.83,depth%2==1?21:-19,c);
                d.Pop();
            }
            else Dot(d,0,-length,1,0xffffcf);
            d.Pop();
        }
        private static void Reef(DrawingContext d)
        {
            Fill(d,V(0x72fdeb,0x158597,0x105083),"M0,0 Q12,-19 0,-45 Q18,-38 12,-5 Q28,-18 25,-41 Q40,-26 20,-3 Q43,-20 44,-29 Q51,-18 34,-5 Q53,-17 68,-10 L50,2Z");
            At(d,20,1,1,1);Branch(d,4,13,3,0xff937e);d.Pop();
            At(d,47,0,.7,.7);Branch(d,3,12,22,0xffcf92);d.Pop();
            Fill(d,V(0x87feea,0x18849a),"M16,1 Q1,-12 4,-25 Q17,-17 16,-7 Q19,-17 35,-22 Q31,-6 16,1Z M40,1 Q36,-15 44,-18 Q48,-8 40,1Z");
            Dot(d,37,-4,3,0xffd4b1); Dot(d,31,-5,2,0xff937c);
        }


        private static void Shell(DrawingContext d)
        {
            Fill(d,V(0xffebcc,0xf79092,0xbb4970),"M18,33 Q-2,19 3,13 Q5,8 10,9 Q10,3 16,4 Q21,-2 26,4 Q33,3 33,10 Q41,9 40,17 Q39,25 24,33Z");
            Line(d,0xffffcf,1.3,"M5,15 L18,28 M11,9 L19,26 M17,5 L20,22 M25,5 L23,22 M32,10 L24,26 M37,15 L24,28");
            Fill(d,V(0xcbfaff,0x399eb7,0x155189),"M2,25 Q22,31 41,25 Q35,39 21,38 Q7,38 2,25Z");
            d.DrawEllipse(new RadialGradientBrush(C(0xffffff),C(0x85bdde)){GradientOrigin=new Point(.35,.2)},P(0xe2ffff,1),new Point(21,23),9,9);
            Spark(d,16,17,6,0xfffdf4);
        }
        private static void Star(DrawingContext d)
        {
            d.DrawGeometry(V(0xffefd0,0xffae68,0xf36965),P(0xfff1cf,1.3),
                Geometry.Parse("M22,2 Q25,1 28,14 Q44,14 42,17 L31,25 Q34,42 31,40 L21,31 Q7,42 8,38 L12,25 Q-3,15 2,15 L15,14Z"));
            Line(d,0x98fff4cb,1.7,"M22,8 L21,22 L6,17 M37,17 L21,22 L29,34 M12,33 L21,22");
            Dot(d,21,22,3,0xffface);
        }
        private static void MoonBoat(DrawingContext d)
        {
            Glow(d,25,17,26,24,0x84ffe085);
            Fill(d,V(0xfffee6,0xfada86,0xf39c65),"M32,4 A16,16 0 1 0 41,24 Q23,31 22,15 Q22,8 32,4Z");
            Spark(d,35,13,6,0xfffee6);
            Spark(d,41,9,3,0xcfffff);
            Fill(d,V(0xc4ffff,0x339fbd),"M5,35 Q22,30 43,35 L36,42 H13Z");
            Line(d,0xf7ffff,1,"M3,35 Q23,31 46,35 M8,43 L40,43");
        }
        private static void Ray(DrawingContext d)
        {
            d.DrawGeometry(Grad(1.35,0x8bffef,0x48c6e9,0x2b67ab,0x17275a),P(0xd3ffff,1),
                Geometry.Parse("M3,22 Q2,10 19,4 Q14,9 16,11 Q37,9 48,20 Q26,16 29,26 Q44,46 27,43 Q32,39 18,29 Q7,27 3,22Z"));
            Line(d,0xb9fffa,1.1,"M4,22 Q10,19 9,14 M4,22 Q14,26 17,22 M28,26 Q47,26 53,39");
            Dot(d,9,18,1.6,0x0c2351);
            for(int i=0;i<9;i++) Dot(d,13+i%3*5,13+i/3*4,.9,0xe8ffff);
        }
        private static void Jelly(DrawingContext d)
        {
            Glow(d,22,17,22,22,0x93ffa491);
            for(int i=0;i<5;i++)
            {
                At(d,9+6*i,18,i%2==0?1:-1,1-.16*(i%3));
                Line(d,0xffc2bb,1.2,"M0,0 Q4,4 0,10 T0,20 T0,29"); d.Pop();
            }
            d.DrawGeometry(V(0xffda9f,0xf88383,0xb759b3),P(0xffecd6,1.2),
                Geometry.Parse("M3,21 C3,-6 41,-6 41,21 Q37,16 32,21 Q25,15 21,21 Q15,16 10,21 Q5,16 3,21Z"));
            Line(d,0xa3ffefcf,1,"M10,20 Q10,7 22,1 Q31,8 32,20 M21,20 L22,2");
            Spark(d,13,8,4,0xffffff);
        }
        internal static class Art
        {
            internal static readonly DrawingImage Moon=Image(Make(MoonBoat)), Manta=Image(Make(Ray)), Medusa=Image(Make(Jelly));
            internal static readonly DrawingImage Pearl=Image(Make(Shell)), Starfish=Image(Make(Star));
            internal static readonly DrawingGroup Tower=Make(Beacon), Coral=Make(Reef);
            internal static readonly DrawingImage Folder=MakeFolder(false), FolderHot=MakeFolder(true);
            internal static readonly DrawingGroup School=Make(delegate(DrawingContext d)
            {
                for(int i=0;i<7;i++)
                {
                    double f=i%3==0?.46:.32;
                    At(d, (i%4)*24+(i>3?11:0), (i>3?13:0)+Math.Sin(i*4)*5,f,f);
                    Fill(d,V(0xe9fff7,0x42d6e8),"M0,0 Q12,-15 30,-3 L42,-10 Q39,-2 42,9 L30,3 Q12,13 0,0Z");
                    d.Pop();
                }
            });
        }
        internal static DrawingImage Emblem(bool right) { return right?Art.Starfish:Art.Pearl; }
        internal static DrawingImage Folder(bool hover) { return hover?Art.FolderHot:Art.Folder; }
        private static DrawingImage MakeFolder(bool hover)
        {
            return Image(Make(delegate(DrawingContext d)
            {
                d.DrawGeometry(V(0x7bf5ef,0x0b597b),P(0xd5ffff,1.3), Geometry.Parse("M1,48 L1,9 Q1,3 7,3 H24 L31,9 H57 Q62,9 62,15 V48Z"));
                d.DrawRoundedRectangle(B(0xd8fff6),null,new Rect(6,12,51,32),4,4);
                d.DrawRoundedRectangle(V(hover?0x80fff9u:0x34cedau,0x197eab,0x103868),P(0x84fcff,1.3),new Rect(1,16,62,39),6,6);
                Fill(d,V(0xa091fff3,0x152ca2a9),"M2,37 Q12,27 33,38 Q50,47 62,32 V47 Q61,54 54,54 H9 Q2,54 2,48Z");
                Line(d,0xa9b9ffff,1.1,"M2,37 Q12,27 33,38 Q50,47 62,32");
                At(d,22,24,.55,.55);
                d.DrawDrawing((hover?Emblem(true):Emblem(false)).Drawing); d.Pop();
                Spark(d,47,27,4,0xffffff);
            }));
        }
        internal static void Hover(DrawingContext d,double w,double h)
        {
            d.DrawRoundedRectangle(V(0x4059e5ec,0x253770b9,0x8060eee8),P(0xb4baffff,1),new Rect(1,1,w-2,h-2),12,12);
            Glow(d,w*.5,h-3,w*.54,7,0xbb71fbe7);
            double size=Math.Min(w,h)*.31;
            d.DrawImage(Emblem(true),new Rect(w-size,h-size,size,size));
            Spark(d,6,6,5,0xfff8ce);
        }

        internal static DrawingGroup Water(double w, double h, double r, OceanSurface surface = OceanSurface.Dock)
        {
            return Make(delegate(DrawingContext d)
            {
                var rect=new Rect(0,0,w,h);
                d.PushClip(new RectangleGeometry(rect,r,r));
                d.DrawRectangle(V(0xdc187d98,0xe0094267,0xeb0a274d,0xf0061637),null,rect);
                Glow(d,w*.24,-h*.09,w*.51,h*.8,0xae28e1d4);
                Glow(d,w*.9,h*.66,w*.42,h*.85,0x714152b1);
                var rand=new Random(107+17*(int)surface);
                for(int i=0;i<Math.Min(28,w/48+3);i++)
                {
                    At(d,w*rand.NextDouble(),0,Math.Min(w*.21,48+rand.NextDouble()*90),h);
                    Fill(d,V(0x27c3ffff,0x01bcfeff),"M0,0 L.22,0 L-.44,1 L-1,1Z M.26,0 L.31,0 L-.29,1 L-.39,1Z");
                    d.Pop();
                }
                for(int i=0;i<Math.Min(96,w*h/1450);i++)
                {
                    double x=w*rand.NextDouble(), y=h*rand.NextDouble();
                    if(i%4==0) Dot(d,x,y,rand.NextDouble()*.9+.3,0x53d5ffff);
                }
                for(int i=0;i<3;i++)
                {
                    At(d,0,h-i*2,w,Math.Min(45,h*.24));
                    Fill(d,V(i==1?0x3920ceccu:0x4a2287b1u,0x180a3b7b),"M0,-1 Q.11,-.1 .3,-.35 T.61,-.36 T1,-.9 L1,1 H0Z");
                    d.Pop();
                }
                double sc=Math.Min(1,Math.Min(w/240,h/145));
                // Quiet corners beneath the spectrum, time and usage labels.
                if (surface==OceanSurface.Music || surface==OceanSurface.Quota || surface==OceanSurface.Clock) sc*=.54;
                At(d,1,h-1,sc,sc);d.DrawDrawing(Art.Coral);d.Pop();
                At(d,w-1,h-1,-sc*.82,sc*.85);d.DrawDrawing(Art.Coral);d.Pop();
                d.Pop();
                d.DrawRoundedRectangle(null,new Pen(V(0xe2c3fffe,0x5055e1ee,0x9979d5fe),1.2),new Rect(1,1,w-2,h-2),r,r);
            });
        }


        internal static double Scale(double w,double headroom,double scale)
        {
            return Math.Min(Math.Min(w/285.0,Math.Min(139,headroom)/106),scale);
        }
        internal static DrawingGroup Skyline(double w,double h,double radius,double scale,bool panel,OceanSurface surface=OceanSurface.Files)
        {
            var scene = new OceanSkyline(w,h,radius,scale,panel,surface);
            return Make(delegate(DrawingContext d) { scene.Draw(d,.4,false); });
        }
        internal static DrawingGroup Shoal { get { return Art.School; } }
        internal static readonly DrawingGroup Night = Make(delegate(DrawingContext d)
            {
                d.PushClip(new RectangleGeometry(new Rect(0,0,620,132),16,16));
                d.DrawRectangle(V(0x081a38,0x114069,0x23a6ac),null,new Rect(0,0,620,132));
                Glow(d,245,48,240,128,0x96178b9a);
                var rand=new Random(403);
                for(int i=0;i<100;i++)Dot(d,rand.NextDouble()*620,rand.NextDouble()*104,rand.NextDouble()+.25,0x9affffff);
                d.Pop();
            });
        internal static DrawingImage Banner()
        {
            var panel = new OceanBanner();
            return Image(Make(delegate(DrawingContext d){ panel.Draw(d,.8,false); }));
        }
    }

}
