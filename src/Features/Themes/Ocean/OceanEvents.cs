using System;
using System.Windows;
using System.Windows.Media;

namespace GlassDesk
{
    // A deterministic, seekable timeline. Sleep, dropped frames and repainting
    // at the same timestamp never create a queue of missed events.
    internal sealed class OceanEvents
    {
        internal const int Count = 4;
        private const double Slot = 58;
        private const double Jitter = 7;
        private const double Pi = Math.PI;
        private readonly double _width, _scale, _first;
        private readonly int _seed;
        internal int CurrentKind { get; private set; }
        internal double CurrentProgress { get; private set; }

        internal OceanEvents(double width, double scale, int seed)
        {
            _width=width; _scale=scale; _seed=seed;
            _first=5+5*RandomUnit(seed);
            CurrentKind=-1;
        }
        internal static double Duration(int kind)
        {
            switch(kind)
            {
                case 0: return 6.4;
                case 1: return 7.2;
                case 2: return 7.6;
                case 3: return 8.4;
                default: return 0;
            }
        }
        // One of 24 permutations per four events. The first position swaps
        // with the second if the previous block ended with the same motif.
        private int Order(int block)
        {
            int compact=0x3210;
            int key=unchecked(_seed+block*81247);
            for(int i=3;i>0;i--)
            {
                int a=i*4,b=4*(int)(RandomUnit(unchecked(key+597*i))*(i+1));
                int mask=((compact>>a)^(compact>>b))&15;
                compact^=(mask<<a)^(mask<<b);
            }
            return compact;
        }
        private int Kind(int index)
        {
            int block=index/Count, pos=index%Count;
            int order=Order(block);
            if(pos<2 && block>0 && (order&15)==(Order(block-1)>>12)) pos=1-pos;
            return (order>>(4*pos))&15;
        }
        private static double RandomUnit(int key)
        {
            unchecked
            {
                uint x=(uint)key+0x9e3779b9u;
                x^=x>>16; x*=0x7feb352du;
                x^=x>>15; x*=0x846ca68bu;
                return (x^(x>>16))/4294967296.0;
            }
        }
        internal void Draw(DrawingContext d,double seconds,bool reduced)
        {
            CurrentKind=-1; CurrentProgress=0;
            if(seconds<_first || double.IsNaN(seconds) || double.IsInfinity(seconds)) return;
            int index=(int)((seconds-_first+Jitter)/Slot);
            double offset=index==0?0:Jitter*(2*RandomUnit(unchecked(_seed+index*5711))-1);
            double age=seconds-(_first+index*Slot+offset);
            if(age<0 || age>=8.4) return;
            int kind=Kind(index);
            double duration=Duration(kind);
            if(age>=duration || AvailableWidth(_width,_scale)<=0) return;
            CurrentKind=kind; CurrentProgress=age/duration;
            DrawSample(d,_width,_scale,kind,CurrentProgress,reduced);
        }
        // Keep the ship clear on the left. The tower disappears below 465 units.
        private const double ShipSpace=244;
        private static double AvailableWidth(double width,double scale)
        {
            if(!(scale>.19 && width>=280*scale) || double.IsInfinity(width)) return 0;
            double gap=width-(ShipSpace+(width>=465*scale?182:5))*scale;
            return gap>190*.17 ? gap : 0;
        }
        internal static void DrawSample(DrawingContext d,double width,double scale,int kind,double progress,bool reduced)
        {
            if(!(progress>0 && progress<1) || kind<0 || kind>=Count) return;
            double gap=AvailableWidth(width,scale);
            if(gap<=0) return;
            double unit=Math.Min(Math.Min(scale,140/106.0),gap/190);
            double span=gap/unit;
            OceanTheme.At(d,ShipSpace*scale,0,unit,unit);
            d.PushClip(new RectangleGeometry(new Rect(0,-106,span,106)));
            d.PushOpacity(Ease(progress/.075)*Ease((1-progress)/.085));
            switch(kind)
            {
                case 0: FlyingFish(d,span,progress,reduced); break;
                case 1: MeteorShower(d,span,progress,reduced); break;
                case 2: Treasure(d,span,progress,reduced); break;
                case 3: Lanterns(d,span,progress,reduced); break;
            }
            d.Pop();d.Pop();d.Pop();
        }

        private static double Ease(double p)
        {
            return p<=0?0:p>=1?1:p*p*(3-2*p);
        }
        private static void Pose(DrawingContext d,double x,double y,double scale,double a)
        {
            double u=scale*Math.Cos(a),v=scale*Math.Sin(a);
            d.PushTransform(new MatrixTransform(u,v,-v,u,x,y));
        }
        private static void Place(DrawingContext d,DrawingGroup image,double x,double y,double sx,double sy)
        {
            OceanTheme.At(d,x,y,sx,sy);d.DrawDrawing(image);d.Pop();
        }
        private static void Shape(DrawingContext d,Brush fill,uint edge,double thickness,string path)
        {
            d.DrawGeometry(fill,OceanTheme.P(edge,thickness),Geometry.Parse(path));
        }
        private static void Dot(DrawingContext d,Brush fill,double x,double y,double size)
        {
            d.DrawEllipse(fill,null,new Point(x,y),size,size);
        }
        private static Brush ColorBrush(uint rgba)
        {
            var b=OceanTheme.B(rgba);b.Freeze();return b;
        }
        private static Pen Stroke(uint color,double width)
        {
            var p=OceanTheme.P(color,width);p.Freeze();return p;
        }
        private static readonly Brush White=ColorBrush(0xfffee7),Cyan=ColorBrush(0x9cffff),
            Gold=ColorBrush(0xffcf53),Amber=ColorBrush(0xff893f);
        private static readonly Pen Rim=Stroke(0xa1bcf6ff,1.1);
        private static readonly DrawingGroup Gleam=OceanTheme.Make(delegate(DrawingContext d)
        {
            OceanTheme.Glow(d,0,0,12,12,0x9dffe4a4);
            OceanTheme.Spark(d,0,0,7,0xffffe9);
        });
        // Separate takeoff and impact sprays, each with ballistic droplets.
        private static void Spray(DrawingContext d,double x,double age,double force,bool reduced)
        {
            if(age<=0 || age>=1) return;
            d.PushOpacity(1-Ease(age));
            d.DrawEllipse(null,Rim,new Point(x,-8),force*(4+44*age),1+3*age);
            for(int i=0;i<(reduced?6:15);i++)
            {
                double u=age*(1+.05*(i%8));
                if(u>=1)continue;
                double z=4*u*(1-u);
                double y=-6-force*(11+((17*i)%29))*z*(reduced?.5:1);
                double vx=force*(8+((i*57)%37))*(i%2==0?1:-1);
                d.DrawEllipse(i%2==0?White:Cyan,null,new Point(x+vx*u,y),1.5*(1-u),2.9*(1-u));
            }
            d.Pop();
        }

        private static readonly DrawingGroup Fish=OceanTheme.Make(delegate(DrawingContext d)
        {
            // Forked tail and silver blue flanks.
            OceanTheme.Glow(d,0,0,35,21,0x7630dfff);
            Shape(d,OceanTheme.V(0x67fff9,0x0077ac,0x6dfaff),0x96ffff,.65,
                "M-9,1 C-17,-3 -19,-9 -26,-9 L-21,1 L-26,10 Q-19,9 -10,4Z");
            Shape(d,OceanTheme.V(0x99ffff,0x0879b0,0x1a4873),0x90f5ff,.55,
                "M-8,-3 Q-13,-13 -22,-16 Q-8,-19 7,-4Z");
            Shape(d,OceanTheme.V(0x18d6df,0x046faf,0x35add8,0xe6fff5),0xbfffff,.8,
                "M-18,1 Q-1,-13 15,-5 Q20,-3 23,0 Q16,7 6,7 Q-4,7 -18,3Z");
            OceanTheme.Fill(d,OceanTheme.V(0x79fff4,0xf4fff1),
                "M-15,3 Q1,5 20,1 Q17,6 9,7 Q0,9 -15,3Z");
            Shape(d,null,0xb3fafa,.75,"M16,-4 Q12,-2 15,3 M-9,-1 Q-2,-3 5,-3");
            for(int i=0;i<7;i++) Dot(d,Cyan,-8+i*2.3,-3+Math.Cos(i*.7),.52);
            Dot(d,White,17,-1,1.9);Dot(d,OceanTheme.B(0x042345),17.45,-1,1.4);
            Dot(d,White,17.68,-1.44,.51);
        });
        private static readonly DrawingGroup Wing=OceanTheme.Make(delegate(DrawingContext d)
        {
            Shape(d,OceanTheme.Grad(.93,0xffdb77,0xff9755,0xca953e,0x13779c),0xffebe0,.75,
                "M0,0 C-6,-8 -18,-13 -35,-15 Q-27,-3 -23,-3 L-25,-1 Q-13,2 0,0Z");
            Shape(d,null,0xa4ffffeb,.74,"M-3,-1 L-32,-13 M-4,0 L-26,-6 M-4,0 L-20,-2");
        });
        private static void FlyingFish(DrawingContext d,double span,double p,bool reduced)
        {
            int count=reduced?4:7;
            double reach=span-78;
            for(int i=0;i<count;i++)
            {
                // Stagger a shoal over three successive crests.
                double delay=i*(reduced?.152:.082);
                double t=(p-delay)*6.4;
                if(t<0 || t>3.35) continue;
                double k=i==0?1.13:.63+.24*Math.Sin(i*2.8);
                double lift=(reduced?.68:1)*(i==0?76:39+24*Math.Abs(Math.Sin(2.1*i)));
                for(int jump=0;jump<3;jump++)
                {
                    double u=(t-jump*.96)/.83;
                    double start=39+reach*(jump+.045*Math.Cos(i*1.5))/3;
                    double dx=reach/3;
                    Spray(d,start,u*1.65,k*.83,reduced);
                    Spray(d,start+dx,(u-1)*1.42,k,reduced);
                    if(u<0||u>1) continue;
                    double peak=lift*(.93+.07*Math.Cos(jump*3.1));
                    double x=start+u*dx, y=8-4*u*(1-u)*(peak+8);
                    double a=Math.Atan2((8*u-4)*(peak+8),dx);
                    Pose(d,x,y,k,a*.83);
                    d.DrawDrawing(Fish);
                    double flutter=Math.Sin(25*u+i*.6)*.20;
                    OceanTheme.At(d,9,0,1,.72+flutter);
                    d.DrawDrawing(Wing);
                    d.Pop(); d.Pop();
                    if(!reduced && i==0 && u>.2 && u<.8)
                    {
                        double shine=Math.Sin((u-.2)*Pi/.6);
                        Place(d,Gleam,x-8,y-8,shine*.7,shine*.7);
                    }
                }
            }
        }

        private static DrawingGroup Tail(uint color,uint inner)
        {
            return OceanTheme.Make(delegate(DrawingContext d)
            {
                OceanTheme.Fill(d,OceanTheme.Grad(0,0x01e2fcff,color,inner),
                    "M-140,-3 Q-80,-5 0,-2 L0,2 Q-60,3 -140,-3Z");
                OceanTheme.Fill(d,OceanTheme.Grad(0,0x01faffff,0x60faffff,0xfffee2),
                    "M-123,-.5 L0,-1 L0,1Z");
                OceanTheme.Glow(d,0,0,18,18,color);
                OceanTheme.Glow(d,0,0,10,10,inner);
                OceanTheme.Spark(d,0,0,6.4,0xfffce5);
                Dot(d,White,0,0,2.18);
            });
        }
        private static readonly DrawingGroup GoldTail=Tail(0x6cff943c,0xffffb858),
            AquaTail=Tail(0x7240ecff,0xff62ffff);
        private static readonly Pen Thread=Stroke(0x88b8ebff,.75);
        private static void MeteorShower(DrawingContext d,double span,double p,bool reduced)
        {
            // Stars resolve into a four-point ship's compass before fading.
            double radius=Math.Min(35,span*.15);
            double center=span*.49;
            d.PushOpacity(.78*Ease(p/.43)*Ease((1-p)/.24));
            Point prev=new Point();
            for(int i=0;i<=8;i++)
            {
                double a=i*Pi*.25-.3+.25*p;
                double r=radius*(i%2==0?1:.36);
                Point q=new Point(center+Math.Sin(a)*r,-56-Math.Cos(a)*r);
                if(i>0) d.DrawLine(Thread,prev,q);
                prev=q;
                if(i<8)
                {
                    double k=i%2==0?1:.48;
                    Place(d,Gleam,q.X,q.Y,k,k);
                }
            }
            d.DrawEllipse(null,Thread,new Point(center,-56),radius*.76,radius*.76);
            Place(d,Gleam,center,-56,1.24,1.24);
            d.Pop();
            int count=reduced?7:17;
            for(int i=0;i<count;i++)
            {
                double u=(p-(i*.76/(count-1)))/(reduced?.245:.144);
                double end=22+(span-65)*RandomUnit(i*53+2);
                if(u<0 || u>1.55)continue;
                double reach=Math.Min(146,span-end-8);
                double strength=.56+.49*RandomUnit(i*60);
                if(!reduced) Spray(d,end,(u-.93)*1.65,strength*.64,false);
                if(u>1) continue;
                double x=end+reach*(1-u), y=-105+105*u;
                double a=Math.Atan2(105,-reach);
                double fade=Ease(u/.2)*Ease((1-u)/.22);
                d.PushOpacity(fade);
                Pose(d,x,y,strength,a);
                d.DrawDrawing(i%3==0?GoldTail:AquaTail);
                if(!reduced)
                {
                    for(int j=1;j<=9;j++)
                    {
                        double offset=(u*.47+j*.11)%1;
                        double wave=Math.Sin(i*10+j*17)*offset*9;
                        Dot(d,j%3==0?White:Cyan,-74*offset,wave,1.3*(1-offset));
                    }
                }
                d.Pop();d.Pop();
            }
        }


        private static readonly DrawingGroup Trunk=OceanTheme.Make(delegate(DrawingContext d)
        {
            var trim=OceanTheme.V(0xfff4aa,0xffad36,0xb05718,0xffc353);
            var varnish=OceanTheme.V(0xc8572f,0x9a3124,0x652226);
            Shape(d,varnish,0x361d2f,1.4,"M-33,-25 L33,-25 L30,0 L-30,0Z");
            Shape(d,null,0x8f371222,1,"M-32,-17 H32 M-31,-9 H31");
            Shape(d,null,0x69ffbe52,.6,"M-31,-16 H30 M-30,-8 H30");
            Shape(d,trim,0xf4ba47,.62,
                "M-35,-28 H35 V-23 H-35Z M-30,-5 H30 V0 H-30Z M-28,-24 H-22 L-20,-4 H-26Z M28,-24 H22 L20,-4 H26Z");
            for(int j=-1;j<=1;j+=2)
            {
                Dot(d,White,24.5*j,-20,1.05); Dot(d,Gold,23*j,-8,1.05);
            }
            Shape(d,trim,0x69212b,.9,"M-8,-27 H8 L7,-16 L0,-12 L-7,-16Z");
            Shape(d,OceanTheme.V(0x64fff4,0x0885b2),0xeffffd,.8,"M0,-26 L5,-22 L0,-16 L-5,-22Z");
        });
        private static readonly DrawingGroup Lid=OceanTheme.Make(delegate(DrawingContext d)
        {
            Shape(d,OceanTheme.V(0xef9050,0xa8412d,0x7e2232),0x532033,1.4,
                "M-34,0 V-5 Q-34,-20 -20,-20 H20 Q34,-20 34,-5 V0Z");
            Shape(d,null,0x613147,1,"M-32,-8 H32 M-30,-14 H30");
            Shape(d,OceanTheme.V(0xffef99,0xffb134,0xf39b24),0xffcc56,.9,
                "M-34,-3 H34 V0 H-34Z M-27,-3 Q-27,-17 -20,-20 H-14 Q-20,-17 -20,-3Z M27,-3 Q27,-17 20,-20 H14 Q20,-17 20,-3Z");
            Shape(d,null,0xffd48a,.9,"M-33,-5 Q-33,-19 -20,-19 H20 Q33,-19 33,-5");
        });
        private static readonly DrawingGroup Bounty=OceanTheme.Make(delegate(DrawingContext d)
        {
            OceanTheme.Glow(d,0,0,74,55,0xc7ffa126);
            for(int i=0;i<17;i++)
            {
                double x=-28+i*3.5;
                double y=-Math.Sin(i*Pi/16)*5-1.5;
                d.DrawEllipse(OceanTheme.V(0xfffcaf,0xffae28),OceanTheme.P(0xb65b18,.8),new Point(x,y),4,3);
            }
            for(int j=-1;j<=1;j++)
            {
                OceanTheme.At(d,j*13,-3-Math.Abs(j)*1.2,.77,.77);
                Shape(d,OceanTheme.V(0xffffff,j==0?0xea509bu:0x01b8e5u),0xffffeb,.8,
                    "M-8,-5 L-4,-10 H4 L8,-5 L0,2Z");
                Shape(d,null,0xb4fffaf1,.72,"M-8,-5 H8 M-3,-10 L0,1 L4,-10");
                d.Pop();
            }
            OceanTheme.Glow(d,0,-7,58,17,0xa9ffec6d);
        });
        private static readonly DrawingGroup Coin=OceanTheme.Make(delegate(DrawingContext d)
        {
            OceanTheme.Glow(d,0,0,11,11,0x77ffc454);
            d.DrawEllipse(OceanTheme.V(0xffef72,0xff9b20),OceanTheme.P(0xffffbc,.85),new Point(),5.4,5.4);
            d.DrawEllipse(null,OceanTheme.P(0xb6781f,.68),new Point(),4,4);
            OceanTheme.Spark(d,0,0,3.17,0xffffcd);
        });
        private static void Treasure(DrawingContext d,double span,double p,bool reduced)
        {
            double sway=Math.Min(115,span*.16)*(reduced?.34:1);
            double x=span*.5+(p-.5)*sway;
            double rise=Ease(p/.22)*Ease((1-p)/.19);
            double y=39-43*rise+2.4*Math.Sin(10*Pi*p);
            double open=Ease((p-.24)/.105)*Ease((.83-p)/.12);
            Spray(d,x-32,(p-.07)*8,1.18,reduced);
            Spray(d,x+32,(p-.08)*8,.93,reduced);
            Spray(d,x,(p-.855)*8,1.17,reduced);
            Pose(d,x,y,1.09,(reduced?.034:.09)*Math.Sin(9*Pi*p));
            Place(d,Lid,0,-27-open*11,1,1-.24*open);
            if(open>0)
            {
                d.PushOpacity(open);
                d.DrawRectangle(Amber,null,new Rect(-33,-27-11*open,66,12*open));
                Place(d,Bounty,0,-27,1,open);
                d.Pop();
            }
            d.DrawDrawing(Trunk);
            d.Pop();
            if(open>0)
            {
                int n=reduced?6:21;
                for(int i=0;i<n;i++)
                {
                    double u=(p-.303-.237*i/(n-1))/.25;
                    if(u<=0||u>=1)continue;
                    double sign=i%2==0?1:-1;
                    double height=28+30*RandomUnit(40*i);
                    double length=Math.Min(span*.39,155)*(.28+.72*RandomUnit(7*i));
                    double cx=x+sign*u*length;
                    double cy=y-34-4*u*(1-u)*height+33*u*u;
                    double size=(.68+.39*RandomUnit(i*6))*Ease(u/.09)*Ease((1-u)/.14);
                    Pose(d,cx,cy,size,sign*(.3+1.12*u));
                    Place(d,Coin,0,0,.18+.82*Math.Abs(Math.Cos(9*u+i)),1);
                    d.Pop();
                    if(!reduced && i%2==0)
                        Place(d,Gleam,cx-6*sign,cy-3,.7*size,.7*size);
                }
                for(int i=-1;i<=1;i++)
                {
                    double shine=open*(.9+.25*Math.Cos(i*5+24*p));
                    Place(d,Gleam,x+i*18,y-43-Math.Sin(i*4+p*27)*4,shine,shine);
                }
            }
        }


        private static readonly DrawingGroup Lantern=OceanTheme.Make(delegate(DrawingContext d)
        {
            OceanTheme.Glow(d,0,2,35,35,0x79ff9c37);
            Shape(d,OceanTheme.V(0xe94e4a,0xff9141,0xffdc66,0xfff2ac),0xffcc87,.9,
                "M-7,13 Q-17,-3 -11,-13 Q-9,-17 0,-17 Q9,-17 11,-13 Q17,-3 7,13Z");
            Shape(d,null,0x9fe86940,.79,"M-6,-16 Q-11,-6 -3,13 M5,-16 Q10,-6 3,13 M0,-16 V13");
            Shape(d,null,0xafffefa4,.9,"M-11,-12 Q0,-9 11,-12 M-12,-9 Q0,-6 12,-9");
            d.DrawEllipse(OceanTheme.B(0xe67039),OceanTheme.P(0xffdb7d,.8),new Point(0,13),7,1.92);
            OceanTheme.Glow(d,0,8,14,14,0xdeffeb84);
            Shape(d,OceanTheme.B(0xffffe5),0xffac29,.32,"M0,12 Q-6,10 1,2 Q5,11 0,12Z");
            OceanTheme.Spark(d,-4,-4,4.1,0xffffc9);
            Shape(d,null,0xffba76,.8,"M-6,14 Q-7,16 -6,18 M6,14 Q7,16 6,18");
        });
        private static void Lanterns(DrawingContext d,double span,double p,bool reduced)
        {
            int count=Math.Max(3,Math.Min(reduced?6:12,(int)(span/54)));
            for(int i=0;i<count;i++)
            {
                double step=(i*.61803399+.51)%1;
                double u=(p-.392*i/(count-1))/.6;
                if(u<=0||u>=1)continue;
                double size=.61+.51*RandomUnit(i+78);
                double wind=(reduced?6:15)*Math.Sin(i+u*4);
                double x=25+step*(span-50)+wind;
                double y=16-107*u-7*Math.Sin(2*Pi*u+i*.6);
                d.PushOpacity(Ease(u/.16)*Ease((1-u)/.24));
                Pose(d,x,y,size,.13*Math.Cos(4*u+i));
                d.DrawDrawing(Lantern);
                for(int j=0;j<(reduced?1:5);j++)
                {
                    double seed=j*.19+i*.21;
                    double life=(2.6*u+seed)%1;
                    double drift=(7+6*life)*Math.Sin(seed*46+life*2.6);
                    Dot(d,j%2==1?Amber:Gold,drift,14+30*life,1.58*(1-life));
                }
                d.Pop();d.Pop();
            }
        }
    }
}
