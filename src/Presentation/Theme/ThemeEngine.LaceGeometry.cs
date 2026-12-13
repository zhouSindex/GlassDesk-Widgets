using System;
using System.Windows.Media;
using MediaBrush = System.Windows.Media.Brush;
using MediaColor = System.Windows.Media.Color;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    public static partial class ThemeEngine
    {
        private static System.Windows.Media.Pen CreateFrozenPen(MediaColor col, double thickness, bool dashed)
        {
            SolidColorBrush br = new SolidColorBrush(col);
            br.Freeze();
            System.Windows.Media.Pen pen = new System.Windows.Media.Pen(br, thickness)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            if (dashed)
            {
                pen.DashStyle = new DashStyle(new double[] { 1.4, 3.2 }, 0.0);
            }
            pen.Freeze();
            return pen;
        }

        private static double GetRoundedRectPerimeter(double w, double h, double r)
        {
            double sw = Math.Max(0.0, w - 2.0 * r);
            double sh = Math.Max(0.0, h - 2.0 * r);
            return 2.0 * (sw + sh) + 2.0 * Math.PI * r;
        }

        // Exact clockwise arc-length evaluation along a rounded rectangle starting at top-left straight start.
        // Outputs point (px,py), unit INWARD normal (nx,ny), and unit clockwise tangent (tx,ty).
        private static void EvalRoundedRectAt(
            double x0, double y0, double w, double h, double r, double s,
            out double px, out double py, out double nx, out double ny, out double tx, out double ty)
        {
            double sw = Math.Max(0.0, w - 2.0 * r);
            double sh = Math.Max(0.0, h - 2.0 * r);
            double arc = 0.5 * Math.PI * r;
            double total = 2.0 * (sw + sh) + 4.0 * arc;
            if (total <= 0.001)
            {
                px = x0; py = y0; nx = 0; ny = 1; tx = 1; ty = 0;
                return;
            }
            s = s % total;
            if (s < 0.0) s += total;

            // 1. Top edge (left -> right)
            if (s <= sw)
            {
                px = x0 + r + s; py = y0;
                tx = 1; ty = 0; nx = 0; ny = 1;
                return;
            }
            s -= sw;
            // 2. Top-right arc (-pi/2 -> 0)
            if (s <= arc && r > 0.001)
            {
                double a = -0.5 * Math.PI + (s / r);
                double ca = Math.Cos(a), sa = Math.Sin(a);
                px = x0 + w - r + ca * r; py = y0 + r + sa * r;
                nx = -ca; ny = -sa; tx = -sa; ty = ca;
                return;
            }
            s -= arc;
            // 3. Right edge (top -> bottom)
            if (s <= sh)
            {
                px = x0 + w; py = y0 + r + s;
                tx = 0; ty = 1; nx = -1; ny = 0;
                return;
            }
            s -= sh;
            // 4. Bottom-right arc (0 -> pi/2)
            if (s <= arc && r > 0.001)
            {
                double a = s / r;
                double ca = Math.Cos(a), sa = Math.Sin(a);
                px = x0 + w - r + ca * r; py = y0 + h - r + sa * r;
                nx = -ca; ny = -sa; tx = -sa; ty = ca;
                return;
            }
            s -= arc;
            // 5. Bottom edge (right -> left)
            if (s <= sw)
            {
                px = x0 + w - r - s; py = y0 + h;
                tx = -1; ty = 0; nx = 0; ny = -1;
                return;
            }
            s -= sw;
            // 6. Bottom-left arc (pi/2 -> pi)
            if (s <= arc && r > 0.001)
            {
                double a = 0.5 * Math.PI + (s / r);
                double ca = Math.Cos(a), sa = Math.Sin(a);
                px = x0 + r + ca * r; py = y0 + h - r + sa * r;
                nx = -ca; ny = -sa; tx = -sa; ty = ca;
                return;
            }
            s -= arc;
            // 7. Left edge (bottom -> top)
            if (s <= sh)
            {
                px = x0; py = y0 + h - r - s;
                tx = 0; ty = -1; nx = 1; ny = 0;
                return;
            }
            s -= sh;
            // 8. Top-left arc (pi -> 3pi/2)
            if (r > 0.001)
            {
                double a = Math.PI + Math.Min(arc, s) / r;
                double ca = Math.Cos(a), sa = Math.Sin(a);
                px = x0 + r + ca * r; py = y0 + r + sa * r;
                nx = -ca; ny = -sa; tx = -sa; ty = ca;
                return;
            }
            px = x0; py = y0; tx = 1; ty = 0; nx = 0; ny = 1;
        }

        private static void DrawFourPointStar(DrawingContext dc, MediaBrush fill, System.Windows.Media.Pen haloPen, double cx, double cy, double outerR, double innerR)
        {
            StreamGeometry sg = new StreamGeometry();
            using (StreamGeometryContext g = sg.Open())
            {
                for (int i = 0; i < 8; i++)
                {
                    double a = i * (Math.PI * 0.25) - Math.PI * 0.5;
                    double rad = (i % 2 == 0) ? outerR : innerR;
                    MediaPoint pt = new MediaPoint(cx + Math.Cos(a) * rad, cy + Math.Sin(a) * rad);
                    if (i == 0) g.BeginFigure(pt, true, true);
                    else g.LineTo(pt, true, true);
                }
            }
            sg.Freeze();
            dc.DrawGeometry(fill, haloPen, sg);
        }

        private static void DrawMiniBlossom(DrawingContext dc, MediaBrush petalFill, MediaBrush coreFill, System.Windows.Media.Pen haloPen, double cx, double cy, double r, double rotRad)
        {
            for (int p = 0; p < 5; p++)
            {
                double a = rotRad + p * (2.0 * Math.PI / 5.0);
                double px = cx + Math.Cos(a) * (r * 0.54);
                double py = cy + Math.Sin(a) * (r * 0.54);
                dc.DrawEllipse(petalFill, haloPen, new MediaPoint(px, py), r * 0.44, r * 0.44);
            }
            dc.DrawEllipse(coreFill, null, new MediaPoint(cx, cy), r * 0.28, r * 0.28);
        }

        private static void DrawMiniCrescent(DrawingContext dc, MediaBrush fill, double cx, double cy, double r, double angleRad)
        {
            EllipseGeometry outer = new EllipseGeometry(new MediaPoint(cx, cy), r, r);
            EllipseGeometry cut = new EllipseGeometry(
                new MediaPoint(cx + Math.Cos(angleRad) * r * 0.48, cy + Math.Sin(angleRad) * r * 0.48),
                r * 0.84, r * 0.84);
            CombinedGeometry moon = new CombinedGeometry(GeometryCombineMode.Exclude, outer, cut);
            moon.Freeze();
            dc.DrawGeometry(fill, null, moon);
        }
    }
}
