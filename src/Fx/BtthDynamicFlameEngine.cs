using System;
using System.Windows;
using System.Windows.Media;
using MediaBrush = System.Windows.Media.Brush;
using MediaColor = System.Windows.Media.Color;
using MediaPen = System.Windows.Media.Pen;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    /// <summary>
    /// Real-time 30 FPS dynamic burning fire &amp; abundant particle engine for the BTTH theme:
    /// - Left side: vivid electric Cyan-Blue burning fire (青蓝色火焰: #0058FF -> #00C6FF -> #64FFF4 -> #E8FFFF)
    /// - Right side: vivid blazing Crimson-Red burning fire (红色火焰: #9E0A0A -> #EC1C14 -> #FF4E1A -> #FFD46E)
    /// - Every flame wing, braided flowing fire ribbon, rising flame tongue, detached flame wisp,
    ///   and multi-layer streaking ember advances continuously with time (ZERO static sticker fire!).
    /// </summary>
    internal static class BtthDynamicFlameEngine
    {
        private static double Clamp01(double v) { return v < 0.0 ? 0.0 : (v > 1.0 ? 1.0 : v); }
        private static double Frac(double v) { return v - Math.Floor(v); }
        private static double Lerp(double a, double b, double t) { return a + (b - a) * t; }
        private static byte ClampByte(double v) { return v <= 0.0 ? (byte)0 : (v >= 255.0 ? (byte)255 : (byte)Math.Round(v)); }

        private static double Hash01(int i, int salt)
        {
            unchecked
            {
                uint h = (uint)(i * 374761393 + salt * 668265263);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFFu) / 65535.0;
            }
        }

        private static MediaBrush MakeBrush(byte a, byte r, byte g, byte b)
        {
            SolidColorBrush br = new SolidColorBrush(MediaColor.FromArgb(a, r, g, b));
            br.Freeze();
            return br;
        }

        private static MediaPen MakePen(MediaBrush br, double thickness)
        {
            MediaPen p = new MediaPen(br, thickness);
            p.StartLineCap = PenLineCap.Round;
            p.EndLineCap = PenLineCap.Round;
            p.LineJoin = PenLineJoin.Round;
            p.Freeze();
            return p;
        }

        /// <summary>
        /// Smooth gentle edge-to-center attenuation curve:
        /// 1.00 (100% roaring fire) at left/right ends -> smoothly tapers to ~0.38 (38% gentle continuous flames) at center!
        /// </summary>
        private static double ComputeEdgeAttenuation(double xNorm)
        {
            double distFromCenter = Math.Abs(Clamp01(xNorm) - 0.5) * 2.0; // 0 at center, 1 at left/right ends
            return 0.36 + 0.64 * Math.Pow(distFromCenter, 1.38);
        }

        /// <summary>
        /// Evaluates the signature Left Cyan-Blue <-> Right Crimson-Red fire color spectrum across xNorm in [0, 1].
        /// heat in [0, 1]: 0=deep outer flame edge, 0.55=vivid flame body, 1.0=incandescent inner core.
        /// </summary>
        public static MediaColor SampleDualFlameColor(double xNorm, double heat, byte alpha)
        {
            double x = Clamp01(xNorm);
            double h = Clamp01(heat);

            // Left Cyan-Blue fire palette (青蓝色火焰)
            double lr, lg, lb;
            if (h < 0.5)
            {
                double u = h * 2.0;
                lr = Lerp(8.0, 16.0, u);
                lg = Lerp(106.0, 206.0, u);
                lb = Lerp(248.0, 255.0, u);
            }
            else
            {
                double u = (h - 0.5) * 2.0;
                lr = Lerp(16.0, 218.0, u);
                lg = Lerp(206.0, 252.0, u);
                lb = Lerp(255.0, 255.0, u);
            }

            // Right Crimson-Red fire palette (炽红色火焰)
            double rr, rg, rb;
            if (h < 0.5)
            {
                double u = h * 2.0;
                rr = Lerp(178.0, 248.0, u);
                rg = Lerp(14.0, 48.0, u);
                rb = Lerp(14.0, 20.0, u);
            }
            else
            {
                double u = (h - 0.5) * 2.0;
                rr = Lerp(248.0, 255.0, u);
                rg = Lerp(48.0, 218.0, u);
                rb = Lerp(20.0, 108.0, u);
            }

            // Smooth S-curve handoff across the middle (0.34..0.66) so left is unmistakably Cyan-Blue and right is Crimson-Red!
            double mix = Clamp01((x - 0.34) / 0.32);
            mix = mix * mix * (3.0 - 2.0 * mix);

            return MediaColor.FromArgb(
                alpha,
                ClampByte(Lerp(lr, rr, mix)),
                ClampByte(Lerp(lg, rg, mix)),
                ClampByte(Lerp(lb, rb, mix)));
        }

        /// <summary>
        /// Renders the complete live 30 FPS dynamic burning fire border + live undulating left cyan-blue
        /// &amp; right crimson-red flame wings + leaping perimeter flame tongues + abundant swirling embers!
        /// </summary>
        /// <summary>
        /// Renders the complete live 30 FPS dynamic burning fire border + carved bronze/obsidian corner volutes
        /// + 6 top flame vents + bottom lotus seal + 0.70s two-stage post-landing ignition!
        /// Backward-compatible overload renders the full settled burning state (ignitionSec = 99.0).
        /// </summary>
        public static void DrawLiveDualFlameBorder(
            DrawingContext dc,
            double x, double y, double w, double h, double cornerR,
            double t, double opacityScale, bool isDock, bool reducedMotion,
            double topCenterClearHalfW, double scale)
        {
            DrawLiveDualFlameBorder(dc, x, y, w, h, cornerR, t, opacityScale, isDock, reducedMotion, topCenterClearHalfW, scale, 99.0, null);
        }

        /// <summary>
        /// ignitionSec:
        ///   &lt; 0.0        : awaiting Fire Lotus landing (only calm unlit carved dark-bronze relief is visible!)
        ///   0.00 .. 0.45 : Stage 1 twin flame fronts race from lotus cradle along top grooves to both corners
        ///   0.45 .. 0.54 : Corner volutes flare &amp; wrap downward
        ///   0.54 .. 0.70 : Stage 2 twin lower fronts converge back to close the bottom lotus medallion seal
        ///   &gt;= 0.70      : Full permanent burning state (all carved relief, 6 vents, dual dynamic flames &amp; bottom seal active!)
        /// </summary>
        public static void DrawLiveDualFlameBorder(
            DrawingContext dc,
            double x, double y, double w, double h, double cornerR,
            double t, double opacityScale, bool isDock, bool reducedMotion,
            double topCenterClearHalfW, double scale,
            double ignitionSec, BtthReliefBorderCache cache)
        {
            if (w < 40.0 || h < 20.0) return;

            double cr = Math.Max(6.0, Math.Min(cornerR, Math.Min(w, h) * 0.5));
            double op = Math.Max(0.45, Math.Min(1.0, opacityScale));
            double sc = Math.Max(0.70, Math.Min(1.45, scale));
            double liveT = reducedMotion ? 0.0 : t;

            bool settled = (ignitionSec >= 0.70);
            bool awaiting = (ignitionSec < 0.0);

            // Ensure cached frozen static carved relief geometry + 128-pt arc-length paths for Dock (ZERO per-frame static rebuild!)
            BtthReliefBorderCache rel = null;
            if (isDock)
            {
                rel = cache ?? new BtthReliefBorderCache();
                rel.EnsureBuilt(x, y, w, h, cr, sc, op);
            }

            // During pre-landing stage (awaiting), show ONLY calm carved obsidian/bronze relief metal (ZERO fire yet!)
            if (awaiting)
            {
                if (rel != null) rel.DrawStaticReliefLayers(dc, op, 0.0, 0.0);
                return;
            }

            // Compute two-stage ignition progress curves:
            // topProg: E(w / 0.45) over [0..0.45s], cornerProg: [0.45..0.54s], botProg: S((w - 0.54)/0.16) over [0.54..0.70s]
            double topProg, cornerProg, botProg, sealPulse;
            if (settled)
            {
                topProg = 1.0;
                cornerProg = 1.0;
                botProg = 1.0;
                sealPulse = 0.0;
            }
            else
            {
                double uTop = Clamp01(ignitionSec / 0.45);
                double mt = 1.0 - uTop;
                topProg = 1.0 - mt * mt * mt; // E(w / 0.45)
                cornerProg = Clamp01((ignitionSec - 0.45) / 0.09);
                double uBot = Clamp01((ignitionSec - 0.54) / 0.16);
                botProg = uBot * uBot * (3.0 - 2.0 * uBot); // S((w - 0.54) / 0.16)
                sealPulse = (ignitionSec >= 0.62) ? Math.Sin(Math.PI * Clamp01((ignitionSec - 0.62) / 0.14)) : 0.0;
            }

            // 1. Wide breathing ambient dual-fire back-glow (scales in smoothly as flame reaches corners!)
            double sideLit = settled ? 1.0 : Math.Max(0.15 * topProg, cornerProg);
            double pulseL = reducedMotion ? 1.0 : (0.86 + 0.14 * Math.Sin(liveT * 4.2));
            double pulseR = reducedMotion ? 1.0 : (0.86 + 0.14 * Math.Cos(liveT * 4.6 + 0.7));
            if (sideLit > 0.02)
            {
                DrawSideAmbientGlow(dc, x + cr * 0.65, y + h * 0.45, Math.Max(46.0, w * 0.20) * sc, Math.Max(h * 0.92, 54.0),
                    MediaColor.FromArgb(ClampByte(82.0 * op * pulseL * sideLit), 0, 196, 255));
                DrawSideAmbientGlow(dc, x + w - cr * 0.65, y + h * 0.45, Math.Max(48.0, w * 0.21) * sc, Math.Max(h * 0.92, 54.0),
                    MediaColor.FromArgb(ClampByte(86.0 * op * pulseR * sideLit), 246, 36, 24));
            }

            // 2. Dynamic multi-pass glowing base rim (only fully lit once flame wraps; during ignition drawn progressively!)
            double fullRimFactor = settled ? 1.0 : (0.28 + 0.72 * botProg);
            Rect borderRect = new Rect(x, y, w, h);
            LinearGradientBrush outerRim = BuildDualBorderBrush(liveT, ClampByte(110.0 * op * fullRimFactor), 0.25);
            LinearGradientBrush midRim = BuildDualBorderBrush(liveT + 0.3, ClampByte(198.0 * op * fullRimFactor), 0.58);
            LinearGradientBrush coreRim = BuildDualBorderBrush(liveT + 0.6, ClampByte(238.0 * op * fullRimFactor), 0.88);

            dc.DrawRoundedRectangle(null, MakePen(outerRim, 7.6 * sc), borderRect, cr, cr);
            dc.DrawRoundedRectangle(null, MakePen(midRim, 3.2 * sc), borderRect, cr, cr);
            dc.DrawRoundedRectangle(null, MakePen(coreRim, 1.30 * Math.Min(1.25, sc)), borderRect, cr, cr);

            // 3. Cached 4-layer sculpted dark-bronze/obsidian relief corner volutes, engraved grooves, gold bevels & bottom lotus seal!
            if (rel != null)
            {
                rel.DrawStaticReliefLayers(dc, op, botProg, sealPulse);
                if (!settled)
                {
                    rel.DrawIgnitionPropagationFronts(dc, op, sc, ignitionSec, topProg, cornerProg, botProg, sealPulse);
                }
                else
                {
                    // Permanent settled state: 6 subtle pulsing heterofire vents along top carved rail + gentle bottom seal breath!
                    rel.DrawSettledFireVentsAndSealBreath(dc, liveT, op, sc, reducedMotion);
                }
            }

            // 4. Live animated traveling silk-flame waves hugging top, left, right & bottom rims!
            if (topProg > 0.25)
            {
                double ribOp = op * (settled ? 1.0 : Clamp01((topProg - 0.25) / 0.75));
                DrawAnimatedFlowingSilkRibbons(dc, x, y, w, h, cr, liveT, ribOp, sc, isDock, reducedMotion);
            }

            // 5. Live dramatic billowing asymmetric flame wings at left/right curled corner end-caps!
            if (cornerProg > 0.02)
            {
                double wingOp = op * cornerProg;
                double wUnit = (isDock ? Math.Max(34.0, Math.Min(56.0, h * 0.58)) : 36.0) * sc;
                DrawAnimatedLeftCyanWing(dc, x, y, h, cr, wUnit, liveT, wingOp, sc, reducedMotion);
                DrawAnimatedRightRedWing(dc, x + w, y, h, cr, wUnit, liveT, wingOp, sc, reducedMotion);
            }

            if (reducedMotion) return;

            // 6. Real continuously rising, writhing, licking multi-layer flame tongues around ALL edges!
            if (settled)
            {
                DrawLeapingPerimeterFlames(dc, x, y, w, h, cr, liveT, op, sc, isDock, topCenterClearHalfW);
                DrawAbundantBurningParticles(dc, x, y, w, h, cr, liveT, op, sc, isDock, topCenterClearHalfW);
            }
        }

        private static void DrawSideAmbientGlow(DrawingContext dc, double cx, double cy, double rx, double ry, MediaColor c)
        {
            RadialGradientBrush br = new RadialGradientBrush
            {
                Center = new MediaPoint(0.5, 0.5),
                GradientOrigin = new MediaPoint(0.5, 0.5),
                RadiusX = 0.5,
                RadiusY = 0.5
            };
            br.GradientStops.Add(new GradientStop(c, 0.0));
            br.GradientStops.Add(new GradientStop(MediaColor.FromArgb(ClampByte(c.A * 0.38), c.R, c.G, c.B), 0.52));
            br.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, c.R, c.G, c.B), 1.0));
            br.Freeze();
            dc.DrawEllipse(br, null, new MediaPoint(cx, cy), rx, ry);
        }

        private static LinearGradientBrush BuildDualBorderBrush(double t, byte alpha, double heat)
        {
            double shift = 0.045 * Math.Sin(t * 2.4);
            LinearGradientBrush br = new LinearGradientBrush
            {
                StartPoint = new MediaPoint(0.0, 0.5),
                EndPoint = new MediaPoint(1.0, 0.5)
            };
            br.GradientStops.Add(new GradientStop(SampleDualFlameColor(0.00, heat, alpha), 0.00));
            br.GradientStops.Add(new GradientStop(SampleDualFlameColor(0.24, heat, alpha), Clamp01(0.26 + shift)));
            br.GradientStops.Add(new GradientStop(SampleDualFlameColor(0.50, Math.Min(1.0, heat + 0.14), alpha), Clamp01(0.50 + shift)));
            br.GradientStops.Add(new GradientStop(SampleDualFlameColor(0.76, heat, alpha), Clamp01(0.74 + shift)));
            br.GradientStops.Add(new GradientStop(SampleDualFlameColor(1.00, heat, alpha), 1.00));
            br.Freeze();
            return br;
        }

        /// <summary>
        /// Draws multiple live traveling wavy silk-flame ribbons racing smoothly along the top &amp; bottom edges
        /// (Cyan-Blue flowing inward from left, Crimson-Red flowing inward from right!).
        /// </summary>
        private static void DrawAnimatedFlowingSilkRibbons(
            DrawingContext dc,
            double x, double y, double w, double h, double cr,
            double t, double op, double sc, bool isDock, bool reducedMotion)
        {
            const int segs = 28;
            // 3 braided traveling silk-flame strands across the top edge!
            for (int s = 0; s < 3; s++)
            {
                double amp = (2.6 + s * 1.45) * sc;
                double freq = 0.022 + s * 0.011;
                double speed = (s % 2 == 0 ? 5.2 : -4.6) + s * 0.7;
                double lift = (1.6 + s * 1.8) * sc;

                StreamGeometry sg = new StreamGeometry();
                using (StreamGeometryContext ctx = sg.Open())
                {
                    for (int i = 0; i <= segs; i++)
                    {
                        double u = (double)i / segs;
                        double px = x + cr * 0.45 + (w - cr * 0.90) * u;
                        double edgeAtten = ComputeEdgeAttenuation(u);
                        double wave = reducedMotion ? 0.0
                            : (Math.Sin(px * freq - t * speed + s * 2.1) * amp * (0.42 + 0.92 * edgeAtten)
                               + Math.Cos(px * freq * 1.8 + t * (speed * 0.7) + s) * (amp * 0.32 * edgeAtten));
                        double py = y - lift * edgeAtten + wave;
                        if (i == 0) ctx.BeginFigure(new MediaPoint(px, py), false, false);
                        else ctx.LineTo(new MediaPoint(px, py), true, false);
                    }
                }
                sg.Freeze();

                byte gA = ClampByte((125.0 - s * 26.0) * op);
                byte cA = ClampByte((215.0 - s * 42.0) * op);
                dc.DrawGeometry(null, MakePen(BuildDualBorderBrush(t + s * 0.5, gA, 0.45), (5.0 - s * 0.9) * sc), sg);
                dc.DrawGeometry(null, MakePen(BuildDualBorderBrush(t + s * 0.5, cA, 0.85), (1.55 - s * 0.25) * sc), sg);
            }

            // Bottom edge silk flame trails (strongest on left & right thirds, silky soft across center)
            for (int side = 0; side < 2; side++)
            {
                bool isRight = (side == 1);
                double span = w * (isDock ? 0.38 : 0.48);
                StreamGeometry bsg = new StreamGeometry();
                using (StreamGeometryContext ctx = bsg.Open())
                {
                    for (int i = 0; i <= 14; i++)
                    {
                        double u = (double)i / 14.0;
                        double px = isRight ? (x + w - cr * 0.4 - span * u) : (x + cr * 0.4 + span * u);
                        double wave = reducedMotion ? 0.0 : Math.Sin(u * 9.0 - t * 5.6 + side * 1.8) * (2.6 * sc * (1.0 - u * 0.7));
                        double py = y + h + (1.0 - u) * (1.5 * sc) + wave;
                        if (i == 0) ctx.BeginFigure(new MediaPoint(px, py), false, false);
                        else ctx.LineTo(new MediaPoint(px, py), true, false);
                    }
                }
                bsg.Freeze();

                LinearGradientBrush bGrad = new LinearGradientBrush
                {
                    StartPoint = new MediaPoint(isRight ? 1.0 : 0.0, 0.5),
                    EndPoint = new MediaPoint(isRight ? 0.0 : 1.0, 0.5)
                };
                MediaColor cStart = SampleDualFlameColor(isRight ? 1.0 : 0.0, 0.72, ClampByte(205.0 * op));
                MediaColor cEnd = SampleDualFlameColor(isRight ? 0.65 : 0.35, 0.40, 0);
                bGrad.GradientStops.Add(new GradientStop(cStart, 0.0));
                bGrad.GradientStops.Add(new GradientStop(cEnd, 1.0));
                bGrad.Freeze();
                dc.DrawGeometry(null, MakePen(bGrad, 2.4 * sc), bsg);
            }
        }

        /// <summary>
        /// Live writhing electric Cyan-Blue flame wing surging off the left cap (青蓝色动态燃烧焰翼)!
        /// </summary>
        private static void DrawAnimatedLeftCyanWing(
            DrawingContext dc, double leftX, double topY, double h, double cr,
            double wUnit, double t, double op, double sc, bool reducedMotion)
        {
            double midY = topY + h * 0.50;
            double sw1 = reducedMotion ? 0.0 : (Math.Sin(t * 5.4) * 5.5 + Math.Cos(t * 8.7) * 2.4) * sc;
            double sw2 = reducedMotion ? 0.0 : (Math.Cos(t * 4.8 + 1.1) * 6.2 + Math.Sin(t * 7.9) * 2.6) * sc;
            double sw3 = reducedMotion ? 0.0 : (Math.Sin(t * 6.2 + 2.3) * 4.5) * sc;

            // Main sweeping Cyan-Blue flame wing plume (outer cyan veil + bright aqua body + ice-white spine!)
            DrawDynamicFlameRibbonPlume(dc,
                new MediaPoint(leftX - 0.10 * wUnit, midY + 0.36 * wUnit),
                new MediaPoint(leftX - 0.30 * wUnit + sw3 * 0.3, topY + 0.02 * wUnit),
                new MediaPoint(leftX + 0.22 * wUnit + sw1 * 0.5, topY - 0.44 * wUnit + sw1 * 0.4),
                new MediaPoint(leftX + 1.32 * wUnit + sw2, topY - 0.80 * wUnit + sw1),
                11.5 * sc, 1.2 * sc,
                MediaColor.FromArgb(ClampByte(150.0 * op), 0, 128, 255),
                MediaColor.FromArgb(ClampByte(228.0 * op), 24, 218, 255),
                MediaColor.FromArgb(ClampByte(245.0 * op), 220, 254, 255),
                0.0);

            // Secondary sweeping lower-to-top cyan ribbon licking rightward along top-left shoulder
            DrawDynamicFlameRibbonPlume(dc,
                new MediaPoint(leftX - 0.14 * wUnit, midY + 0.06 * wUnit),
                new MediaPoint(leftX + 0.14 * wUnit, topY - 0.30 * wUnit + sw2 * 0.4),
                new MediaPoint(leftX + 0.96 * wUnit + sw1 * 0.4, topY - 0.36 * wUnit - sw3 * 0.4),
                new MediaPoint(leftX + 2.35 * wUnit, topY - 0.06 * wUnit + sw3 * 0.5),
                8.5 * sc, 1.0 * sc,
                MediaColor.FromArgb(ClampByte(130.0 * op), 0, 152, 255),
                MediaColor.FromArgb(ClampByte(212.0 * op), 62, 238, 255),
                MediaColor.FromArgb(ClampByte(230.0 * op), 232, 255, 255),
                0.0);

            // 5 actively leaping Cyan-Blue flame licks erupting off the left wing crest!
            if (!reducedMotion)
            {
                for (int i = 0; i < 5; i++)
                {
                    double life = Frac(Hash01(i, 211) + t * (1.25 + 0.55 * Hash01(i, 213)));
                    double env = Math.Sin(Math.PI * life);
                    if (env < 0.08) continue;
                    double bx = leftX - 0.12 * wUnit + i * (0.28 * wUnit);
                    double by = topY - 0.08 * wUnit - i * (0.06 * wUnit);
                    double len = (14.0 + 18.0 * Hash01(i, 217)) * sc * (0.55 + 0.65 * env);
                    double hw = (5.2 + 3.6 * Hash01(i, 219)) * sc * (1.0 - life * 0.45);
                    double sway = Math.Sin(t * 7.5 + i * 2.1) * (5.5 * sc) + (4.5 * sc);
                    DrawLivingFlameTongue(dc, bx, by - life * (8.0 * sc), 0.32, -0.94, len, hw, sway, 0.04 + i * 0.04, env * op);
                }
            }
        }

        /// <summary>
        /// Live roaring twin-forked Crimson-Red flame wing surging off the right cap (炽红色动态燃烧双叉焰翼)!
        /// </summary>
        private static void DrawAnimatedRightRedWing(
            DrawingContext dc, double rightX, double topY, double h, double cr,
            double wUnit, double t, double op, double sc, bool reducedMotion)
        {
            double botY = topY + h;
            double sw1 = reducedMotion ? 0.0 : (Math.Cos(t * 5.6 + 0.5) * 6.0 + Math.Sin(t * 9.1) * 2.6) * sc;
            double sw2 = reducedMotion ? 0.0 : (Math.Sin(t * 5.0 + 1.7) * 6.8 + Math.Cos(t * 8.2) * 2.8) * sc;
            double sw3 = reducedMotion ? 0.0 : (Math.Cos(t * 6.5 + 2.9) * 4.8) * sc;

            // Main outer roaring Crimson-Red tail wrapping right cap and soaring upward into a fiery horn!
            DrawDynamicFlameRibbonPlume(dc,
                new MediaPoint(rightX - 1.28 * wUnit, botY + 0.04 * wUnit),
                new MediaPoint(rightX + 0.56 * wUnit + sw3 * 0.3, botY + 0.08 * wUnit),
                new MediaPoint(rightX + 0.86 * wUnit + sw1 * 0.5, topY + 0.14 * wUnit + sw2 * 0.3),
                new MediaPoint(rightX + 0.08 * wUnit + sw2, topY - 0.88 * wUnit + sw1),
                12.4 * sc, 1.3 * sc,
                MediaColor.FromArgb(ClampByte(162.0 * op), 188, 12, 12),
                MediaColor.FromArgb(ClampByte(236.0 * op), 255, 44, 20),
                MediaColor.FromArgb(ClampByte(245.0 * op), 255, 206, 98),
                1.0);

            // Upper inward-arching scarlet-red flame fork curving back left along the top-right edge!
            DrawDynamicFlameRibbonPlume(dc,
                new MediaPoint(rightX + 0.44 * wUnit + sw1 * 0.3, topY + 0.12 * wUnit),
                new MediaPoint(rightX + 0.04 * wUnit, topY - 0.34 * wUnit + sw2 * 0.4),
                new MediaPoint(rightX - 0.92 * wUnit - sw1 * 0.4, topY - 0.34 * wUnit + sw3 * 0.4),
                new MediaPoint(rightX - 2.45 * wUnit, topY - 0.04 * wUnit - sw3 * 0.4),
                9.2 * sc, 1.1 * sc,
                MediaColor.FromArgb(ClampByte(142.0 * op), 204, 18, 14),
                MediaColor.FromArgb(ClampByte(222.0 * op), 255, 62, 24),
                MediaColor.FromArgb(ClampByte(235.0 * op), 255, 214, 112),
                1.0);

            // Sharp upturned secondary crimson flame spire dancing at right-top crest!
            DrawDynamicFlameRibbonPlume(dc,
                new MediaPoint(rightX - 0.18 * wUnit, topY - 0.04 * wUnit),
                new MediaPoint(rightX + 0.24 * wUnit + sw3 * 0.4, topY - 0.34 * wUnit),
                new MediaPoint(rightX + 0.46 * wUnit + sw2 * 0.6, topY - 0.62 * wUnit),
                new MediaPoint(rightX + 0.30 * wUnit + sw1, topY - 1.04 * wUnit),
                7.6 * sc, 0.9 * sc,
                MediaColor.FromArgb(ClampByte(150.0 * op), 196, 16, 12),
                MediaColor.FromArgb(ClampByte(228.0 * op), 255, 52, 22),
                MediaColor.FromArgb(ClampByte(242.0 * op), 255, 220, 126),
                1.0);

            // 5 actively leaping Crimson-Red flame licks erupting off the right flame crest!
            if (!reducedMotion)
            {
                for (int i = 0; i < 5; i++)
                {
                    double life = Frac(Hash01(i, 241) + t * (1.30 + 0.58 * Hash01(i, 243)));
                    double env = Math.Sin(Math.PI * life);
                    if (env < 0.08) continue;
                    double bx = rightX + 0.16 * wUnit - i * (0.28 * wUnit);
                    double by = topY - 0.06 * wUnit - i * (0.05 * wUnit);
                    double len = (15.0 + 20.0 * Hash01(i, 247)) * sc * (0.55 + 0.65 * env);
                    double hw = (5.5 + 3.8 * Hash01(i, 249)) * sc * (1.0 - life * 0.45);
                    double sway = Math.Cos(t * 7.8 + i * 2.3) * (5.8 * sc) - (4.2 * sc);
                    DrawLivingFlameTongue(dc, bx, by - life * (9.0 * sc), -0.26, -0.96, len, hw, sway, 0.96 - i * 0.04, env * op);
                }
            }
        }

        private static void DrawDynamicFlameRibbonPlume(
            DrawingContext dc,
            MediaPoint p0, MediaPoint p1, MediaPoint p2, MediaPoint p3,
            double baseWidth, double tipWidth,
            MediaColor outerCol, MediaColor midCol, MediaColor coreCol,
            double xBias)
        {
            const int steps = 16;
            MediaPoint[] leftPts = new MediaPoint[steps + 1];
            MediaPoint[] rightPts = new MediaPoint[steps + 1];
            MediaPoint[] centerPts = new MediaPoint[steps + 1];

            for (int i = 0; i <= steps; i++)
            {
                double u = (double)i / steps;
                double mt = 1.0 - u;
                double mt2 = mt * mt, u2 = u * u;
                double px = mt2 * mt * p0.X + 3.0 * mt2 * u * p1.X + 3.0 * mt * u2 * p2.X + u2 * u * p3.X;
                double py = mt2 * mt * p0.Y + 3.0 * mt2 * u * p1.Y + 3.0 * mt * u2 * p2.Y + u2 * u * p3.Y;
                double tx = 3.0 * mt2 * (p1.X - p0.X) + 6.0 * mt * u * (p2.X - p1.X) + 3.0 * u2 * (p3.X - p2.X);
                double ty = 3.0 * mt2 * (p1.Y - p0.Y) + 6.0 * mt * u * (p2.Y - p1.Y) + 3.0 * u2 * (p3.Y - p2.Y);
                double len = Math.Sqrt(tx * tx + ty * ty);
                double nx = (len > 1e-4) ? (-ty / len) : 0.0;
                double ny = (len > 1e-4) ? (tx / len) : -1.0;

                // Tapered ethereal flame ribbon profile (feathers smoothly to 0 at BOTH ends -> zero abrupt cutoffs!)
                double profile = Math.Pow(Math.Sin(u * Math.PI), 0.72) * Math.Pow(1.0 - u * 0.55, 0.55);
                double hw = (tipWidth + (baseWidth - tipWidth) * profile) * 0.5;
                centerPts[i] = new MediaPoint(px, py);
                leftPts[i] = new MediaPoint(px + nx * hw, py + ny * hw);
                rightPts[i] = new MediaPoint(px - nx * hw, py - ny * hw);
            }

            StreamGeometry body = new StreamGeometry();
            using (StreamGeometryContext ctx = body.Open())
            {
                ctx.BeginFigure(leftPts[0], true, true);
                for (int i = 1; i <= steps; i++) ctx.LineTo(leftPts[i], true, false);
                for (int i = steps; i >= 0; i--) ctx.LineTo(rightPts[i], true, false);
            }
            body.Freeze();

            LinearGradientBrush outerBr = new LinearGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute,
                StartPoint = p0,
                EndPoint = p3
            };
            outerBr.GradientStops.Add(new GradientStop(outerCol, 0.00));
            outerBr.GradientStops.Add(new GradientStop(midCol, 0.48));
            outerBr.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, midCol.R, midCol.G, midCol.B), 1.00));
            outerBr.Freeze();

            // Outer glowing fire bloom + vivid sculpted body + hot luminous spine!
            dc.DrawGeometry(outerBr, MakePen(MakeBrush(ClampByte(outerCol.A * 0.55), outerCol.R, outerCol.G, outerCol.B), baseWidth * 0.58), body);
            dc.DrawGeometry(outerBr, null, body);

            StreamGeometry spine = new StreamGeometry();
            using (StreamGeometryContext ctx = spine.Open())
            {
                ctx.BeginFigure(centerPts[0], false, false);
                for (int i = 1; i <= steps; i++) ctx.LineTo(centerPts[i], true, false);
            }
            spine.Freeze();
            LinearGradientBrush spineBr = new LinearGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute,
                StartPoint = p0,
                EndPoint = p3
            };
            spineBr.GradientStops.Add(new GradientStop(coreCol, 0.00));
            spineBr.GradientStops.Add(new GradientStop(midCol, 0.65));
            spineBr.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, coreCol.R, coreCol.G, coreCol.B), 1.00));
            spineBr.Freeze();
            dc.DrawGeometry(null, MakePen(spineBr, Math.Max(1.2, baseWidth * 0.22)), spine);
        }

        /// <summary>
        /// Renders continuously spawning, rising, curling, flickering flame tongues around ALL edges
        /// (Cyan-Blue flames roaring on the left half, Crimson-Red flames roaring on the right half!).
        /// </summary>
        private static void DrawLeapingPerimeterFlames(
            DrawingContext dc,
            double x, double y, double w, double h, double cr,
            double t, double op, double sc, bool isDock, double topCenterClearHalfW)
        {
            double perim = 2.0 * (w + h);
            int tongueCount = Math.Max(36, Math.Min(76, (int)(perim / 20.0)));
            double centerX = x + w * 0.5;

            for (int i = 0; i < tongueCount; i++)
            {
                double h1 = Hash01(i, 31);
                double h2 = Hash01(i, 59);
                double h3 = Hash01(i, 83);

                // Each flame tongue runs its own continuous rising birth->peak->detach->dissipate lifecycle!
                double speed = 1.15 + 0.95 * h1;
                double life = Frac(h2 + t * speed);
                double env = Math.Sin(Math.PI * life);
                if (env < 0.08) continue;

                // Subtle lateral flame drift as it burns
                double baseU = (i + 0.5) / tongueCount;
                double u = Frac(baseU + 0.015 * Math.Sin(t * 2.2 + i * 1.9));
                double px, py, nx, ny;
                BtthFlameBorderRenderer.SampleRoundedRectPoint(x, y, w, h, cr, u, out px, out py, out nx, out ny);

                // Leave tidy breathing space right beneath center Fire Lotus crown
                if (topCenterClearHalfW > 1.0 && ny < -0.65 && Math.Abs(px - centerX) < topCenterClearHalfW * 0.78)
                {
                    continue;
                }

                double xNorm = Clamp01((px - x) / Math.Max(1.0, w));
                // Smooth gentle edge-to-center attenuation: 100% roaring fire at left/right sides -> ~36-40% gentle continuous licks at center!
                double edgeAtten = ComputeEdgeAttenuation(xNorm);
                // Side vertical walls (FileBox/9-grid) stay full strength since xNorm is 0 or 1; horizontal top/bottom gently taper inward!
                double isBottomMid = (ny > 0.65) ? (0.45 + 0.55 * Math.Abs(xNorm - 0.5) * 2.0) : 1.0;

                // Natural upward buoyancy blended with slight outward lean + organic swirling drift
                double dirX = nx * 0.28 + 0.24 * Math.Sin(t * (4.6 + h3 * 2.6) + i * 2.3);
                double dirY = (ny < 0.45) ? (-0.94 + ny * 0.14) : (-0.52 + ny * 0.35);
                double dLen = Math.Sqrt(dirX * dirX + dirY * dirY);
                if (dLen > 0.001) { dirX /= dLen; dirY /= dLen; }

                // Flames genuinely lift off the rim, tallest & fiercest at both ends and smoothly tapering toward center!
                double riseOffset = life * (8.5 + 8.5 * h3) * sc * edgeAtten * isBottomMid;
                double flameLen = (15.5 + 19.5 * h1) * sc * (0.48 + 0.85 * env) * edgeAtten * isBottomMid;
                double halfW = (5.4 + 4.4 * h2) * sc * (1.0 - life * 0.42) * (0.52 + 0.62 * edgeAtten);
                double sway = Math.Sin(t * (6.2 + h1 * 3.4) + i * 2.7 + life * 4.8) * (6.8 * sc) * (0.48 + 0.65 * edgeAtten);

                DrawLivingFlameTongue(
                    dc,
                    px + nx * (life * 2.2 * sc * edgeAtten),
                    py - riseOffset,
                    dirX, dirY,
                    flameLen, halfW, sway,
                    xNorm, env * op * (0.48 + 0.62 * edgeAtten) * isBottomMid);
            }
        }

        /// <summary>
        /// Draws a lush 3-layer organic writhing flame tongue (wide glowing outer flame veil + vivid
        /// mid body + incandescent core) colored strictly by Left Cyan-Blue <-> Right Crimson-Red spectrum!
        /// </summary>
        public static void DrawLivingFlameTongue(
            DrawingContext dc,
            double bx, double by, double dx, double dy,
            double len, double halfW, double sway,
            double xNorm, double intensity)
        {
            if (len < 3.0 || halfW < 0.8 || intensity <= 0.04) return;

            double tx = -dy;
            double ty = dx;

            // Soft feathered radial fire-bed puff at base -> completely dissolves any hard edge seam!
            MediaColor puffC = SampleDualFlameColor(xNorm, 0.42, ClampByte(92.0 * intensity));
            RadialGradientBrush puffBr = new RadialGradientBrush(puffC, MediaColor.FromArgb(0, puffC.R, puffC.G, puffC.B));
            puffBr.Freeze();
            dc.DrawEllipse(puffBr, null, new MediaPoint(bx + dx * (len * 0.14), by + dy * (len * 0.14)), halfW * 1.95, halfW * 1.65);

            // Layer 1: Wide soft translucent outer flame veil (organic S-curved teardrop plume)
            DrawSingleTongueShape(dc, bx, by, dx, dy, tx, ty, len * 1.24, halfW * 1.42, sway * 1.20,
                SampleDualFlameColor(xNorm, 0.26, ClampByte(94.0 * intensity)),
                SampleDualFlameColor(xNorm, 0.42, ClampByte(52.0 * intensity)),
                SampleDualFlameColor(xNorm, 0.18, 0));

            // Layer 2: Vivid fluid S-curved main flame body
            DrawSingleTongueShape(dc, bx, by, dx, dy, tx, ty, len, halfW * 0.96, sway,
                SampleDualFlameColor(xNorm, 0.62, ClampByte(188.0 * intensity)),
                SampleDualFlameColor(xNorm, 0.46, ClampByte(132.0 * intensity)),
                SampleDualFlameColor(xNorm, 0.24, 0));

            // Layer 3: Incandescent inner liquid-fire core
            DrawSingleTongueShape(dc, bx + dx * (len * 0.04), by + dy * (len * 0.04), dx, dy, tx, ty, len * 0.60, halfW * 0.50, sway * 0.62,
                SampleDualFlameColor(xNorm, 0.94, ClampByte(228.0 * intensity)),
                SampleDualFlameColor(xNorm, 0.72, ClampByte(142.0 * intensity)),
                SampleDualFlameColor(xNorm, 0.50, 0));
        }

        private static void DrawSingleTongueShape(
            DrawingContext dc,
            double bx, double by, double dx, double dy, double tx, double ty,
            double len, double halfW, double sway,
            MediaColor baseC, MediaColor midC, MediaColor tipC)
        {
            // Organic rounded bulbous base + cubic S-inflection curling flame silhouette (ZERO sharp triangular corners!)
            MediaPoint pBot = new MediaPoint(bx - dx * (halfW * 0.38), by - dy * (halfW * 0.38));
            MediaPoint pTip = new MediaPoint(bx + dx * len + tx * sway, by + dy * len + ty * sway);

            // Left belly swells smoothly out from rounded bottom, then curves inward with S-sway to fluid tip
            MediaPoint cL1 = new MediaPoint(
                bx + dx * (len * 0.16) - tx * (halfW * 1.18) - tx * (sway * 0.18),
                by + dy * (len * 0.16) - ty * (halfW * 1.18) - ty * (sway * 0.18));
            MediaPoint cL2 = new MediaPoint(
                bx + dx * (len * 0.62) - tx * (halfW * 0.24) + tx * (sway * 0.62),
                by + dy * (len * 0.62) - ty * (halfW * 0.24) + ty * (sway * 0.62));

            // Right belly swells smoothly out on opposite side with complementary S-curl
            MediaPoint cR1 = new MediaPoint(
                bx + dx * (len * 0.62) + tx * (halfW * 0.32) + tx * (sway * 0.52),
                by + dy * (len * 0.62) + ty * (halfW * 0.32) + ty * (sway * 0.52));
            MediaPoint cR2 = new MediaPoint(
                bx + dx * (len * 0.16) + tx * (halfW * 1.18) - tx * (sway * 0.18),
                by + dy * (len * 0.16) + ty * (halfW * 1.18) - ty * (sway * 0.18));

            StreamGeometry sg = new StreamGeometry();
            using (StreamGeometryContext ctx = sg.Open())
            {
                ctx.BeginFigure(pBot, true, true);
                ctx.BezierTo(cL1, cL2, pTip, true, false);
                ctx.BezierTo(cR1, cR2, pBot, true, false);
            }
            sg.Freeze();

            // Feathered gradient: gently transparent at very bottom, richest at lower-belly, fading seamlessly to tip!
            LinearGradientBrush br = new LinearGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute,
                StartPoint = pBot,
                EndPoint = pTip
            };
            br.GradientStops.Add(new GradientStop(MediaColor.FromArgb(ClampByte(baseC.A * 0.25), baseC.R, baseC.G, baseC.B), 0.00));
            br.GradientStops.Add(new GradientStop(baseC, 0.22));
            br.GradientStops.Add(new GradientStop(midC, 0.58));
            br.GradientStops.Add(new GradientStop(tipC, 1.00));
            br.Freeze();
            dc.DrawGeometry(br, null, sg);
        }

        /// <summary>
        /// Renders abundant multi-layer dynamic particles:
        /// - Layer A: High-energy swirling rising embers with glowing halos &amp; motion streaks (68..110 sparks!)
        /// - Layer B: Detached curling flame wisps rising high above the edges (18..28 wisps!)
        /// - Layer C: Fast luminous plasma glints racing continuously along the burning rim (24..36 glints!)
        /// </summary>
        private static void DrawAbundantBurningParticles(
            DrawingContext dc,
            double x, double y, double w, double h, double cr,
            double t, double op, double sc, bool isDock, double topCenterClearHalfW)
        {
            double perim = 2.0 * (w + h);

            // Layer A: Abundant multi-size rising burning sparks with halos & streaking ember tails!
            int sparkCount = Math.Max(64, Math.Min(116, (int)(perim / 13.0)));
            for (int i = 0; i < sparkCount; i++)
            {
                double h1 = Hash01(i, 401);
                double h2 = Hash01(i, 409);
                double h3 = Hash01(i, 419);
                double h4 = Hash01(i, 431);

                double spd = 0.55 + 0.85 * h1;
                double life = Frac(h2 + t * spd);
                double fade = Math.Sin(Math.PI * life);
                if (fade < 0.06) continue;

                double px, py, nx, ny;
                BtthFlameBorderRenderer.SampleRoundedRectPoint(x, y, w, h, cr, h3, out px, out py, out nx, out ny);
                double xNorm = Clamp01((px - x) / Math.Max(1.0, w));
                double edgeAtten = ComputeEdgeAttenuation(xNorm);
                // Keep 100% particle density at ends and smoothly thin toward ~40% gentle embers in center!
                if (edgeAtten < 0.62 && h1 > (0.35 + edgeAtten * 0.95)) continue;

                // Turbulent thermal rising plume trajectory (higher & livelier at ends, gentler in middle!)
                double riseH = (20.0 + 46.0 * h4) * sc * Math.Pow(life, 0.88) * (0.46 + 0.68 * edgeAtten);
                double outDrift = (4.0 + 16.0 * h1) * sc * life * (0.45 + 0.65 * edgeAtten);
                double swirlX = Math.Sin(life * 7.4 + t * (2.6 + h2 * 2.2) + i * 1.9) * (7.5 + 8.5 * h3) * sc * (0.55 + 0.55 * edgeAtten);
                double ex = px + nx * outDrift + swirlX;
                double ey = py + ny * (outDrift * 0.25) - riseH;

                double prevLife = Math.Max(0.0, life - 0.055);
                double prevRise = (20.0 + 46.0 * h4) * sc * Math.Pow(prevLife, 0.88) * (0.46 + 0.68 * edgeAtten);
                double prevOut = (4.0 + 16.0 * h1) * sc * prevLife * (0.45 + 0.65 * edgeAtten);
                double prevSwirl = Math.Sin(prevLife * 7.4 + t * (2.6 + h2 * 2.2) + i * 1.9) * (7.5 + 8.5 * h3) * sc * (0.55 + 0.55 * edgeAtten);
                double tx = px + nx * prevOut + prevSwirl;
                double ty = py + ny * (prevOut * 0.25) - prevRise;

                double rad = (1.05 + 2.15 * h4) * (0.42 + 0.58 * (1.0 - life)) * (0.62 + 0.48 * edgeAtten) * Math.Min(1.3, sc);
                MediaColor ec = SampleDualFlameColor(xNorm, 0.52 + 0.36 * (1.0 - life), ClampByte(248.0 * op * fade * (0.55 + 0.50 * edgeAtten)));

                // Glowing halo on mid & large embers
                if (rad >= 1.55)
                {
                    RadialGradientBrush halo = new RadialGradientBrush(
                        MediaColor.FromArgb(ClampByte(150.0 * op * fade), ec.R, ec.G, ec.B),
                        MediaColor.FromArgb(0, ec.R, ec.G, ec.B));
                    halo.Freeze();
                    dc.DrawEllipse(halo, null, new MediaPoint(ex, ey), rad * 3.2, rad * 3.2);
                }

                // Luminous streaking motion trail on fast embers!
                if (i % 2 == 0)
                {
                    dc.DrawLine(
                        MakePen(MakeBrush(ClampByte(185.0 * op * fade), ec.R, ec.G, ec.B), Math.Max(0.85, rad * 0.85)),
                        new MediaPoint(tx, ty), new MediaPoint(ex, ey));
                }

                dc.DrawEllipse(MakeBrush(ec.A, ec.R, ec.G, ec.B), null, new MediaPoint(ex, ey), rad, rad);
                if (rad >= 1.35)
                {
                    MediaColor hotC = SampleDualFlameColor(xNorm, 0.96, ClampByte(235.0 * op * fade));
                    dc.DrawEllipse(MakeBrush(hotC.A, hotC.R, hotC.G, hotC.B), null, new MediaPoint(ex, ey), rad * 0.46, rad * 0.46);
                }
            }

            // Layer B: Detached curling flame wisps soaring upward off left Cyan-Blue & right Crimson-Red wings!
            int wispCount = isDock ? 24 : 18;
            for (int i = 0; i < wispCount; i++)
            {
                bool rightHalf = (i % 2 == 1);
                double h1 = Hash01(i, 503);
                double h2 = Hash01(i, 509);
                double life = Frac(h1 + t * (0.68 + 0.52 * h2));
                double fade = Math.Sin(Math.PI * life);
                if (fade < 0.08) continue;

                double xNorm = rightHalf ? (0.62 + 0.38 * Hash01(i, 521)) : (0.38 * Hash01(i, 521));
                double bx = x + w * xNorm;
                double by = y + (Hash01(i, 523) * h * 0.35);
                double rise = (18.0 + 48.0 * h2) * sc * life;
                double curl = Math.Sin(life * 8.5 + t * 3.8 + i * 2.1) * (9.5 * sc);
                double wx = bx + (rightHalf ? 1.0 : -1.0) * (8.0 * life * sc) + curl;
                double wy = by - rise;

                double wLen = (7.5 + 8.5 * h1) * sc * (1.0 - life * 0.55);
                double wHalf = (2.4 + 1.8 * h2) * sc * (1.0 - life * 0.5);
                MediaColor c1 = SampleDualFlameColor(xNorm, 0.72, ClampByte(188.0 * op * fade));
                MediaColor c2 = SampleDualFlameColor(xNorm, 0.36, ClampByte(110.0 * op * fade));
                MediaColor c3 = SampleDualFlameColor(xNorm, 0.20, 0);
                DrawSingleTongueShape(dc, wx, wy, 0.0, -1.0, 1.0, 0.0, wLen, wHalf, curl * 0.32, c1, c2, c3);
            }

            // Layer C: Fast luminous plasma sparks racing continuously around the burning rim!
            int rimSparks = Math.Max(22, Math.Min(38, (int)(perim / 44.0)));
            for (int i = 0; i < rimSparks; i++)
            {
                double dir = (i % 2 == 0) ? 1.0 : -1.0;
                double u = Frac(Hash01(i, 601) + dir * t * (0.09 + 0.07 * Hash01(i, 607)));
                double px, py, nx, ny;
                BtthFlameBorderRenderer.SampleRoundedRectPoint(x, y, w, h, cr, u, out px, out py, out nx, out ny);
                double xNorm = Clamp01((px - x) / Math.Max(1.0, w));
                double tw = 0.55 + 0.45 * Math.Sin(t * 7.2 + i * 2.5);
                double r = (1.2 + 1.2 * Hash01(i, 613)) * Math.Min(1.25, sc);
                MediaColor rc = SampleDualFlameColor(xNorm, 0.85, ClampByte(242.0 * op * tw));
                dc.DrawEllipse(MakeBrush(rc.A, rc.R, rc.G, rc.B), null, new MediaPoint(px, py), r, r);
            }
        }
    }

    /// <summary>
    /// Cached frozen 4-layer sculpted obsidian/bronze relief carving geometry (matching 灵焰莲花与玻璃桌面.png &amp; Section 05)
    /// plus 128-point equal-arc-length perimeter tables driving the 0.70s two-stage post-landing ignition!
    /// Rebuilt ONLY on Dock size / corner radius / scale / opacity change (ZERO per-frame static allocations!).
    /// </summary>
    internal sealed class BtthReliefBorderCache
    {
        private const int ArcSamples = 128;

        private double _cx = -1, _cy = -1, _cw = -1, _ch = -1, _ccr = -1, _csc = -1, _cop = -1;
        public int RebuildCount { get; private set; }

        // Frozen static relief geometries (Layer 0 metal body, Layer 1 dark recessed groove, Layer 2 upper-left gold bevel, bottom seal)
        private StreamGeometry _leftCapOuterGeo;
        private StreamGeometry _rightCapOuterGeo;
        private StreamGeometry _leftLeafInlayGeo;
        private StreamGeometry _rightLeafInlayGeo;
        private StreamGeometry _grooveGeo;
        private StreamGeometry _bevelGeo;
        private StreamGeometry _rimTrimGeo;
        private StreamGeometry _bottomSealGeo;
        private StreamGeometry _bottomPerfGeo;
        private MediaBrush _metalFillL;
        private MediaBrush _metalFillR;
        private MediaBrush _leafBronzeFill;
        private MediaPen _groovePen;
        private MediaPen _bevelPen;
        private MediaPen _rimTrimPen;
        private MediaPen _sealGoldPen;
        private MediaBrush _sealFill;
        private MediaPoint _leftTipPt;
        private MediaPoint _rightTipPt;
        private MediaPoint _leftFoldSlit0, _leftFoldSlit1;
        private MediaPoint _rightFoldSlit0, _rightFoldSlit1;

        // 6 top carved flame vents (3 left, 3 right) & 128-pt arc-length ignition paths
        private readonly MediaPoint[] _ventPts = new MediaPoint[6];
        private readonly double[] _ventArcU = new double[6];
        private readonly MediaPoint[] _leftTopArc = new MediaPoint[ArcSamples];
        private readonly MediaPoint[] _rightTopArc = new MediaPoint[ArcSamples];
        private readonly MediaPoint[] _leftBotArc = new MediaPoint[ArcSamples];
        private readonly MediaPoint[] _rightBotArc = new MediaPoint[ArcSamples];
        private MediaPoint _sealCenter;

        private static double Clamp01(double v) { return v < 0.0 ? 0.0 : (v > 1.0 ? 1.0 : v); }
        private static byte ClampByte(double v) { return v <= 0.0 ? (byte)0 : (v >= 255.0 ? (byte)255 : (byte)Math.Round(v)); }

        private static MediaPoint CubicBez(MediaPoint p0, MediaPoint p1, MediaPoint p2, MediaPoint p3, double u)
        {
            double m = 1.0 - u;
            double m2 = m * m, u2 = u * u;
            return new MediaPoint(
                m2 * m * p0.X + 3.0 * m2 * u * p1.X + 3.0 * m * u2 * p2.X + u2 * u * p3.X,
                m2 * m * p0.Y + 3.0 * m2 * u * p1.Y + 3.0 * m * u2 * p2.Y + u2 * u * p3.Y);
        }

        public void EnsureBuilt(double x, double y, double w, double h, double cr, double sc, double op)
        {
            if (Math.Abs(x - _cx) < 0.4 && Math.Abs(y - _cy) < 0.4 &&
                Math.Abs(w - _cw) < 0.5 && Math.Abs(h - _ch) < 0.5 &&
                Math.Abs(cr - _ccr) < 0.4 && Math.Abs(sc - _csc) < 0.02 &&
                Math.Abs(op - _cop) < 0.02 && _leftCapOuterGeo != null)
            {
                return;
            }
            _cx = x; _cy = y; _cw = w; _ch = h; _ccr = cr; _csc = sc; _cop = op;
            RebuildCount++;

            // Sleek outward-sweeping obsidian-bronze prow end-caps matching 灵焰莲花与玻璃桌面.png:
            // Extends cleanly OUTSIDE the rounded glass Dock ends (zero overlap with icons!) with upturned horn tips!
            double b = Math.Max(46.0, Math.Min(92.0, h * 0.92 * Math.Min(1.25, sc)));
            double capH = h;
            double midX = x + w * 0.5;
            _sealCenter = new MediaPoint(midX, y + h);

            // Normalized prow space: nx=0.0 is sharp outer upturned prow tip (at x - 0.66*b); nx=1.0 hugs Dock glass rim (at x + 0.34*b)!
            Func<double, double, MediaPoint> ptL = delegate(double nx, double ny)
            {
                return new MediaPoint(x - b * 0.66 + nx * b, y - capH * 0.16 + ny * (capH * 1.18));
            };
            Func<double, double, MediaPoint> ptR = delegate(double nx, double ny)
            {
                // Subtle ~8 deg right-wing asymmetric upward lift matching flame energy
                double asymLift = (nx < 0.30) ? (-0.05 * (1.0 - nx / 0.30)) : 0.0;
                return new MediaPoint(x + w + b * 0.66 - nx * b, y - capH * 0.16 + (ny + asymLift) * (capH * 1.18));
            };

            _leftTipPt = ptL(0.02, 0.04);
            _rightTipPt = ptR(0.02, 0.04);
            _leftFoldSlit0 = ptL(0.16, 0.36);
            _leftFoldSlit1 = ptL(0.46, 0.48);
            _rightFoldSlit0 = ptR(0.16, 0.36);
            _rightFoldSlit1 = ptR(0.46, 0.48);

            // Outer sculpted obsidian-bronze upturned prow + inlaid botanical carved lotus leaves!
            _leftCapOuterGeo = BuildProwEndCapGeometry(ptL);
            _rightCapOuterGeo = BuildProwEndCapGeometry(ptR);
            _leftLeafInlayGeo = BuildCarvedLotusLeavesGeometry(ptL);
            _rightLeafInlayGeo = BuildCarvedLotusLeavesGeometry(ptR);

            // Sleek thin metallic rim trim wrapping top & bottom smoked-glass Dock edges
            StreamGeometry rimTrim = new StreamGeometry();
            using (StreamGeometryContext ctx = rimTrim.Open())
            {
                double insetX = Math.Max(cr * 0.65, b * 0.24);
                ctx.BeginFigure(new MediaPoint(x + insetX, y + 0.8), false, false);
                ctx.LineTo(new MediaPoint(x + w - insetX, y + 0.8), true, false);
                ctx.BeginFigure(new MediaPoint(x + insetX, y + h - 0.6), false, false);
                ctx.LineTo(new MediaPoint(x + w - insetX, y + h - 0.6), true, false);
            }
            rimTrim.Freeze();
            _rimTrimGeo = rimTrim;

            // Layer 1: Engraved recessed dark leaf veins & scroll grooves (1.8 DIP)
            StreamGeometry groove = new StreamGeometry();
            using (StreamGeometryContext ctx = groove.Open())
            {
                AppendLeafVeins(ctx, ptL, 0.0, 0.6);
                AppendLeafVeins(ctx, ptR, 0.0, 0.6);
            }
            groove.Freeze();
            _grooveGeo = groove;

            // Layer 2: Razor-fine segmented gold bevel catchlight along sculpted ridges (0.90 DIP)
            StreamGeometry bevel = new StreamGeometry();
            using (StreamGeometryContext ctx = bevel.Open())
            {
                AppendBrokenBevel(ctx, ptL, 0.0, -0.45);
                AppendBrokenBevel(ctx, ptR, 0.0, -0.45);
                // Delicate segmented gold cradle trim flanking the center Fire Lotus seat
                double span = Math.Min(w * 0.28, 168.0 * sc);
                ctx.BeginFigure(new MediaPoint(midX - span, y - 0.4), false, false);
                ctx.LineTo(new MediaPoint(midX - span * 0.28, y - 0.4), true, false);
                ctx.BeginFigure(new MediaPoint(midX + span * 0.28, y - 0.4), false, false);
                ctx.LineTo(new MediaPoint(midX + span, y - 0.4), true, false);
            }
            bevel.Freeze();
            _bevelGeo = bevel;

            // Bottom-edge delicate narrow petal ticks (restrained, never bulky)
            StreamGeometry perf = new StreamGeometry();
            using (StreamGeometryContext ctx = perf.Open())
            {
                double[] perfFracs = new double[] { 0.22, 0.34, 0.66, 0.78 };
                for (int i = 0; i < perfFracs.Length; i++)
                {
                    double px = x + w * perfFracs[i];
                    double pw = 8.5 * sc;
                    ctx.BeginFigure(new MediaPoint(px - pw, y + h + 0.2), false, false);
                    ctx.QuadraticBezierTo(new MediaPoint(px, y + h + 2.2 * sc), new MediaPoint(px + pw, y + h + 0.2), true, false);
                }
            }
            perf.Freeze();
            _bottomPerfGeo = perf;

            // Bottom-center sculpted 3-petal golden lotus medallion seal (height ~6.2 DIP)
            double smH = Math.Max(5.0, Math.Min(7.6, 6.2 * sc));
            double smW = smH * 2.1;
            StreamGeometry seal = new StreamGeometry();
            using (StreamGeometryContext ctx = seal.Open())
            {
                ctx.BeginFigure(new MediaPoint(midX, y + h - smH * 0.50), true, true);
                ctx.QuadraticBezierTo(new MediaPoint(midX + smW * 0.24, y + h + smH * 0.12), new MediaPoint(midX, y + h + smH * 0.80), true, false);
                ctx.QuadraticBezierTo(new MediaPoint(midX - smW * 0.24, y + h + smH * 0.12), new MediaPoint(midX, y + h - smH * 0.50), true, false);
                ctx.BeginFigure(new MediaPoint(midX - smW * 0.14, y + h + smH * 0.14), true, true);
                ctx.QuadraticBezierTo(new MediaPoint(midX - smW * 0.60, y + h - smH * 0.36), new MediaPoint(midX - smW, y + h + smH * 0.06), true, false);
                ctx.QuadraticBezierTo(new MediaPoint(midX - smW * 0.56, y + h + smH * 0.44), new MediaPoint(midX - smW * 0.14, y + h + smH * 0.14), true, false);
                ctx.BeginFigure(new MediaPoint(midX + smW * 0.14, y + h + smH * 0.14), true, true);
                ctx.QuadraticBezierTo(new MediaPoint(midX + smW * 0.60, y + h - smH * 0.36), new MediaPoint(midX + smW, y + h + smH * 0.06), true, false);
                ctx.QuadraticBezierTo(new MediaPoint(midX + smW * 0.56, y + h + smH * 0.44), new MediaPoint(midX + smW * 0.14, y + h + smH * 0.14), true, false);
            }
            seal.Freeze();
            _bottomSealGeo = seal;

            // Dark forged obsidian-bronze metallic gradients (matching 灵焰莲花与玻璃桌面.png!)
            LinearGradientBrush mL = new LinearGradientBrush { StartPoint = new MediaPoint(0, 0), EndPoint = new MediaPoint(1, 1) };
            mL.GradientStops.Add(new GradientStop(MediaColor.FromArgb(ClampByte(238.0 * op), 0x2B, 0x3C, 0x4E), 0.00)); // cool brushed steel sheen at cyan tip
            mL.GradientStops.Add(new GradientStop(MediaColor.FromArgb(ClampByte(242.0 * op), 0x23, 0x24, 0x2D), 0.36));
            mL.GradientStops.Add(new GradientStop(MediaColor.FromArgb(ClampByte(236.0 * op), 0x43, 0x37, 0x3A), 0.72));
            mL.GradientStops.Add(new GradientStop(MediaColor.FromArgb(ClampByte(220.0 * op), 0x7A, 0x5D, 0x45), 1.00));
            mL.Freeze();
            _metalFillL = mL;

            LinearGradientBrush mR = new LinearGradientBrush { StartPoint = new MediaPoint(1, 0), EndPoint = new MediaPoint(0, 1) };
            mR.GradientStops.Add(new GradientStop(MediaColor.FromArgb(ClampByte(238.0 * op), 0x56, 0x32, 0x2E), 0.00)); // warm ember bronze sheen at crimson tip
            mR.GradientStops.Add(new GradientStop(MediaColor.FromArgb(ClampByte(242.0 * op), 0x23, 0x24, 0x2D), 0.36));
            mR.GradientStops.Add(new GradientStop(MediaColor.FromArgb(ClampByte(236.0 * op), 0x43, 0x37, 0x3A), 0.72));
            mR.GradientStops.Add(new GradientStop(MediaColor.FromArgb(ClampByte(220.0 * op), 0x7A, 0x5D, 0x45), 1.00));
            mR.Freeze();
            _metalFillR = mR;

            LinearGradientBrush lfBr = new LinearGradientBrush { StartPoint = new MediaPoint(0, 0), EndPoint = new MediaPoint(1, 1) };
            lfBr.GradientStops.Add(new GradientStop(MediaColor.FromArgb(ClampByte(230.0 * op), 0x56, 0x44, 0x3B), 0.00));
            lfBr.GradientStops.Add(new GradientStop(MediaColor.FromArgb(ClampByte(226.0 * op), 0x34, 0x2C, 0x32), 0.55));
            lfBr.GradientStops.Add(new GradientStop(MediaColor.FromArgb(ClampByte(218.0 * op), 0x8E, 0x6B, 0x4A), 1.00));
            lfBr.Freeze();
            _leafBronzeFill = lfBr;

            SolidColorBrush grBr = new SolidColorBrush(MediaColor.FromArgb(ClampByte(192.0 * op), 12, 13, 20));
            grBr.Freeze();
            _groovePen = new MediaPen(grBr, Math.Max(1.3, 1.75 * Math.Min(1.2, sc))) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            _groovePen.Freeze();

            LinearGradientBrush bvBr = new LinearGradientBrush { StartPoint = new MediaPoint(0, 0.5), EndPoint = new MediaPoint(1, 0.5) };
            bvBr.GradientStops.Add(new GradientStop(MediaColor.FromArgb(ClampByte(218.0 * op), 0x98, 0xD8, 0xEE), 0.00));
            bvBr.GradientStops.Add(new GradientStop(MediaColor.FromArgb(ClampByte(228.0 * op), 0xF1, 0xCD, 0x90), 0.22));
            bvBr.GradientStops.Add(new GradientStop(MediaColor.FromArgb(ClampByte(215.0 * op), 0xE6, 0xB8, 0x7A), 0.78));
            bvBr.GradientStops.Add(new GradientStop(MediaColor.FromArgb(ClampByte(218.0 * op), 0xF4, 0x92, 0x64), 1.00));
            bvBr.Freeze();
            _bevelPen = new MediaPen(bvBr, Math.Max(0.85, 0.96 * Math.Min(1.2, sc))) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            _bevelPen.Freeze();

            LinearGradientBrush rimBr = new LinearGradientBrush { StartPoint = new MediaPoint(0, 0.5), EndPoint = new MediaPoint(1, 0.5) };
            rimBr.GradientStops.Add(new GradientStop(MediaColor.FromArgb(ClampByte(168.0 * op), 0x58, 0x6E, 0x86), 0.00));
            rimBr.GradientStops.Add(new GradientStop(MediaColor.FromArgb(ClampByte(188.0 * op), 0xB6, 0x92, 0x68), 0.50));
            rimBr.GradientStops.Add(new GradientStop(MediaColor.FromArgb(ClampByte(168.0 * op), 0x8E, 0x62, 0x56), 1.00));
            rimBr.Freeze();
            _rimTrimPen = new MediaPen(rimBr, 1.45) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            _rimTrimPen.Freeze();

            SolidColorBrush sfBr = new SolidColorBrush(MediaColor.FromArgb(ClampByte(224.0 * op), 0x3D, 0x31, 0x36));
            sfBr.Freeze();
            _sealFill = sfBr;
            SolidColorBrush goldSolid = new SolidColorBrush(MediaColor.FromArgb(ClampByte(220.0 * op), 0xF1, 0xCD, 0x90));
            goldSolid.Freeze();
            _sealGoldPen = new MediaPen(goldSolid, 1.0) { LineJoin = PenLineJoin.Round };
            _sealGoldPen.Freeze();

            // 6 active top carved flame vents (3 left, 3 right)
            double[] vu = new double[] { 0.14, 0.25, 0.36, 0.64, 0.75, 0.86 };
            for (int i = 0; i < 6; i++)
            {
                _ventPts[i] = new MediaPoint(x + w * vu[i], y + 0.4);
                _ventArcU[i] = (i < 3) ? ((0.5 - vu[i]) / 0.5) : ((vu[i] - 0.5) / 0.5);
            }

            // Build 128-point equal-arc-length tables for top-outward & bottom-return ignition paths!
            BuildHalfPerimeterArcs(x, y, w, h, cr, b);
        }

        private static StreamGeometry BuildProwEndCapGeometry(Func<double, double, MediaPoint> map)
        {
            // Sleek sculpted obsidian-bronze upturned prow sweeping OUTSIDE the glass Dock end (灵焰莲花与玻璃桌面.png!)
            StreamGeometry sg = new StreamGeometry();
            using (StreamGeometryContext ctx = sg.Open())
            {
                // Start at sharp upturned outer horn tip (0.02, 0.04) -> sweep smoothly along upper ridge to glass corner (0.98, 0.14)
                ctx.BeginFigure(map(0.02, 0.04), true, true);
                ctx.BezierTo(map(0.14, 0.26), map(0.46, 0.16), map(0.98, 0.14), true, false);
                // Inner concave crescent hugging the rounded glass Dock corner tightly (never enters icon area!)
                ctx.BezierTo(map(0.68, 0.24), map(0.66, 0.78), map(0.98, 0.94), true, false);
                // Lower outer hull curving back up smoothly into the razor-sharp prow tip!
                ctx.BezierTo(map(0.50, 0.98), map(0.18, 0.88), map(0.06, 0.56), true, false);
                ctx.BezierTo(map(0.00, 0.36), map(-0.01, 0.18), map(0.02, 0.04), true, false);
            }
            sg.Freeze();
            return sg;
        }

        private static StreamGeometry BuildCarvedLotusLeavesGeometry(Func<double, double, MediaPoint> map)
        {
            // Two overlapping sculpted bronze botanical lotus leaves nestled in the lower prow curve!
            StreamGeometry sg = new StreamGeometry();
            using (StreamGeometryContext ctx = sg.Open())
            {
                // Outer upturned scalloped leaf
                ctx.BeginFigure(map(0.14, 0.58), true, true);
                ctx.BezierTo(map(0.24, 0.44), map(0.42, 0.46), map(0.46, 0.64), true, false);
                ctx.BezierTo(map(0.42, 0.82), map(0.22, 0.84), map(0.14, 0.58), true, false);
                // Inner sweeping lotus leaf tucked beside the rounded glass bezel
                ctx.BeginFigure(map(0.36, 0.74), true, true);
                ctx.BezierTo(map(0.48, 0.58), map(0.66, 0.62), map(0.76, 0.84), true, false);
                ctx.BezierTo(map(0.62, 0.94), map(0.42, 0.92), map(0.36, 0.74), true, false);
            }
            sg.Freeze();
            return sg;
        }

        private static void AppendLeafVeins(StreamGeometryContext ctx, Func<double, double, MediaPoint> map, double ox, double oy)
        {
            // Sculpted sweeping prow fold crease (upper ridge -> inner glass hug)
            MediaPoint a0 = map(0.05, 0.14), a1 = map(0.22, 0.36), a2 = map(0.56, 0.24), a3 = map(0.86, 0.16);
            ctx.BeginFigure(new MediaPoint(a0.X + ox, a0.Y + oy), false, false);
            ctx.BezierTo(new MediaPoint(a1.X + ox, a1.Y + oy), new MediaPoint(a2.X + ox, a2.Y + oy), new MediaPoint(a3.X + ox, a3.Y + oy), true, false);

            // Inner crescent fold hugging glass Dock end
            MediaPoint c0 = map(0.86, 0.18), c1 = map(0.58, 0.34), c2 = map(0.58, 0.74), c3 = map(0.88, 0.92);
            ctx.BeginFigure(new MediaPoint(c0.X + ox, c0.Y + oy), false, false);
            ctx.BezierTo(new MediaPoint(c1.X + ox, c1.Y + oy), new MediaPoint(c2.X + ox, c2.Y + oy), new MediaPoint(c3.X + ox, c3.Y + oy), true, false);

            // Delicate carved botanical veins radiating inside the two inlaid lotus leaves
            MediaPoint v1 = map(0.20, 0.62), v1t = map(0.40, 0.60);
            ctx.BeginFigure(new MediaPoint(v1.X + ox, v1.Y + oy), false, false);
            ctx.LineTo(new MediaPoint(v1t.X + ox, v1t.Y + oy), true, false);
            MediaPoint v2 = map(0.42, 0.78), v2t = map(0.68, 0.80);
            ctx.BeginFigure(new MediaPoint(v2.X + ox, v2.Y + oy), false, false);
            ctx.LineTo(new MediaPoint(v2t.X + ox, v2t.Y + oy), true, false);
        }

        private static void AppendBrokenBevel(StreamGeometryContext ctx, Func<double, double, MediaPoint> map, double ox, double oy)
        {
            // Razor-fine champagne-gold highlight along the upturned prow spine (with natural metal shadow breaks!)
            MediaPoint a0 = map(0.02, 0.04), a1 = map(0.14, 0.26), a2 = map(0.46, 0.16), a3 = map(0.98, 0.14);
            MediaPoint pStart = CubicBez(a0, a1, a2, a3, 0.04);
            ctx.BeginFigure(new MediaPoint(pStart.X + ox, pStart.Y + oy), false, false);
            for (int i = 1; i <= 10; i++)
            {
                MediaPoint pt = CubicBez(a0, a1, a2, a3, 0.04 + 0.56 * (i / 10.0));
                ctx.LineTo(new MediaPoint(pt.X + ox, pt.Y + oy), true, false);
            }
            MediaPoint pRes = CubicBez(a0, a1, a2, a3, 0.72);
            ctx.BeginFigure(new MediaPoint(pRes.X + ox, pRes.Y + oy), false, false);
            for (int i = 1; i <= 5; i++)
            {
                MediaPoint pt = CubicBez(a0, a1, a2, a3, 0.72 + 0.26 * (i / 5.0));
                ctx.LineTo(new MediaPoint(pt.X + ox, pt.Y + oy), true, false);
            }

            // Inner glass-hugging crescent bevel catchlight
            MediaPoint c0 = map(0.92, 0.16), c1 = map(0.66, 0.28), c2 = map(0.66, 0.78), c3 = map(0.94, 0.94);
            MediaPoint qStart = CubicBez(c0, c1, c2, c3, 0.12);
            ctx.BeginFigure(new MediaPoint(qStart.X + ox, qStart.Y + oy), false, false);
            for (int i = 1; i <= 10; i++)
            {
                MediaPoint pt = CubicBez(c0, c1, c2, c3, 0.12 + 0.78 * (i / 10.0));
                ctx.LineTo(new MediaPoint(pt.X + ox, pt.Y + oy), true, false);
            }
        }

        private void BuildHalfPerimeterArcs(double x, double y, double w, double h, double cr, double b)
        {
            double midX = x + w * 0.5;
            double topSpanL = Math.Max(10.0, (midX - (x + cr)));
            double topSpanR = Math.Max(10.0, ((x + w - cr) - midX));
            double arcQuarter = Math.PI * 0.5 * cr;
            double totalTopL = topSpanL + arcQuarter;
            double totalTopR = topSpanR + arcQuarter;

            for (int i = 0; i < ArcSamples; i++)
            {
                double u = (double)i / (ArcSamples - 1);
                // Left top outward: center -> left top corner -> mid-left volute
                double sL = u * totalTopL;
                if (sL <= topSpanL)
                {
                    _leftTopArc[i] = new MediaPoint(midX - sL, y);
                }
                else
                {
                    double ang = -Math.PI * 0.5 - ((sL - topSpanL) / Math.Max(1.0, cr));
                    _leftTopArc[i] = new MediaPoint(x + cr + Math.Cos(ang) * cr, y + cr + Math.Sin(ang) * cr);
                }

                // Right top outward: center -> right top corner -> mid-right volute
                double sR = u * totalTopR;
                if (sR <= topSpanR)
                {
                    _rightTopArc[i] = new MediaPoint(midX + sR, y);
                }
                else
                {
                    double ang = -Math.PI * 0.5 + ((sR - topSpanR) / Math.Max(1.0, cr));
                    _rightTopArc[i] = new MediaPoint(x + w - cr + Math.Cos(ang) * cr, y + cr + Math.Sin(ang) * cr);
                }

                // Bottom return inward: lower-left corner -> bottom-center lotus seal
                double sbL = u * totalTopL;
                if (sbL <= arcQuarter)
                {
                    double ang = Math.PI - (sbL / Math.Max(1.0, cr));
                    _leftBotArc[i] = new MediaPoint(x + cr + Math.Cos(ang) * cr, y + h - cr + Math.Sin(ang) * cr);
                }
                else
                {
                    _leftBotArc[i] = new MediaPoint(x + cr + (sbL - arcQuarter), y + h);
                }

                double sbR = u * totalTopR;
                if (sbR <= arcQuarter)
                {
                    double ang = (sbR / Math.Max(1.0, cr));
                    _rightBotArc[i] = new MediaPoint(x + w - cr + Math.Cos(ang) * cr, y + h - cr + Math.Sin(ang) * cr);
                }
                else
                {
                    _rightBotArc[i] = new MediaPoint(x + w - cr - (sbR - arcQuarter), y + h);
                }
            }
        }

        public void DrawStaticReliefLayers(DrawingContext dc, double op, double botLit, double sealPulse)
        {
            if (_leftCapOuterGeo == null) return;
            // Layer 0: Sleek outward-sweeping dark obsidian/bronze prow end-caps + inlaid sculpted lotus leaves
            dc.DrawGeometry(_metalFillL, null, _leftCapOuterGeo);
            dc.DrawGeometry(_metalFillR, null, _rightCapOuterGeo);
            if (_leftLeafInlayGeo != null)
            {
                dc.DrawGeometry(_leafBronzeFill, _groovePen, _leftLeafInlayGeo);
                dc.DrawGeometry(_leafBronzeFill, _groovePen, _rightLeafInlayGeo);
            }
            if (_rimTrimGeo != null)
            {
                dc.DrawGeometry(null, _rimTrimPen, _rimTrimGeo);
            }
            if (_bottomPerfGeo != null)
            {
                dc.DrawGeometry(null, _groovePen, _bottomPerfGeo);
            }
            // Layer 1: Recessed engraved shadow grooves & leaf veins
            dc.DrawGeometry(null, _groovePen, _grooveGeo);
            // Layer 2: Razor-fine champagne-gold catchlight bevels
            dc.DrawGeometry(null, _bevelPen, _bevelGeo);
            // Subtle signature tip accents (left ice-cyan prow tip, right crimson-ember prow tip + tiny golden inner fold ember!)
            double tipBoost = 0.42 + 0.58 * botLit;
            RadialGradientBrush lTipBr = new RadialGradientBrush(
                MediaColor.FromArgb(ClampByte(185.0 * op * tipBoost), 96, 226, 255),
                MediaColor.FromArgb(0, 32, 168, 255));
            lTipBr.Freeze();
            dc.DrawEllipse(lTipBr, null, _leftTipPt, 9.5, 9.5);
            RadialGradientBrush rTipBr = new RadialGradientBrush(
                MediaColor.FromArgb(ClampByte(185.0 * op * tipBoost), 255, 118, 62),
                MediaColor.FromArgb(0, 240, 48, 24));
            rTipBr.Freeze();
            dc.DrawEllipse(rTipBr, null, _rightTipPt, 9.5, 9.5);
            if (botLit > 0.15)
            {
                SolidColorBrush slitBr = new SolidColorBrush(MediaColor.FromArgb(ClampByte(178.0 * op * botLit), 255, 214, 124));
                slitBr.Freeze();
                MediaPen slitPen = new MediaPen(slitBr, 1.35) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                slitPen.Freeze();
                dc.DrawLine(slitPen, _leftFoldSlit0, _leftFoldSlit1);
                dc.DrawLine(slitPen, _rightFoldSlit0, _rightFoldSlit1);
            }
            // Bottom-center sculpted lotus medallion seal
            dc.DrawGeometry(_sealFill, _sealGoldPen, _bottomSealGeo);
            if (botLit > 0.05 || sealPulse > 0.02)
            {
                double glowA = Math.Min(0.72, 0.28 * botLit + 0.56 * sealPulse) * op;
                RadialGradientBrush sb = new RadialGradientBrush(
                    MediaColor.FromArgb(ClampByte(glowA * 255.0), 0xFF, 0xF4, 0xD0),
                    MediaColor.FromArgb(0, 0xF9, 0x79, 0x38));
                sb.Freeze();
                dc.DrawEllipse(sb, null, _sealCenter, 16.0 + 10.0 * sealPulse, 8.0 + 5.0 * sealPulse);
            }
        }

        public void DrawIgnitionPropagationFronts(
            DrawingContext dc, double op, double sc,
            double wSec, double topProg, double cornerProg, double botProg, double sealPulse)
        {
            // w=0..0.06s: crisp golden contact ignition spark at the lotus cradle
            if (wSec <= 0.14)
            {
                double sp = 1.0 - Clamp01((wSec - 0.04) / 0.10);
                double rad = (4.5 + 8.5 * Clamp01(wSec / 0.06)) * sc;
                RadialGradientBrush ig = new RadialGradientBrush(
                    MediaColor.FromArgb(ClampByte(sp * 230.0 * op), 0xFF, 0xF4, 0xD0),
                    MediaColor.FromArgb(0, 0xFF, 0xD0, 0x73));
                ig.Freeze();
                dc.DrawEllipse(ig, null, _leftTopArc[0], rad * 1.4, rad * 0.85);
            }

            // Stage 1: Lit top-groove trails + blazing 12-18 DIP flame fronts racing to both corners!
            if (topProg > 0.005)
            {
                DrawLitArcProgress(dc, _leftTopArc, topProg, 0.12, op, sc, true);
                DrawLitArcProgress(dc, _rightTopArc, topProg, 0.88, op, sc, true);
            }

            // Light each of the 6 top flame vents as soon as the traveling front passes its arc coordinate!
            for (int i = 0; i < 6; i++)
            {
                if (topProg >= _ventArcU[i])
                {
                    double age = Clamp01((topProg - _ventArcU[i]) / 0.18);
                    double pulse = 0.55 + 0.45 * Math.Sin(age * Math.PI);
                    double xNorm = (i < 3) ? 0.16 : 0.84;
                    MediaColor vc = BtthDynamicFlameEngine.SampleDualFlameColor(xNorm, 0.82, ClampByte(pulse * 210.0 * op));
                    RadialGradientBrush vb = new RadialGradientBrush(vc, MediaColor.FromArgb(0, vc.R, vc.G, vc.B));
                    vb.Freeze();
                    dc.DrawEllipse(vb, null, _ventPts[i], (7.5 + 4.0 * pulse) * sc, (5.0 + 3.0 * pulse) * sc);
                }
            }

            // Stage 2: Returning bottom flame fronts closing onto the bottom lotus medallion seal!
            if (botProg > 0.005)
            {
                DrawLitArcProgress(dc, _leftBotArc, botProg, 0.22, op, sc, false);
                DrawLitArcProgress(dc, _rightBotArc, botProg, 0.78, op, sc, false);
            }
        }

        private static void DrawLitArcProgress(DrawingContext dc, MediaPoint[] arc, double prog, double xNorm, double op, double sc, bool isTop)
        {
            int endIdx = Math.Max(1, Math.Min(ArcSamples - 1, (int)Math.Round(prog * (ArcSamples - 1))));
            // 1) Already-lit permanent glowing groove segment (never fades back to dark after head passes!)
            StreamGeometry litGeo = new StreamGeometry();
            using (StreamGeometryContext ctx = litGeo.Open())
            {
                ctx.BeginFigure(arc[0], false, false);
                for (int i = 1; i <= endIdx; i++) ctx.LineTo(arc[i], true, false);
            }
            litGeo.Freeze();
            MediaColor grooveC = BtthDynamicFlameEngine.SampleDualFlameColor(xNorm, 0.62, ClampByte(112.0 * op));
            SolidColorBrush gBr = new SolidColorBrush(grooveC);
            gBr.Freeze();
            dc.DrawGeometry(null, new MediaPen(gBr, 2.2 * sc) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, litGeo);

            // 2) Moving bright front head (10-18 DIP) + glowing tail (~40 DIP)
            if (prog < 0.995)
            {
                int tailStart = Math.Max(0, endIdx - 14);
                StreamGeometry headGeo = new StreamGeometry();
                using (StreamGeometryContext ctx = headGeo.Open())
                {
                    ctx.BeginFigure(arc[tailStart], false, false);
                    for (int i = tailStart + 1; i <= endIdx; i++) ctx.LineTo(arc[i], true, false);
                }
                headGeo.Freeze();
                MediaColor hc = BtthDynamicFlameEngine.SampleDualFlameColor(xNorm, 0.92, ClampByte(235.0 * op));
                SolidColorBrush hBr = new SolidColorBrush(hc);
                hBr.Freeze();
                dc.DrawGeometry(null, new MediaPen(hBr, (isTop ? 3.2 : 2.6) * sc) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, headGeo);

                MediaPoint tip = arc[endIdx];
                RadialGradientBrush hb = new RadialGradientBrush(
                    MediaColor.FromArgb(ClampByte(235.0 * op), 0xFF, 0xF4, 0xD0),
                    MediaColor.FromArgb(0, hc.R, hc.G, hc.B));
                hb.Freeze();
                dc.DrawEllipse(hb, null, tip, 11.0 * sc, 6.5 * sc);
            }
        }

        public void DrawSettledFireVentsAndSealBreath(DrawingContext dc, double t, double op, double sc, bool reducedMotion)
        {
            for (int i = 0; i < 6; i++)
            {
                double xNorm = (i < 3) ? (0.14 + i * 0.11) : (0.64 + (i - 3) * 0.11);
                double wave = reducedMotion ? 0.65 : (0.48 + 0.42 * Math.Sin(t * 4.2 + i * 1.35));
                MediaColor vc = BtthDynamicFlameEngine.SampleDualFlameColor(xNorm, 0.78, ClampByte(wave * 175.0 * op));
                RadialGradientBrush vb = new RadialGradientBrush(vc, MediaColor.FromArgb(0, vc.R, vc.G, vc.B));
                vb.Freeze();
                dc.DrawEllipse(vb, null, _ventPts[i], 7.0 * sc, 4.2 * sc);
            }
            double sb = reducedMotion ? 0.42 : (0.32 + 0.18 * Math.Sin(t * 1.75));
            RadialGradientBrush sealGlow = new RadialGradientBrush(
                MediaColor.FromArgb(ClampByte(sb * 195.0 * op), 0xFF, 0xD0, 0x73),
                MediaColor.FromArgb(0, 0xF9, 0x79, 0x38));
            sealGlow.Freeze();
            dc.DrawEllipse(sealGlow, null, _sealCenter, 13.0 * sc, 5.5 * sc);
        }
    }
}
