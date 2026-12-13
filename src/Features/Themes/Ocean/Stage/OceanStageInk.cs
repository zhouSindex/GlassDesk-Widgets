using System;
using System.Windows;
using System.Windows.Media;

namespace GlassDesk
{
    internal sealed partial class OceanStageArt
    {
        private void Home(double mx,double my,double radius)
        {
            double appear=E(12.30,13.48);
            for(int i=0;i<5;i++)
            {
                double x=mx+radius*((t-13.82)*.46-(i%3)*.33);
                double y=my+radius*(.13*S(t*2+i)-.45+.18*i);
                double s=.54+.27*R(i+72);
                double wing=S(t*(4+i*.32)+i);
                Place(x,y,s,s,-11+7*wing);
                Fill(B(0x02132b,appear),new Path(-39,-22*wing)
                    .Q(-15,-13*wing-7,0,-2).Q(8,-9-11*wing,29,-12*wing)
                    .Q(13,-6*wing,2,5).L(-7,3).Q(-12,-7*wing,-39,-22*wing));
                c.Pop();
            }
            for(int i=0;i<83;i++)
            {
                double q=Frac(R(i+161)-t*(.085+.053*R(i)));
                double x=w*R(i+94)+28*S(t+i),y=900*q;
                double a=(1-q)*appear*(.54+.3*S(t*3+i));
                if(i%7==0)Spark(x,y,4+5*R(i),a,0xc9fbff);
                else Oval(B(0x7efaff,a),x,y,1.64,1.64);
                light.Dot(x,y,a*12);
            }
        }
        private readonly DrawingGroup[] words=new DrawingGroup[5];
        private DrawingGroup Word(int index)
        {
            if(words[index]!=null)return words[index];
            var old=c;
            var group=new DrawingGroup();
            using(c=group.Open())
            {
                if(index==4)
                {
                    c.DrawRoundedRectangle(B(0x084061,.86),Line(B(0x97f6ff),1.7),new Rect(-20,-21,40,42),4,4);
                    c.DrawRoundedRectangle(null,Line(B(0x4ee5ff),.9),new Rect(-17,-18,34,36),2,2);
                    Glyph("潮",0,0,31,B(0xaffcff));
                }
                else
                {
                    string ch="沧海龙吟"[index].ToString();
                    Glow(0,0,147,155,0x020612,.94);
                    Glow(0,0,86,89,0x020d22,.96);
                    Glyph(ch,2,4,146,B(0x06182b));
                    Glyph(ch,0,0,146,V("calligraphy",0xffffff,0xdfFaff,0x76eaff,.72));
                }
            }
            c=old;group.Freeze();words[index]=group;
            return group;
        }
        private void Title()
        {
            double tx=w*.751,scale=Math.Min(1,w/786);
            for(int i=0;i<=4;i++)
            {
                double start=12.54+.327*i;
                double a=E(start,start+.67);
                if(a<.01)continue;
                double x=tx+(i==4?-71:9*S(i*3.9))*scale;
                double y=148+(i==4?506:i*139)*scale-36*(1-a);
                double z=(1.28-.28*a)*scale*(i==2?1.17:1);
                Place(x,y,z,z,i==4?-7:-4+5*S(i*2.3));
                c.PushOpacity(a);
                c.DrawDrawing(Word(i));
                c.Pop();c.Pop();
            }
        }
    }
}
