using System;
using System.Windows;
using System.Windows.Media;

namespace GlassDesk
{
    // A local rig. Origin is the axis of the last neck segment; +X points to the muzzle.
    // Rigid forms use frozen vector layers; only the jaw and long streamers move.
    internal sealed class OceanDragonHead
    {
        private static Point P(double x,double y) { return new Point(x,y); }
        private static Color Rgb(uint value)
        {
            return Color.FromArgb(value<=0xffffff ? (byte)255 : (byte)(value>>24),
                (byte)(value>>16),(byte)(value>>8),(byte)value);
        }
        private static Brush ColorOf(uint v)
        {
            var b=new SolidColorBrush(Rgb(v)); b.Freeze(); return b;
        }
        private static Brush Shade(double x,double y,params uint[] tones)
        {
            var b=new LinearGradientBrush {StartPoint=P(x<0?-x:0,y<0?-y:0),EndPoint=P(x>0?x:0,y>0?y:0)};
            for(int i=0;i<tones.Length;i++)b.GradientStops.Add(new GradientStop(Rgb(tones[i]),(double)i/(tones.Length-1)));
            b.Freeze(); return b;
        }
        private static Brush Light(uint hue)
        {
            var col=Rgb(hue);
            var b=new RadialGradientBrush(col,Color.FromArgb(0,col.R,col.G,col.B));
            b.Freeze();return b;
        }
        private static Pen Edge(Brush brush,double thickness)
        {
            var pen=new Pen(brush,thickness){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,
                LineJoin=PenLineJoin.Round};
            pen.Freeze();return pen;
        }
        private static DrawingGroup Layer(Action<DrawingContext> build)
        {
            var g=new DrawingGroup();
            using(var d=g.Open())build(d);
            g.Freeze();return OceanStageArt.Plate(g,3.85);
        }
        private static void Mark(DrawingContext d,Brush brush,string data,Pen pen=null)
        {
            var shape=Geometry.Parse(data);shape.Freeze();d.DrawGeometry(brush,pen,shape);
        }
        private static void Rule(DrawingContext d,Pen pen,string data) { Mark(d,null,data,pen); }
        private static void Set(DrawingContext d,double x,double y,double sx,double sy,double angle)
        {
            var m=new Matrix();
            m.Scale(sx,sy);
            if(angle!=0)m.Rotate(angle);
            m.Translate(x,y);
            d.PushTransform(new MatrixTransform(m));
        }
        private static void Part(DrawingContext d,DrawingGroup group,double x,double y,double sx,double sy,double angle)
        {
            Set(d,x,y,sx,sy,angle);d.DrawDrawing(group);d.Pop();
        }

        private static readonly Brush Ink=ColorOf(0x040b18),Deep=ColorOf(0x071c33),Pool=ColorOf(0x0c445f),
            Ice=ColorOf(0xd6fbff),Glacier=ColorOf(0x6defff),Shallow=ColorOf(0x269cb8),
            Shine=ColorOf(0xf4ffff),Ghost=ColorOf(0x6055faff),Mist=ColorOf(0x80249caf),
            Horn=Shade(.19,1,0xaeffff,0x49dde1,0x1c829e,0x0e5169,0x102842),
            HornShade=Shade(.5,1,0x15a3bc,0x0f5474,0x0a284d),
            HornEdge=Shade(.73,1,0xeaffff,0x69fced,0x0d86af),
            Armor=Shade(.18,1,0x459db0,0x186282,0x103951,0x0a1b36,0x0f405c),
            Velvet=Shade(.1,1,0x65e1e8,0x196889,0x103358,0x08182c),
            Shield=Shade(-.3,1,0x3aadc9,0x1d7697,0x0d3c65,0x08213b),
            Face=Shade(.36,1,0x3bcad6,0x146287,0x132e55,0x0a1631,0x0b3550),
            Cheek=Shade(.04,1,0x348691,0x165171,0x072342,0x071a30),
            Fur=Shade(.1,1,0x90f9fb,0x78dbe6,0x3a8cae,0x133c67),
            Locks=Shade(.2,1,0x33a5b3,0x0f4665,0x06203d),
            Stream=Shade(-1,.28,0xe7fdff,0x84e6ed,0x42badf,0x13456f),
            Frost=Shade(.6,1,0xfaffff,0x9ae4f4,0x5490aa,0xc0edff),
            Fang=Shade(.85,.29,0x24516f,0x8acadd,0xe8feff),
            Tooth=Shade(.4,-1,0xedffff,0x79c2d8,0x0c445e),
            Gill=Shade(.41,1,0x06213e,0x004e73,0x0f9ac8,0x071628),
            Eye=Shade(.3,-1,0xf4ffff,0xaefbff,0x0be6ff,0x0051a4),
            Lash=Light(0x861ddfff),Aura=Light(0x7d10b5e8),Smoke=Light(0x460abcdc),Flame=Light(0xb961fbff);
        private static readonly Pen Foil=Edge(Ice,.52),Sliver=Edge(Glacier,.78),Rim=Edge(Shallow,.69),
            Stroke=Edge(Ink,1.17),Nick=Edge(Deep,.57),Fiber=Edge(Glacier,.34),Ripple=Edge(Mist,.46),
            Etch=Edge(Pool,.6),Ray=Edge(Shine,.62),Veil=Edge(Ghost,.46);

        // Layers have separate pivots for a moving silhouette at long focal lengths.
        private readonly DrawingGroup Curl=Layer(BuildCurl),Lock=Layer(BuildLock),Antler=Layer(BuildAntler),
            Nape=Layer(BuildNape),Crane=Layer(BuildChin),Mandible=Layer(BuildJaw),
            Muzzle=Layer(BuildSkull),Frill=Layer(BuildFrill),Glint=Layer(BuildGlint);

        // Scalloped blue undercoat, followed by silver tufts with thinner split tips.
        private static void BuildCurl(DrawingContext d)
        {
            Mark(d,Locks,"M8,-5 C-10,-22 -25,-20 -45,-8 C-76,9 -88,-9 -102,-17 C-91,3 -84,21 -48,15 Q-73,24 -90,13 C-72,41 -35,20 -14,17 Q3,13 8,-5Z",Etch);
            Mark(d,Shade(.2,.88,0x8bdbe7,0x184773,0x0d294c),"M5,-6 Q-18,-28 -51,-4 Q-77,8 -95,-9 Q-68,18 -41,6 Q-23,-4 5,-6Z");
            Mark(d,Shallow,"M-35,16 Q-59,33 -82,21 Q-63,30 -35,16Z");
            Rule(d,Rim,"M4,-10 Q-17,-28 -46,-8 C-73,10 -93,-12 -103,-16 M-88,16 Q-64,31 -38,15");
            Rule(d,Veil,"M-16,-22 C-48,-19 -66,19 -109,-22");
        }
        private static void BuildLock(DrawingContext d)
        {
            Mark(d,Stream,"M7,4 C-18,4 -35,-27 -60,-20 C-81,-15 -99,-34 -102,-50 C-105,-27 -88,-7 -65,-5 C-92,-9 -86,11 -118,-9 Q-96,16 -73,8 Q-55,4 -45,17 Q-28,29 -9,19Z",Etch);
            Mark(d,Fur,"M-9,5 C-32,1 -42,-19 -62,-16 Q-93,-11 -101,-43 Q-88,-17 -65,-25 Q-47,-32 -20,-9 Z");
            Mark(d,Ice,"M3,3 C-14,5 -32,-25 -61,-20 Q-90,-18 -97,-33 Q-84,-21 -63,-26 C-32,-32 -17,1 3,3Z");
            Mark(d,Locks,"M0,7 C-39,24 -54,-27 -100,-1 C-68,-14 -70,9 -101,3 Q-76,14 -65,7 C-50,-1 -41,44 0,7Z");
            Mark(d,Ghost,"M-8,10 C-37,28 -53,-17 -85,-6 Q-67,-14 -45,-5 Q-21,11 -8,10Z");
            Rule(d,Foil,"M-27,1 C-75,-28 -85,3 -101,-45 M-66,6 Q-102,17 -116,-8 M-55,5 Q-28,24 -21,17");
            Rule(d,Veil,"M-93,-13 C-108,-29 -114,-44 -98,-68 C-105,-58 -108,-48 -105,-38 M-70,-2 Q-96,6 -121,-19");
        }


        // Fused prismatic branches, bevels and refracted highlights, all in head space.
        private static void BuildAntler(DrawingContext d)
        {
            Mark(d,Horn,"M21,-31 Q15,-63 -18,-70 L-56,-75 Q-76,-76 -98,-99 Q-74,-87 -63,-88 L-25,-88 Q-36,-101 -60,-107 Q-85,-117 -96,-144 Q-77,-121 -52,-121 L-26,-115 Q-38,-126 -34,-162 Q-28,-131 -4,-110 L15,-85 Q12,-107 23,-128 Q18,-108 29,-87 L40,-67 L46,-38Z",Sliver);
            Mark(d,HornShade,"M-95,-144 L-73,-120 L-27,-105 L-7,-87 L-20,-88 L-32,-98 L-67,-111Z M-97,-98 L-65,-82 L-15,-82 L14,-66 L31,-39 L21,-31 L14,-58 L-16,-70 L-56,-75 L-77,-81Z M-34,-159 L-24,-126 L4,-100 L21,-75 L34,-49 L28,-53 L-3,-96 L-30,-123Z M23,-127 L21,-99 L39,-68 L44,-41 L34,-53 L31,-75 L17,-96Z");
            Mark(d,HornEdge,"M-94,-142 L-74,-126 L-56,-122 L-24,-115 L-9,-102 L-33,-111 L-58,-115 L-75,-121Z M-96,-98 L-71,-89 L-23,-88 L-10,-82 L-56,-85 L-71,-85Z M-34,-160 L-26,-139 L-7,-115 L13,-89 L20,-73 L-9,-110 L-26,-132Z M23,-126 L24,-102 L34,-81 L26,-89 L21,-103Z");
            Mark(d,Ice,"M-54,-121 L-29,-116 L-14,-108Z M-28,-139 L-16,-125 L-19,-121Z M-61,-87 L-24,-89 L-20,-86Z M22,-125 L23,-105 L20,-101Z");
            Mark(d,Ghost,"M21,-57 L-11,-79 L-49,-81 L-14,-74 L6,-62 L25,-46Z M6,-94 L25,-72 L22,-63Z");
            Rule(d,Foil,"M-96,-144 Q-78,-121 -53,-121 L-34,-117 M-34,-162 Q-24,-128 -8,-115 M-61,-87 L-25,-88 M23,-128 Q18,-106 29,-87");
            Rule(d,Fiber,"M-95,-143 L-73,-120 L-31,-108 L-5,-88 L18,-58 M-96,-97 L-66,-82 L-25,-81 L-2,-73 L12,-58 M-34,-155 L-27,-128 L-2,-101 L20,-73 L26,-62 M22,-121 L19,-102 L33,-70 L36,-55");
            Rule(d,Nick,"M-24,-87 L-11,-85 L4,-74 M14,-85 L28,-64 M-27,-115 L-16,-108");
            d.DrawEllipse(Smoke,null,P(-19,-99),56,39);
            Mark(d,Armor,"M9,-52 L12,-69 L24,-57 L26,-78 L33,-62 L44,-73 L44,-61 L55,-65 L50,-37 L23,-27Z",Nick);
            Mark(d,HornEdge,"M13,-68 L22,-54 L25,-42 L19,-47Z M26,-76 L34,-58 L33,-43Z M53,-64 L51,-45 L45,-40Z");
            Rule(d,Sliver,"M13,-68 L24,-57 L26,-77 L33,-61 L43,-72 M46,-60 L54,-65");
            Mark(d,Velvet,"M15,-51 L21,-44 L28,-51 L32,-43 L42,-56 L46,-44 L52,-51 L50,-39 L37,-31 L20,-35Z",Nick);
            Mark(d,Horn,"M24,-45 L28,-50 L31,-43 L27,-36Z M37,-39 L42,-53 L44,-44Z");
            Mark(d,Ice,"M26,-44 L28,-47 L28,-40Z M39,-43 L42,-50 L42,-47Z");
            Rule(d,Fiber,"M20,-43 L28,-51 L32,-43 L42,-55 M22,-36 L29,-31 L45,-38 M34,-62 L37,-57 L43,-69");
            Rule(d,Veil,"M-54,-80 L-35,-79 L-25,-76 M-28,-122 L-12,-108 L-7,-101 M-40,-109 L-24,-103 M-7,-78 L7,-72 L19,-55");
            d.DrawEllipse(Smoke,null,P(-24,-85),23,20);
            d.DrawEllipse(Smoke,null,P(-31,-123),17,29);
        }

        private static void BuildGlint(DrawingContext d)
        {
            d.DrawEllipse(Aura,null,P(0,0),22,19);
            d.DrawEllipse(Flame,null,P(0,0),4,4);
            Mark(d,Shine,"M0,-9 L1,-1 L16,0 L1,1 L0,6 L-1,1 L-17,0 L-1,-1Z");
        }

        private static void BuildNape(DrawingContext d)
        {
            Mark(d,Cheek,"M-34,-37 Q10,-69 52,-41 Q104,-24 84,27 C67,55 28,67 -12,52 L-23,44 Q16,13 -34,-37Z");
            Mark(d,Shield,"M36,-28 C6,-20 -6,-49 -37,-44 Q-25,-37 -19,-13 Q-6,1 12,-6Z",Nick);
            Mark(d,Armor,"M36,-3 Q-10,-26 -44,-13 Q-23,-9 -18,9 Q-6,29 25,13Z",Nick);
            Mark(d,Shield,"M35,15 Q4,-1 -50,14 Q-28,14 -24,31 Q-7,53 27,28Z",Nick);
            Mark(d,Velvet,"M53,20 Q12,23 -20,48 Q9,43 -4,64 Q29,67 53,20Z",Nick);
            Rule(d,Rim,"M-36,-44 Q-14,-44 -3,-33 M-42,-14 Q-31,-18 -6,-16 M-50,14 Q-18,5 4,9 M-16,47 Q6,33 35,27");
            Rule(d,Fiber,"M-25,-11 L-12,-6 M-23,14 L-3,17 M-11,45 L3,42");
        }
        private static void BuildChin(DrawingContext d)
        {
            Mark(d,Locks,"M163,44 C158,80 140,71 120,82 Q96,100 68,84 Q86,86 89,79 Q97,60 131,62 L138,45Z",Rim);
            Mark(d,Fur,"M157,43 C174,76 112,73 113,103 Q108,86 121,79 C79,87 95,115 52,107 C92,101 76,78 109,67 Q75,84 63,63 Q86,74 114,55Z",Nick);
            Mark(d,Ice,"M156,45 C172,68 107,80 113,103 C110,71 151,82 156,45Z M152,46 C126,72 86,79 63,63 C90,76 126,57 152,46Z");
            Mark(d,Stream,"M141,63 C80,73 104,105 53,107 Q87,118 103,92 Q110,79 141,63Z");
            Rule(d,Sliver,"M163,51 C173,79 107,70 116,111 M154,52 C150,83 109,60 93,93 Q78,111 53,107");
            Rule(d,Foil,"M154,45 C138,75 110,60 93,85 Q71,110 63,105 M139,69 Q118,71 113,91");
        }

        private static void BuildJaw(DrawingContext d)
        {
            Mark(d,Ink,"M64,13 Q100,24 124,28 L166,33 Q175,55 144,56 C104,54 93,41 68,47Z",Stroke);
            Mark(d,Gill,"M79,18 Q96,27 110,27 Q136,26 142,32 L166,32 L144,41 L102,35Z");
            Mark(d,Tooth,"M106,31 L112,19 L113,32Z M114,32 L121,20 L122,34Z M125,35 L132,25 L132,36Z M152,35 L161,23 L160,36Z");
            Mark(d,Fang,"M135,37 Q145,26 145,14 Q152,24 148,38Z M156,36 Q163,31 165,19 Q170,25 165,37Z",Nick);
            Rule(d,Foil,"M145,15 Q149,29 143,34 M165,20 Q167,30 163,34");
            Mark(d,Velvet,"M67,22 Q84,16 91,25 C115,43 131,35 151,37 Q165,36 172,29 C180,56 150,62 124,54 Q91,44 69,49Z",Stroke);
            Mark(d,Armor,"M79,27 Q100,30 108,37 Q123,43 143,42 Q158,39 162,42 Q142,56 107,45 L83,41Z");
            Mark(d,Deep,"M99,34 Q128,48 157,39 Q140,48 112,44Z M160,40 L166,35 L164,42Z");
            Mark(d,Shallow,"M155,50 Q166,50 173,34 Q174,48 155,50Z M134,54 Q155,56 158,51 Q155,58 134,54Z");
            Rule(d,Rim,"M90,28 C120,49 151,35 161,38 L172,31 M96,46 Q120,59 144,56 Q163,56 169,45");
            Rule(d,Foil,"M170,33 Q164,40 149,39 M130,56 Q154,59 167,48 M102,45 L116,51");
            Rule(d,Veil,"M151,44 L147,50 L139,53 M141,44 L136,49 L127,52 M130,45 L124,49 L116,50 M119,44 L112,47 L105,47");
        }

        private static void BuildSkull(DrawingContext d)
        {
            // Far temple and nasal ridge silhouetted beyond the near brow.
            Mark(d,Velvet,"M51,-32 Q67,-57 91,-48 Q101,-48 110,-65 L111,-52 L126,-58 Q116,-48 112,-40 Q112,-45 137,-45 Q124,-39 121,-23 L116,-13 L125,0 L96,1Z",Nick);
            Rule(d,Sliver,"M92,-47 Q104,-48 110,-64 M119,-38 L135,-44 M123,-34 L118,-13");
            Mark(d,Ink,"M100,-26 L124,-26 L115,-12 L112,-6 L104,-7Z");
            Mark(d,Glacier,"M112,-17 L121,-24 Q115,-12 110,-10Z");
            d.DrawEllipse(Aura,null,P(115,-17),10,11);
            Mark(d,Ink,"M62,-6 Q94,-5 118,-10 L173,15 L177,25 Q163,35 135,31 L113,30 L86,24 L65,33Z");
            Mark(d,Gill,"M85,6 Q111,15 148,21 L168,26 Q148,31 118,25 L92,21Z");
            Mark(d,Tooth,"M161,21 L175,20 Q174,32 166,42 Q167,30 161,21Z M130,20 L142,21 L135,32Z");
            Mark(d,Fang,"M94,12 L104,15 L102,24Z M107,17 L117,17 L115,31Z M118,20 L128,19 L124,33Z M128,21 L139,22 L135,35Z",Nick);
            Mark(d,Fang,"M141,22 Q149,18 159,23 Q158,39 148,49 Q150,33 141,22Z M160,21 L171,19 Q170,31 161,36Z",Nick);
            Mark(d,Ice,"M148,23 L156,25 Q156,36 149,47 Q153,35 148,23Z M164,23 L169,23 L162,34Z");
            Rule(d,Ray,"M157,25 Q156,37 148,49 M170,24 L162,35");
            Mark(d,Face,"M15,-31 C30,-66 78,-65 99,-41 Q109,-39 118,-19 L129,-6 C142,3 150,-18 160,-19 Q172,-22 177,-9 Q186,-8 184,6 Q188,19 170,23 Q148,30 135,24 Q111,25 85,14 Q83,46 46,48 Q9,54 -7,34 Q21,6 15,-31Z",Stroke);
            Mark(d,Armor,"M35,-42 L58,-63 L70,-52 L85,-57 L86,-45 Q102,-45 108,-24 L117,-19 L127,-7 L117,-5 L97,-17Z",Nick);
            Mark(d,Shield,"M67,-48 L83,-53 L82,-43 L94,-44 L89,-37 L104,-34 L99,-27 L112,-26 L111,-20 L124,-10 L118,-4 L96,-15Z",Etch);
            Rule(d,Fiber,"M54,-59 L58,-62 L68,-51 L84,-56 L85,-45 M93,-44 L88,-37 L101,-34 L98,-27 L111,-25 M113,-23 L124,-10");
            Mark(d,Deep,"M41,-20 L66,-26 Q87,-29 109,-11 L122,-3 Q102,-4 104,2 L96,12 L81,15 L79,29 L47,14Z");
            Mark(d,Cheek,"M92,7 Q115,-9 129,-6 Q135,-4 150,-14 L151,10 L162,15 Q137,25 121,19 Q101,13 88,12Z");
            Mark(d,Shield,"M108,0 C124,-16 136,8 153,-16 Q137,10 124,3 Q123,8 116,10 L110,7 L100,10Z",Nick);
            Mark(d,Velvet,"M134,-2 L147,-7 L151,-15 L159,-16 L158,-6 Q151,5 135,8 L123,5Z",Nick);
            Mark(d,Shallow,"M107,2 L116,-5 L129,-5 L131,-2 L117,-3Z M132,0 Q143,-3 151,-12 L147,-4 L137,2Z");
            Rule(d,Veil,"M120,-4 L124,2 L114,8 M132,0 L136,5 L133,9 M143,-3 L145,3 L140,9");
            Nasal(d);
            Temple(d);
        }

        private static void Nasal(DrawingContext d)
        {
            Mark(d,Armor,"M91,7 Q110,9 126,14 Q137,16 152,7 L174,-1 Q185,0 185,12 Q175,27 146,26 C126,22 108,25 91,15Z",Nick);
            Mark(d,Deep,"M105,13 Q135,23 146,15 L166,9 Q149,25 128,20Z M151,23 Q169,16 176,6 Q171,22 151,23Z");
            Rule(d,Rim,"M87,11 Q113,24 138,23 Q163,30 183,14 M112,12 Q134,22 149,12");
            Rule(d,Foil,"M135,23 Q156,31 179,18 M183,16 L185,9");
            Mark(d,Velvet,"M146,-4 Q149,-19 159,-20 Q169,-23 177,-10 Q185,-8 185,3 L178,-2 Q174,3 166,5 L159,13 L149,14 L127,8 Q139,8 146,-4Z",Nick);
            Mark(d,Shield,"M144,5 Q145,-10 157,-13 Q169,-18 173,-4 L169,5 L157,10 L149,13Z",Etch);
            Mark(d,Ink,"M147,4 Q151,-12 165,-8 Q169,-7 166,-4 Q155,-1 153,6Z M175,-9 Q183,-8 182,-1 Q178,-5 175,-2Z");
            Mark(d,Shallow,"M147,3 Q153,-17 168,-8 Q160,-14 154,-12 Q147,-9 147,3Z M156,3 Q163,-4 169,-4 L166,2 L159,5Z");
            Mark(d,Ghost,"M149,-8 Q153,-22 166,-19 L175,-12 L170,-12 L162,-16 L151,-11Z M150,7 Q157,10 161,5 L158,10 L153,12Z");
            Rule(d,Sliver,"M145,-4 Q149,-19 160,-20 Q170,-22 176,-11 M178,-9 Q185,-7 185,2 M171,-2 Q164,6 157,6");
            Rule(d,Ray,"M149,-10 Q155,-21 166,-19 M150,-3 Q155,-10 165,-8");
            Rule(d,Fiber,"M139,8 L149,11 L156,10 M170,8 Q178,5 181,0 M157,-12 Q166,-16 171,-8");
            Mark(d,Pool,"M151,14 Q140,21 133,15 L121,9 Q132,10 141,4Z",Nick);
            Mark(d,Glacier,"M147,11 L141,14 L132,12 L141,10Z");
        }

        private static void Temple(DrawingContext d)
        {
            Mark(d,Armor,"M21,-7 L47,-6 Q78,18 99,3 Q91,29 53,21 L70,23 Q50,42 11,27Z",Nick);
            Mark(d,Shield,"M45,-7 Q71,5 82,5 Q75,13 65,12 L74,17 L60,19 L44,11Z",Nick);
            Mark(d,Pool,"M102,-7 L107,2 L96,12 L82,15 L87,11 L73,10 L80,7 L70,0Z",Nick);
            Rule(d,Rim,"M76,20 Q95,15 100,6 M62,19 L72,17 L65,12 M97,9 L87,13 L91,10 L80,10");
            Mark(d,Ink,"M49,-23 Q75,-21 89,-17 L107,-6 Q100,1 88,0 Q76,-1 72,-9 L63,-12 L75,-12Z");
            Mark(d,Eye,"M72,-18 C82,-17 90,-17 103,-7 Q98,-2 88,-4 Q82,-6 80,-12Z",Fiber);
            d.DrawEllipse(Lash,null,P(92,-10),22,13);
            Mark(d,Shine,"M79,-15 L92,-13 L102,-7 Q94,-4 87,-7Z");
            Mark(d,Deep,"M91,-15 Q96,-10 93,-3 Q89,-8 91,-15Z");
            d.DrawEllipse(Shine,null,P(94,-10),1.6,1.3);
            Rule(d,Sliver,"M105,-6 Q96,2 84,-3 Q78,-4 75,-9 M92,1 L88,4 L79,3 M70,-16 L61,-18");
            Mark(d,Shield,"M88,-20 Q100,-19 109,-8 L114,0 L104,-3 L95,-11 L70,-20Z",Nick);
            Mark(d,Velvet,"M112,-3 Q97,-18 83,-17 C67,-20 63,-30 35,-25 L10,-35 L39,-34 L28,-55 L72,-38 L86,-35 L94,-25Z",Nick);
            Mark(d,Fur,"M107,-10 C92,-29 77,-17 62,-31 Q51,-45 24,-48 Q42,-48 50,-46 L38,-55 Q68,-40 72,-42 L66,-50 Q78,-46 88,-33 Q102,-29 107,-10Z",Etch);
            Mark(d,Locks,"M104,-13 Q89,-25 74,-26 L52,-41 L71,-34 L66,-40 L85,-32Z");
            Mark(d,Ice,"M104,-13 C90,-30 84,-18 67,-30 Q55,-43 41,-46 Q54,-44 65,-36 C78,-23 96,-35 104,-13Z");
            Mark(d,Glacier,"M74,-42 L89,-34 L99,-27 L89,-30Z M69,-21 L92,-18 L101,-12 L89,-16Z");
            Rule(d,Foil,"M89,-35 Q106,-27 106,-12 M64,-29 Q79,-18 86,-22 M112,-3 L106,-5 L96,-14");
            Rule(d,Veil,"M79,-32 Q95,-31 99,-24 M96,-19 Q81,-23 61,-20 M94,-1 Q85,5 70,-4 M101,5 L89,9");
            Mark(d,Velvet,"M100,-41 L107,-45 L115,-38 L129,-43 L119,-30 L111,-25Z",Nick);
            Mark(d,Ghost,"M101,-41 L107,-44 L114,-36 L127,-41 L117,-33 L111,-35 L110,-30Z");
            Rule(d,Fiber,"M102,-42 L107,-45 L114,-37 L126,-41 M112,-32 L116,-33 L115,-29");
            d.DrawEllipse(Smoke,null,P(92,-9),28,19);
        }

        private static void BuildFrill(DrawingContext d)
        {
            Mark(d,Cheek,"M72,-4 Q66,26 92,15 Q82,52 51,58 L-14,42 Q3,28 -12,4 L-33,-33 L18,-20 L33,-45Z",Nick);
            Mark(d,Shield,"M57,-17 L39,-39 L17,-26 L-22,-37 Q4,3 48,8Z",Nick);
            Mark(d,Velvet,"M37,-22 L22,-16 L34,-11 L31,-7 L11,-9 L-15,-31 L5,-28 L12,-21 L20,-24Z",Nick);
            Rule(d,Rim,"M39,-38 L19,-27 L-20,-36 M35,-21 L23,-16 L33,-10 L21,-10 M38,-4 L25,-4 L9,-12");
            // Sail-like ear and a broken line of reflective cheek plates.
            Mark(d,Armor,"M59,-2 Q34,-22 -9,-21 Q-34,-28 -69,-60 Q-47,-19 -25,-12 L-48,-17 Q-19,7 23,0 L38,8Z",Stroke);
            Mark(d,Deep,"M43,-2 Q13,-18 -10,-16 L-32,-24 L-11,-6 L-24,-8 Q-13,-1 10,-4Z");
            Mark(d,Horn,"M34,-9 C-8,-24 -16,-2 -65,-56 C-13,-13 -7,-28 34,-9Z");
            Mark(d,Ghost,"M19,-3 L-14,-4 L-24,-12Z M-46,-16 L-16,-4 L-25,-4Z");
            Rule(d,Foil,"M-68,-59 Q-34,-24 -7,-20 L21,-14");
            Rule(d,Rim,"M-47,-16 Q-20,2 1,1 M-59,-46 Q-38,-22 -24,-19");
            Mark(d,Shield,"M86,19 Q56,25 43,3 L27,1 L34,8 L5,2 Q18,19 43,23 L31,30 L49,45 Q75,43 86,19Z",Stroke);
            Mark(d,Velvet,"M74,18 L48,4 L33,0 L39,9 L20,8 L46,21 L68,24Z",Nick);
            Mark(d,Pool,"M77,25 Q57,32 39,17 L48,31 L15,30 Q58,46 77,25Z",Nick);
            Mark(d,Shallow,"M73,25 L48,14 L58,23 L37,15 L46,25Z M76,30 L55,38 L45,36 L53,41Z");
            Rule(d,Fiber,"M70,17 L53,14 L42,9 M75,25 Q61,29 48,21 M72,34 L52,41 L45,38");
            Mark(d,Armor,"M89,12 Q83,44 58,53 L21,58 L36,48 L-3,46 L37,33 L44,39 L74,32Z",Nick);
            Mark(d,Shallow,"M86,22 Q69,50 42,50 L60,50Z M33,37 L39,40 L13,43Z");
            Rule(d,Rim,"M90,13 Q81,51 54,54 L24,57 M11,45 L37,37 L44,41 L58,39");
            // Recurved temple horn and trailing silver flame.
            Mark(d,HornShade,"M73,6 Q41,3 30,-6 Q-6,-4 -37,14 L-11,11 Q-27,26 -70,25 Q-25,47 3,31 L30,22 L17,34 Q49,29 73,6Z",Nick);
            Mark(d,Horn,"M63,7 Q15,4 -33,13 L-4,11 Q-26,28 -62,26 Q-27,36 -4,26 L35,13 L30,21Z");
            Mark(d,Ghost,"M-55,28 L-10,30 L48,12 L15,28 L17,22 L-10,34Z");
            Rule(d,Sliver,"M68,6 Q19,-12 -37,14 M-9,12 Q-28,26 -66,25 M-59,29 Q-14,44 28,23");
            Rule(d,Foil,"M67,7 Q28,3 -26,12 M-61,26 Q-22,32 11,19");
            Mark(d,HornShade,"M-36,34 Q-4,35 25,22 L13,29 L27,25 L36,17 L42,20 L56,11 L35,13 L29,19 L17,18Z");
            Mark(d,Ghost,"M-18,29 L6,24 L1,28 L14,21 L21,21 L-11,31Z M-21,17 L-8,11 L13,10 L-6,13Z");
            Rule(d,Fiber,"M-26,33 Q19,27 36,14 L32,20 L42,16 M38,24 L56,14 M-16,17 L4,10 L35,8 M3,30 L14,26");
            Mark(d,Velvet,"M36,-31 L47,-35 L58,-24 L49,-14 L35,-22Z",Nick);
            Mark(d,HornShade,"M36,-31 L46,-33 L52,-25 L48,-22 L39,-24Z");
            Mark(d,Ghost,"M37,-31 L46,-34 L49,-30 L42,-30 L40,-26Z");
            Rule(d,Veil,"M34,-30 L47,-35 L57,-25 M39,-28 L43,-31 L47,-28");
            Mark(d,Fur,"M89,12 Q70,22 56,3 L31,-12 L42,-12 L14,-31 Q40,-17 59,-21 Q68,-19 73,-4 Q65,-6 66,-10 Q75,9 89,12Z",Nick);
            Mark(d,Locks,"M75,10 Q58,-2 44,-8 L51,-6 L40,-19 L60,-11Z");
            Mark(d,Ice,"M85,14 Q73,10 58,-7 Q49,-13 43,-15 C57,-14 59,-22 67,-13 Q63,-20 49,-19 L29,-24 Q48,-16 61,-21 Q67,-20 69,-16 Q74,3 85,14Z");
            Rule(d,Foil,"M75,14 Q59,-3 37,-9 M81,8 L73,1 L70,-9 M27,-24 Q35,-19 43,-20");
            Rule(d,Fiber,"M63,-17 Q68,-11 69,-3 M61,2 Q49,-11 41,-10 M52,5 Q43,-2 29,-4");
        }

        private static void Whiskers(DrawingContext d,double a,double b,double c,bool front,double roar)
        {
            var g=new StreamGeometry();
            using(var path=g.Open())
            {
                if(front)
                {
                    double drop=78+8*a+29*roar, tail=76+31*c;
                    path.BeginFigure(P(140,10),true,true);
                    path.BezierTo(P(69,11),P(116,drop+1),P(49,drop),true,true);
                    path.BezierTo(P(-12,drop-1),P(-49,33+25*b),P(-115,55+20*b),true,true);
                    path.BezierTo(P(-151,67+20*b),P(-178,tail),P(-210,tail-33),true,true);
                    path.BezierTo(P(-178,tail+2),P(-151,69+20*b),P(-115,57+20*b),true,true);
                    path.BezierTo(P(-49,35+25*b),P(-12,drop+2),P(49,drop+3),true,true);
                    path.BezierTo(P(117,drop+4),P(77,12),P(140,10),true,true);
                }
                else
                {
                    double tip=137+17*c;
                    path.BeginFigure(P(171,4),true,true);
                    path.BezierTo(P(215,1),P(222,-41+14*a),P(179,-65+9*a),true,true);
                    path.BezierTo(P(149,-82+9*a),P(tip,-71-13*b),P(tip-17,-132-13*b),true,true);
                    path.BezierTo(P(tip,-68-13*b),P(149,-80+9*a),P(178,-63+9*a),true,true);
                    path.BezierTo(P(215,-41+14*a),P(211,-3),P(171,-1),true,true);
                }
            }
            g.Freeze();
            d.DrawGeometry(front?Stream:Frost,Ripple,g);
            d.DrawGeometry(null,Foil,g);
        }

        internal void Draw(DrawingContext d,double time,double roar,bool reduced)
        {
            double phase=time*4.9;
            double a=Math.Sin(phase),b=Math.Sin(phase-1.1),c=Math.Sin(phase-2.2);
            double lift=8*roar;
            Part(d,Curl,21,-17,1.89,.85,19+6*a+lift);
            Part(d,Curl,28,-4,1.42,-1,5+4*b+lift);
            Part(d,Curl,18,27,1.56,1,-11+6*c);
            Part(d,Curl,22,36,1.19,.67,-18+3*b-lift);
            if(!reduced)
            {
                Part(d,Lock,0,-19,1.33,.78,17+4*b+lift);
                Part(d,Lock,28,5,1.62,-.77,4+5*c+lift);
                Part(d,Lock,16,40,1.27,-.78,-11+5*a-lift);
            }
            Whiskers(d,a,b,c,false,roar);
            Part(d,Antler,56,-12,.72,.9,16);
            d.DrawDrawing(Nape);
            Part(d,Lock,25,-34,1.11,.7,14+4*c+lift);
            MarkThroat(d,roar);
            d.PushTransform(new RotateTransform(27*roar,73,20));
            d.PushTransform(new RotateTransform(5*b,145,51));
            d.DrawDrawing(Crane);
            d.Pop();
            d.DrawDrawing(Mandible);
            d.Pop();
            d.DrawDrawing(Muzzle);
            d.DrawDrawing(Antler);
            if(!reduced)
            {
                // Different periods keep the highlights from strobing in synchrony.
                double scale=.48+.39*Math.Sin(time*3.7);
                Part(d,Glint,-25,-86,scale,scale,-5+3*a);
                scale=.33+.27*Math.Sin(time*2.9+1);
                Part(d,Glint,72,-149,scale,scale,13-5*b);
            }
            Part(d,Lock,37,-24,.73,.49,6+2*b);
            Part(d,Lock,48,39,.82,-.56,-19+3*a-lift);
            d.DrawDrawing(Frill);
            d.DrawEllipse(Flame,null,P(93,-9),6+4*roar,3+2*roar);
            if(!reduced)
            {
                double glimmer=.18+.17*roar+.065*c;
                Part(d,Glint,95,-10,glimmer,glimmer,-3);
            }
            Whiskers(d,a,b,c,true,roar);
        }
        private static void MarkThroat(DrawingContext d,double roar)
        {
            var g=new StreamGeometry();
            using(var p=g.Open())
            {
                p.BeginFigure(P(61,9),true,true);
                p.LineTo(P(130,17),true,false);
                p.QuadraticBezierTo(P(96,22+11*roar),P(123-9*roar,41+21*roar),true,false);
                p.LineTo(P(75,40),true,false);
            }
            g.Freeze();
            d.DrawGeometry(Ink,null,g);
            d.DrawEllipse(Aura,null,P(107,24+10*roar),28,12+9*roar);
        }
    }
}
