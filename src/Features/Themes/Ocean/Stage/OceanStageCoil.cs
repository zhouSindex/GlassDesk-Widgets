using System;
using System.Windows;
using System.Windows.Media;

namespace GlassDesk
{
    internal sealed partial class OceanStageArt
    {
        private const int Knots=132;
        private readonly Point[] spine=new Point[Knots+1];
        private readonly Vector[] normal=new Vector[Knots+1];
        private OceanDragonHead dragon;
        private double pearlX,pearlY;

        private static Point Arc(Point a,Point b,Point c,Point d,double u)
        {
            double v=1-u;
            return P(a.X*v*v*v+3*u*v*(b.X*v+c.X*u)+d.X*u*u*u,
                     a.Y*v*v*v+3*u*v*(b.Y*v+c.Y*u)+d.Y*u*u*u);
        }

        private void Serpent()
        {
            double rise=E(5.69,6.91),turn=E(6.63,8.49);
            double snap=E(10.59,10.86);
            double roar=.23+.46*Beat(6.51,.48)+.21*turn+.41*E(8.84,9.94)-.24*dim+.16*snap;
            double angle=-66+48*rise+34*turn-15*close-8*dim+7*snap+4*S(4.4*t);
            double a=angle*Tau/360;
            double scale=k*(.51+.46*rise+.65*turn+1.63*close+.21*snap);
            double x=w*(.496-.139*rise+.245*turn-.337*close+.032*snap+.016*S(t*3.1));
            double y=Mix(gateY+185,243,rise)+37*turn+61*close+26*C(4.23*t)-12*dim
                +73*E(7.25,8.0)*E(9.52,8.73)*Math.Min(1,k);
            double mouth=183+39*E(8.06,10.02);
            pearlX=x+scale*(mouth*C(a)-51*S(a));
            pearlY=y+scale*(mouth*S(a)+51*C(a));

            double open=E(6.18,7.80);
            double left=w*(.28-.117*turn-.365*close+.026*C(4*t));
            double right=w*(.57+.29*open+.38*close+.039*S(3*t));
            Point neck=P(x,y);
            Point bend=P(left,Mix(gateY+151,423+24*C(3.11*t)+105*close,open));
            Point loop=P(right,Mix(gateY+178,483+61*S(t*3.67)+538*close,open));
            Point back=P(gateX+109*k+close*w*.66,gateY+188);
            double reach=Math.Min((x-left)*.53,168*scale);
            Point handle=P(x-reach*C(a),y-reach*S(a));
            double height=(1-open)*63+open*217;
            double handleY=Math.Max(bend.Y-236,Math.Min(bend.Y-75,handle.Y-66));
            int i;
            for(i=0;i<=Knots;i++)
            {
                Point p;
                if(i<40)
                    p=Arc(neck,handle,P(left,handleY),bend,i/40.0);
                else if(i<91)
                    p=Arc(bend,P(left,bend.Y+height*1.15),P(right,loop.Y+height*.71),loop,(i-40)/51.0);
                else
                    p=Arc(loop,P(right,loop.Y-height*.95),P(back.X-177*k,gateY-219*open+310*close),back,(i-91)/41.0);
                p.Y+=S(i*.111-t*5.30)*17*Ease(0,25,i)*Ease(Knots,101,i)*open;
                spine[i]=p;
            }
            for(i=0;i<=Knots;i++)
            {
                Vector dir=spine[Math.Min(i+1,Knots)]-spine[Math.Max(i-1,0)];
                double u=i/(double)Knots;
                double rad=k*(7+45*(1-u*u)+8*S(6*u))*Mix(scale/k,1,Ease(0,.42,u));
                normal[i]=new Vector(-dir.Y,dir.X)*(rad/Math.Max(.05,dir.Length));
            }
            c.PushClip(new RectangleGeometry(new Rect(-400,-450,w+800,gateY+454+67*open+327*close)));
            // The tail dissolves into the spray instead of ending at a straight clipping edge.
            c.PushOpacityMask(V("submerge",0xffffff,0xffffff,0xffffff,.60,1,1,0));
            Skin(82,132,true);
            c.Pop();
            Skin(38,83,false);
            Skin(0,39,false);
            Place(x,y,scale,scale,angle);
            if(dragon==null)dragon=new OceanDragonHead();
            dragon.Draw(c,t,Unit(roar),quiet);
            c.Pop();
            c.Pop();
            double ex=x+scale*(93*C(a)+9*S(a)),ey=y+scale*(93*S(a)-9*C(a));
            light.Dot(ex,ey,(32+38*roar)*rise*E(6.03,6.56));
            light.Beam(ex-35*scale,ey,ex+77*scale,ey-7*scale,(.4+hit*5)*rise*E(6.03,6.56));
        }

        private Point Hide(int i,double fraction) { return spine[i]+normal[i]*fraction; }
        private void Band(int start,int end,double from,double to,Brush shade)
        {
            Point p=Hide(start,from);
            var path=new Path(p.X,p.Y);
            for(int j=start+1;j<=end;j++)
            {
                p=Hide(j,from); path.L(p.X,p.Y);
            }
            for(int j=end;j>=start;j--)
            {
                p=Hide(j,to);path.L(p.X,p.Y);
            }
            c.DrawGeometry(shade,null,path.Finish());
        }

        // Extruded scales follow the local tangent. The distant loop passes behind
        // the breast, so its plates and mane are completed before the near pass.
        private void Skin(int start,int end,bool far)
        {
            double strength=(far?.45:1)*E(6.18,6.95);
            for(int j=end-3;j>=start;j-=2)
            {
                Point p=Hide(j,.77),q=Hide(j+3,.63);
                Vector run=spine[j+3]-spine[j];
                Vector sail=normal[j]*(.77+.21*S(j*.8-6*t)+.41*R(j));
                Point tip=p+sail+run*1.86;
                Point m=p+sail*.48+run*.28;
                Fill(B(0x061933),new Path(p.X,p.Y).Q(m.X,m.Y,tip.X,tip.Y).Q(q.X,q.Y-5,q.X,q.Y));
                Stroke(B(0x46defc,.8*strength),1.8,new Path(p.X,p.Y,false).Q(m.X,m.Y,tip.X,tip.Y));
                Point root=p+run*.56;
                Fill(B(0x1d83a5,.91*strength),new Path(p.X,p.Y).L(tip.X,tip.Y).L(root.X,root.Y));
                light.Beam(p.X,p.Y,tip.X,tip.Y,1.33*strength);
            }

            Band(start,end,1.04,-1.07,B(0x020d1b));
            Band(start,end,1,-.99,B(0x0d3453));
            Band(start,end,.94,-.5,B(0x0d4863));
            Band(start,end,.52,-.43,B(0x092b46));
            Band(start,end,.18,-.39,B(0x081d34));
            Band(start,end,.86,.7,B(0x17798f));
            Band(start,end,1,.96,B(0x77e9ff));
            Band(start,end,-.52,-.96,B(0x36768f));
            Band(start,end,-.54,-.79,B(0x15425c));
            Band(start,end,-.49,-.54,B(0x9bebff));
            Band(start,end,-.89,-.96,B(0x9aefff));
            for(int row=0;row<6;row+=far?2:1)
            {
                var g=new StreamGeometry();
                using(var geo=g.Open())
                {
                    for(int j=start+(row&1);j<=end-2;j+=2)
                    {
                        double dy=row==0?-.73:-.52+row*.241;
                        Point p=Hide(j,dy-(row==0?.19:.147));
                        Point q=Hide(j,dy+(row==0?.20:.147));
                        Point m=Hide(j+2,dy);
                        geo.BeginFigure(p,false,false);
                        geo.QuadraticBezierTo(m,q,true,false);
                    }
                }
                g.Freeze();
                c.DrawGeometry(null,Line(B(row>3?0x6aeaff:0x54bddc,strength*(row==0?.91:.63)),far?.7:1.28),g);
            }
            if(far)Band(start,end,1,-1,B(0x031229,.42));
            for(int j=start;j<end;j++)
            {
                Point p=Hide(j,.98),q=Hide(j+1,.98);
                double run=.5+.5*S(.19*j-7*t);
                light.Beam(p.X,p.Y,q.X,q.Y,(.82+2.18*run)*strength);
                if(j%4==2 && strength>.12)
                {
                    Point spot=Hide(j,.62);
                    Oval(B(0xc2ffff,run*strength),spot.X,spot.Y,1.95,1.95);
                }
            }
        }
    }
}
