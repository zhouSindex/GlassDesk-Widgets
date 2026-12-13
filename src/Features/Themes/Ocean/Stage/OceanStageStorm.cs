using System;
using System.Windows;
using System.Windows.Media;

namespace GlassDesk
{
    internal sealed partial class OceanStageArt
    {
        private void Bolt(double x,double y,double ex,double ey,double width,int salt,double strength)
        {
            if(strength<.025)return;
            double dx=ex-x,dy=ey-y;
            double len=Math.Sqrt(dx*dx+dy*dy);
            if(len<13 || width<.27)
            {
                Dash(B(0xe8fcff,strength),width,x,y,ex,ey);
                light.Beam(x,y,ex,ey,strength*(2+width*1.83));
                return;
            }
            double q=.45+.1*R(salt+17);
            double jitter=.38*(R(salt+6)-.5)+.061*S(17*t+salt);
            double mx=x+dx*q+dy*jitter,my=y+dy*q-dx*jitter;
            Bolt(x,y,mx,my,width,salt*3+1,strength);
            Bolt(mx,my,ex,ey,width*.93,salt*3+2,strength);
            if(len>98 && width>1 && R(salt+4)<.69)
                Bolt(mx,my,mx+dx*.43-dy*jitter*2.04,my+dy*.43+dx*jitter*2.04,width*.44,salt*3+15,strength*.66);
        }

        private void Breakers()
        {
            double power=E(5.82,6.05)*E(9.02,7.04);
            if(power<.001)return;
            double x=gateX,y=gateY;
            double surge=Beat(6.34,.61);
            Glow(x,y,426*k,140,0x16bfff,.76*power);
            for(int i=0;i<3;i++)
            {
                double spread=(t-5.85-i*.19)*626;
                if(spread<=0)continue;
                double a=power*Ease(1350,183,spread);
                c.DrawEllipse(null,Line(B(0xc8ffff,a),4),P(x,y),spread*k,spread*.18);
                Aura(x,y,spread*k,spread*.18,5*a,t);
            }
            c.PushOpacity(power);
            for(int i=0;i<(quiet?29:57);i++)
            {
                int side=i%2==0?-1:1;
                double f=Frac((t-5.82)*.97+R(520+i));
                double h=(75+386*surge)*4*f*(1-f)*R(700+i);
                double px=x+side*(84+R(127+i)*263)*k*f;
                double dx=side*(35+R(632+i)*149)*k;
                double py=y+34*S(i+t);
                var tip=new Path(px,py).Q(px+dx*.32,py-h*.87,px+dx,py-h);
                tip.Q(px+dx*.29,py-h*.71,px+dx*.53,py+5);
                Fill(V("jet",0xdefbff,0x4cdbff,0x209dde,.48,.96,.74,.04),tip);
            }
            c.Pop();
            BeginSpray();
            for(int i=0;i<(quiet?265:764);i++)
            {
                double u=Frac(t*(.58+R(i+251)*.57)+R(i+15));
                double side=2*R(823+i)-1;
                double v=(125+490*R(i+78))*(.52+.48*surge);
                double px=x+side*(67+902*u)*k,py=y-v*4*u*(1-u)+42*S(i);
                double r=(.53+R(i+11)*3.5)*(1-u*.74);
                double a=(.91-.68*u)*power;
                if(i%4==0)Dash(B(0xabffff,a),r,px,py,px-side*12*k,py+v*(1-2*u)*.05);
                else Oval(B(i%3==0?0x3fd8ff:0xe8f6ff,a),px,py,r,r*1.29);
                if(i%6==0)light.Dot(px,py,8*a);
            }
            EndSpray();
        }

        private void Thundergate(double cover)
        {
            // Tracking must finish before the hidden cut: the submerged rig is
            // skipped during the crossing, including on a direct seek into the gate.
            double release=E(10.69,11.27);
            double inrush=E(8.44,9.78);
            double fade=E(13.50,11.64);
            double x=Mix(release<1?pearlX:0,w*(.51-.125*E(11.62,12.98)),release);
            double y=Mix(release<1?pearlY:0,425-159*E(11.62,12.98),release);
            double pull=inrush*(1-release)*(.98-.73*dim);
            if(pull>.001)
            {
                double radius=(5+inrush*64+hit*69-43*dim)*k;
                double pool=Ease(horizon-74,horizon-263,y)*pull;
                Glow(x,horizon+28,291*k,58,0x1bb5ee,pool*.49);
                for(int j=0;j<34;j++)
                {
                    double u=Frac(R(j+871)+t*.62),px=x+(R(j+912)-.5)*302*k;
                    double py=horizon+6+u*u*177,rx=(3+R(j+147)*45)*k;
                    Dash(B(0x81faff,pool*(1-u)*.73),1.2+u,px-rx,py,px+rx,py);
                }
                Glow(x,y,radius*3.8,radius*3.8,0x109bff,pull*.93);
                Glow(x,y,radius*1.9,radius*1.9,0x83ffff,inrush*(1-release));
                Oval(B(0xaaf8ff,pull),x,y,radius,radius);
                Oval(B(0xfeffff,inrush*(1-release)),x,y,radius*.84,radius*.84);
                Aura(x,y,radius,radius,6*pull,t);
                light.Dot(x,y,417*pull);
                for(int i=0;i<5;i++)
                {
                    Place(x,y,1,1,72*i+t*85);
                    c.DrawEllipse(null,Line(B(0xe6ffff,pull*.8),1.6),P(0,0),radius*(1.45+.07*i),radius*.76);
                    c.Pop();
                }
                Whirl(x,y,pull);
                if(!quiet && t>9.31)
                    for(int j=0;j<4;j++)
                    {
                        double a=j*1.57+t*.93;
                        Bolt(x,y,x+246*C(a),y+184*S(a),1.64,700+j,pull*E(9.31,9.94)*(.62+.37*C(t*7+j)));
                    }
            }

            if(t<=10.59)return;
            double power=E(10.60,10.75)*E(11.68,10.93);
            double blast=power*(quiet?.42:1);
            if(power>.001)
            {
                for(int i=0;i<(quiet?2:6);i++)
                {
                    double a=-1.81+i*2.427;
                    Bolt(x+1203*C(a),y+932*S(a),x,y,i==0?9:5.2,137+i,blast*(i<2?1:.94));
                }
                Glow(x,y,w*.72,627,0x3fd8ff,blast*.8);
                Glow(x,y,216,1145,0x8eeeff,blast);
                Glow(x,y,w,105,0xc9fdff,blast);
                Oval(B(0xe8ffff,blast),x,y,w*.71,8*power);
                Veil(0x98f5ff,hit*(quiet?.04:.15));
            }
            for(int j=0;j<3;j++)
            {
                double age=t-10.70-j*.164;
                if(age<=0)continue;
                double rad=16+age*(1419-j*211);
                double a=Ease(1.42,.09,age)*fade;
                double ry=rad*(j==1?.48:.87);
                Glow(x,y,rad*1.2,ry*1.2,0x1280ff,.43*a);
                c.DrawEllipse(null,Line(B(0x3fd8ff,a*.71),29),P(x,y),rad,ry);
                c.DrawEllipse(null,Line(B(0xf4ffff,a),6),P(x,y),rad,ry);
                c.DrawEllipse(null,Line(B(0x78f8ff,a),2),P(x,y),rad*1.056,ry*1.056);
                Aura(x,y,rad,ry,12*a,t);
            }
            if(cover>.01)
            {
                Glow(x,y,w*.84,797,0x0750a9,cover);
                double size=(t-10.68);
                Formation(x,y,(.28+.83*size*size)*k,.86,.81*cover,2.67*size);
                Glow(x,y,553,512,0x10afff,cover);
                Glow(x,y,143,143,0xaffbff,cover);
            }
            Rays(x,y,fade);
            // Add a needle of white light and a second, slower curtain of crystal spray.
            double flash=E(10.68,10.83)*E(12.37,11.28)*(quiet?.45:1);
            if(flash>.001)
            {
                Glow(x,y,279,262,0xc2faff,flash);
                Glow(x,y,95,94,0xefffff,flash);
                Oval(B(0xf5ffff,flash),x,y,42*flash,42*flash);
                Aura(x,y,37*flash,37*flash,18*flash,t);
                Starfall(x,y,flash);
            }
        }

        // Geometric strips trail through a logarithmic turn into the pearl.
        private void Whirl(double x,double y,double alpha)
        {
            for(int i=0;i<(quiet?4:7);i++)
            {
                double phase=Tau*i/7+2.3*t+R(i+23);
                double px=x,py=y;
                for(int j=1;j<=39;j++)
                {
                    double f=j/39.0,r=(44+549*f*f)*k;
                    double a=phase-2.65*f;
                    double xx=x+r*C(a),yy=y+r*S(a)*(.43+.38*R(i+21));
                    double b=alpha*(1-f)*(.65+.35*C(i+f*11+8*t));
                    Dash(B(i%2==0?0xe8ffff:0x30dcff,b),1+4*f,px,py,xx,yy);
                    light.Beam(px,py,xx,yy,3.8*b);
                    px=xx;py=yy;
                }
            }
            BeginSpray();
            for(int i=0;i<(quiet?99:284);i++)
            {
                double u=Frac(R(i+420)-t*(.37+R(i)*.54)),a=R(i+7)*Tau-2*u;
                double r=66*k+644*u*u;
                double px=x+C(a)*r,py=y+S(a)*r*.7;
                double b=alpha*(1-u)*1.1;
                Oval(B(0xafffff,b),px,py,1.8,1.8);
                light.Dot(px,py,b*6.3);
            }
            EndSpray();
        }
        private void Starfall(double x,double y,double strength)
        {
            for(int i=0;i<(quiet?27:105);i++)
            {
                double q=(t-10.75-R(i)*.32)*(.61+R(192+i));
                if(q<=0 || q>=1.26)continue;
                double a=i*2.4+.29*q;
                double distance=64+q*836;
                double px=x+C(a)*distance,py=y+S(a)*distance*.77+q*q*111;
                double vx=C(a+q*4),vy=S(a+q*4);
                double r=q*(8+R(i+321)*39);
                double b=strength*(1-q*.66);
                if(px< -100 || px>w+100 || py< -100 || py>1000)continue;
                var shard=new Path(px+vx*r,py+vy*r).L(px+vy*r*.23,py-vx*r*.23)
                    .L(px-vx*r*.43,py-vy*r*.43).L(px-vy*r*.31,py+vx*r*.31);
                Fill(B(0x8bfaff,b),shard);
                Fill(B(0xf4ffff,b),new Path(px+vx*r,py+vy*r).L(px+vy*r*.23,py-vx*r*.23)
                    .L(px-vx*r*.43,py-vy*r*.43));
                light.Beam(px,py,px+vx*r,py+vy*r,3*b);
                if(i%7==0)Spark(px,py,r*.86,b,0xefffff);
            }
        }
        private void Rays(double x,double y,double alpha)
        {
            double age=t-10.7;
            if(age<0)return;
            BeginSpray();
            for(int i=0;i<(quiet?302:904);i++)
            {
                double a=Tau*R(i+514);
                double u=(age-R(i+21)*.19)*(.41+R(i+1121)*1.39);
                if(u<=0 || u>2.15)continue;
                double r=19+u*(571+128*u);
                double length=(.02+.21*R(i+1300))*r*(i%3==0?.12:1);
                double speed=1+.04*S(i*78);
                double px=x+C(a)*r*speed,py=y+S(a)*r*.84;
                double m=.82+R(i+117)*3.16*u;
                double b=alpha*Ease(2.15,.45,u)*(.45+.55*R(i+598));
                double ex=px-C(a)*length,ey=py-S(a)*length*.84;
                Dash(B(i%2==0?0xe8ffff:0x3fd8ff,b),m,px,py,ex,ey);
                if(i%7==0)Oval(B(0xffffff,b),px,py,1.4*m,1.4*m);
                light.Beam(px,py,ex,ey,(i%9==0?7:1.3)*b);
            }
            EndSpray();
        }
    }
}
