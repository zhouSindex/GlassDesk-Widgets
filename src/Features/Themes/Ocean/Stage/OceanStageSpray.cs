using System;
using System.Windows.Media;

namespace GlassDesk
{
    internal sealed partial class OceanStageArt
    {
        // Tiny glints and spray are grouped by tint, rather than issuing a separate
        // retained-mode command for each one. Flush at a change of local axes.
        private readonly StreamGeometry[] shapes = new StreamGeometry[32];
        private readonly StreamGeometryContext[] paths = new StreamGeometryContext[32];
        private bool batching;
        private void BeginSpray() { batching=true; }
        private void EndSpray()
        {
            batching=false;
            for(int i=0;i<paths.Length;i++)
            {
                if(paths[i]==null) continue;
                paths[i].Close(); paths[i]=null;
                var g=shapes[i];
                g.Freeze(); shapes[i]=null;
                int rgb=i<8?0x49eef9:i<16?0xdeffff:i<24?0xffd57f:0x85cffe;
                c.DrawGeometry(B(rgb,((i&7)+1)/8.0),null,g);
            }
        }

        private StreamGeometryContext Particles(Brush b)
        {
            Color color=((SolidColorBrush)b).Color;
            int k=((color.A+16)>>5)-1;
            if(k<0)return null;
            if(color.B<191) k+=16;
            else if(color.R>180) k+=8;
            else if(color.G<220) k+=24;
            if(paths[k]!=null) return paths[k];
            var geometry=new StreamGeometry { FillRule=FillRule.Nonzero };
            shapes[k]=geometry;
            return paths[k]=geometry.Open();
        }
        private void SprayDot(Brush b,double x,double y,double rx,double ry)
        {
            var path=Particles(b); if(path==null)return;
            path.BeginFigure(P(x-rx,y),true,true);
            path.LineTo(P(x-rx*.55,y-ry),true,false);
            path.LineTo(P(x+rx*.55,y-ry),true,false);
            path.LineTo(P(x+rx,y),true,false);
            path.LineTo(P(x+rx*.55,y+ry),true,false);
            path.LineTo(P(x-rx*.55,y+ry),true,false);
        }
        private void SprayTrail(Brush b,double width,double x1,double y1,double x2,double y2)
        {
            double dx=x2-x1,dy=y2-y1;
            double l=Math.Sqrt(dx*dx+dy*dy);
            if(l<.001)return;
            var path=Particles(b); if(path==null)return;
            double scale=width/(2*l);
            double nx=dy*scale,ny=-dx*scale;
            path.BeginFigure(P(x1+nx,y1+ny),true,true);
            path.LineTo(P(x2+nx,y2+ny),true,false);
            path.LineTo(P(x2-nx,y2-ny),true,false);
            path.LineTo(P(x1-nx,y1-ny),true,false);
        }
    }
}
