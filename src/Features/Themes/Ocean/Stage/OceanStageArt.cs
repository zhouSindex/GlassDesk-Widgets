using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GlassDesk
{
    /// <summary>The Dragon's Song. All animation is evaluated from the same continuous clock.</summary>
    internal sealed partial class OceanStageArt
    {
        private DrawingContext c;
        private double w, t;
        private bool quiet;
        private readonly Dictionary<uint, SolidColorBrush> paints = new Dictionary<uint, SolidColorBrush>();
        private readonly Dictionary<uint, RadialGradientBrush> lights = new Dictionary<uint, RadialGradientBrush>();
        private readonly Dictionary<Brush, Dictionary<int, Pen>> pens = new Dictionary<Brush, Dictionary<int, Pen>>();
        
        private readonly Dictionary<string, LinearGradientBrush> fills = new Dictionary<string, LinearGradientBrush>();
        private const double Tau = Math.PI * 2;
        private static Point P(double x, double y) { return new Point(x, y); }
        private static double S(double a) { return Math.Sin(a); }
        private static double C(double a) { return Math.Cos(a); }
        private static double Mix(double x, double y, double a) { return x + (y - x) * a; }
        private static double Unit(double x) { return Math.Max(0, Math.Min(1, x)); }
        internal static double Ease(double a, double b, double x)
        {
            double f = Unit((x-a)/(b-a));
            return f*f*(3-2*f);
        }

        // A stable integer hash keeps particles coherent when the frame rate or the window size changes.
        private static double R(int i)
        {
            unchecked
            {
                uint x = (uint)(i + 531) * 2654435761u;
                x ^= x >> 16;
                x *= 0x7feb352du;
                x ^= x >> 15;
                x *= 0x846ca68bu;
                return (x ^ (x >> 16)) / 4294967296.0;
            }
        }

        private static Color Ink(int rgb, int alpha)
        {
            return Color.FromArgb((byte)alpha, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        }
        private static uint Key(int rgb, double opacity)
        {
            return (uint)rgb | ((uint)Math.Round(31 * Unit(opacity)) << 24);
        }

        private SolidColorBrush B(int rgb, double opacity = 1)
        {
            uint key = Key(rgb, opacity);
            SolidColorBrush brush;
            if (paints.TryGetValue(key,out brush)) return brush;
            brush = new SolidColorBrush(Ink(rgb, (int)((key >> 24) * 255 / 31)));
            brush.Freeze();
            paints[key] = brush;
            return brush;
        }
        private Pen Line(Brush brush, double thickness)
        {
            // A small palette of stroke widths avoids a Freezable per droplet or coral branch.
            int weight = thickness < .1 ? 0 : Math.Max(1,(int)Math.Round(thickness*4));
            Dictionary<int, Pen> widths;
            if (!pens.TryGetValue(brush,out widths)) pens[brush] = widths = new Dictionary<int, Pen>();
            Pen pen;
            if (widths.TryGetValue(weight,out pen)) return pen;
            pen = new Pen(brush,weight==0?.036:weight*.25) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            pen.Freeze();
            widths[weight] = pen;
            return pen;
        }
        private Brush V(string key, int top, int mid, int bottom, double stop = .52, double a = 1, double b = 1, double d = 1)
        {
            LinearGradientBrush g;
            if (fills.TryGetValue(key, out g)) return g;
            g = new LinearGradientBrush { StartPoint = P(0,0), EndPoint = P(0,1) };
            g.GradientStops.Add(new GradientStop(Ink(top,(int)(255*a)),0));
            g.GradientStops.Add(new GradientStop(Ink(mid,(int)(255*b)),stop));
            g.GradientStops.Add(new GradientStop(Ink(bottom,(int)(255*d)),1));
            g.Freeze();
            fills[key] = g;
            return g;
        }
        private Brush Radiant(int rgb, double opacity)
        {
            uint key = Key(rgb, opacity);
            RadialGradientBrush g;
            if (lights.TryGetValue(key, out g)) return g;
            int alpha = (int)((key >> 24) * 255 / 31);
            g = new RadialGradientBrush();
            g.GradientStops.Add(new GradientStop(Ink(rgb,alpha),0));
            g.GradientStops.Add(new GradientStop(Ink(rgb,(int)(alpha*.36)),.44));
            g.GradientStops.Add(new GradientStop(Ink(rgb,0),1));
            g.Freeze();
            lights[key] = g;
            return g;
        }
        private void Glow(double x,double y,double rx,double ry,int rgb,double alpha)
        {
            if (alpha > .017) c.DrawEllipse(Radiant(rgb,alpha),null,P(x,y),rx,ry);
        }
        private void Oval(Brush color,double x,double y,double rx,double ry)
        {
            if(batching && rx<6 && ry<6) { SprayDot(color,x,y,rx,ry); return; }
            c.DrawEllipse(color,null,P(x,y),rx,ry);
        }
        private void Dash(Brush color, double width, double x1,double y1,double x2,double y2)
        {
            if(batching) { SprayTrail(color,width,x1,y1,x2,y2); return; }
            c.DrawLine(Line(color,width),P(x1,y1),P(x2,y2));
        }
        private void Spark(double x, double y, double sz, double alpha, int rgb)
        {
            if (alpha < .03) return;
            Glow(x,y,sz*2.7,sz*2.7,rgb,alpha*.44);
            Brush m = B(rgb,alpha);
            Oval(m,x,y,sz*.15,sz);
            Oval(m,x,y,sz*.85,sz*.12);
            Oval(B(0xfffef0,alpha),x,y,sz*.17,sz*.17);
        }
        private void Place(double x,double y,double sx,double sy,double angle)
        {
            Matrix m = new Matrix();
            m.Scale(sx,sy);
            if (angle != 0) m.Rotate(angle);
            m.Translate(x,y);
            c.PushTransform(new MatrixTransform(m));
        }

        // Freeze intricate, rigid vector pieces once per screening. Their individual
        // pivots, the changing silhouette, skin, whiskers and light remain live.
        internal static DrawingGroup Plate(DrawingGroup source,double scale)
        {
            Rect bounds=source.Bounds;
            bounds.Inflate(1,1);
            int width=(int)Math.Ceiling(bounds.Width*scale);
            int height=(int)Math.Ceiling(bounds.Height*scale);
            var visual=new DrawingVisual();
            using(var dc=visual.RenderOpen())
            {
                dc.PushTransform(new MatrixTransform(scale,0,0,scale,-bounds.X*scale,-bounds.Y*scale));
                dc.DrawDrawing(source);
                dc.Pop();
            }
            var map=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            map.Render(visual); map.Freeze();
            var result=new DrawingGroup();
            using(var dc=result.Open())
                dc.DrawImage(map,new Rect(bounds.X,bounds.Y,width/scale,height/scale));
            result.Freeze(); return result;
        }

        private sealed class Path
        {
            private readonly StreamGeometry geometry = new StreamGeometry();
            private readonly StreamGeometryContext ctx;
            internal Path(double x,double y,bool solid=true)
            {
                ctx = geometry.Open();
                ctx.BeginFigure(P(x,y),solid,solid);
            }
            internal Path L(double x,double y) { ctx.LineTo(P(x,y),true,false); return this; }
            internal Path Q(double x1,double y1,double x2,double y2) { ctx.QuadraticBezierTo(P(x1,y1),P(x2,y2),true,false); return this; }
            internal Path Curve(double x1,double y1,double x2,double y2,double x3,double y3)
            {
                ctx.BezierTo(P(x1,y1),P(x2,y2),P(x3,y3),true,false); return this;
            }
            internal StreamGeometry Finish() { ctx.Close(); geometry.Freeze(); return geometry; }
        }
        private void Fill(Brush b, Path path) { c.DrawGeometry(b,null,path.Finish()); }
        private void Stroke(Brush b, double width, Path path) { c.DrawGeometry(null,Line(b,width),path.Finish()); }
    }
}
