using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GlassDesk
{
    // A single spectral band: linear light adds before mapping to azure, ice,
    // then the white-hot core. Separate near and far lobes retain fine linework.
    internal sealed class OceanRadiance
    {
        private const int Pad=124;
        private const int Down=4;
        private int nx,ny;
        private double scale;
        private float[] energy,soft,pass,wide,temp;
        private int[] pixels;
        private WriteableBitmap tex;
        private static readonly int[] Palette=BuildCurve();
        private static int[] BuildCurve()
        {
            var table=new int[4096];
            for(int i=0;i<table.Length;i++)
            {
                double u=i/216.0;
                double a=1-Math.Exp(-u*.87);
                int alpha=(int)(251*a);
                int r=(int)(alpha*(.058+.924*(1-Math.Exp(-u*u*.039))));
                int g=(int)(alpha*(.55+.445*(1-Math.Exp(-u*.57))));
                table[i]=unchecked((alpha<<24)|(r<<16)|(g<<8)|alpha);
            }
            return table;
        }
        internal void Reset(double width)
        {
            scale=Math.Min(.242,586/(width+2*Pad));
            int dx=4*(int)Math.Ceiling((width+2*Pad)*scale/4);
            int dy=4*(int)Math.Ceiling((900+2*Pad)*scale/4);
            if(nx==dx && ny==dy){Array.Clear(energy,0,energy.Length);return;}
            nx=dx;ny=dy;
            energy=new float[nx*ny];soft=new float[nx*ny];pass=new float[nx*ny];
            pixels=new int[nx*ny];
            tex=new WriteableBitmap(nx,ny,96,96,PixelFormats.Pbgra32,null);
            wide=new float[nx*ny/16];temp=new float[nx*ny/16];
        }
        internal void Dot(double x,double y,double power)
        {
            double px=(x+Pad)*scale,py=(y+Pad)*scale;
            int i=(int)px,j=(int)py;
            if(i<0 || i>=nx-1 || j<0 || j>=ny-1 || px<0 || py<0 || power<=0)return;
            int n=j*nx+i;
            double u=px-i,v=py-j;
            energy[n]+=(float)(power*(1-u)*(1-v));
            energy[n+1]+=(float)(power*u*(1-v));
            energy[n+nx]+=(float)(power*(1-u)*v);
            energy[n+nx+1]+=(float)(power*u*v);
        }
        internal void Beam(double x,double y,double xx,double yy,double power)
        {
            if(power<=0 || Math.Min(x,xx)>nx/scale || Math.Max(x,xx)<-Pad ||
               Math.Min(y,yy)>900+Pad || Math.Max(y,yy)<-Pad)return;
            double dx=xx-x,dy=yy-y;
            double span=Math.Sqrt(dx*dx+dy*dy)*scale;
            int samples=(int)Math.Min(950,span+1);
            power*=span/samples;
            for(int j=0;j<samples;j++)
            {
                double q=(j+.5)/samples;
                Dot(x+dx*q,y+dy*q,power);
            }
        }
        // A summed moving window per row and column keeps cost independent of radius.
        private static void Blur(float[] src,float[] aux,float[] dst,int w,int h,int r)
        {
            float k=1f/(2*r+1);
            for(int y=0;y<h;y++)
            {
                int j=y*w;
                float acc=0;
                for(int i=0;i<r;i++)acc+=src[j+i];
                for(int i=0;i<w;i++)
                {
                    if(i+r<w)acc+=src[j+i+r];
                    if(i>r)acc-=src[j+i-r-1];
                    aux[j+i]=acc*k;
                }
            }
            for(int i=0;i<w;i++)
            {
                float acc=0;
                for(int y=0;y<r;y++)acc+=aux[i+y*w];
                for(int y=0,j=i;y<h;y++,j+=w)
                {
                    if(y+r<h)acc+=aux[j+r*w];
                    if(y>r)acc-=aux[j-(r+1)*w];
                    dst[j]=acc*k;
                }
            }
        }

        internal void Attenuate(double amount)
        {
            float gain=(float)(1-amount);
            for(int i=0;i<energy.Length;i++)energy[i]*=gain;
        }
        internal void Composite(DrawingContext d,double exposure)
        {
            if(exposure<.003)return;
            Blur(energy,pass,soft,nx,ny,1);
            Blur(soft,pass,soft,nx,ny,2);
            int sw=nx/Down,sh=ny/Down;
            Array.Clear(wide,0,wide.Length);
            for(int j=0,n=0;j<ny;j++)
            {
                int t=(j>>2)*sw;
                for(int i=0;i<nx;i++,n++)wide[t+(i>>2)]+=soft[n]*.0625f;
            }
            Blur(wide,temp,wide,sw,sh,2);
            Blur(wide,temp,wide,sw,sh,3);
            float gain=(float)exposure*216;
            for(int j=0,n=0;j<ny;j++)
            {
                int t=(j>>2)*sw,tt=j<ny-4?t+sw:t;
                float v=(j&3)*.25f;
                for(int i=0;i<nx;i++,n++)
                {
                    int a=i>>2,b=i<nx-4?a+1:a;
                    float u=(i&3)*.25f;
                    float lo=wide[t+a]+(wide[t+b]-wide[t+a])*u;
                    float hi=wide[tt+a]+(wide[tt+b]-wide[tt+a])*u;
                    float halo=lo+(hi-lo)*v;
                    int ix=(int)(gain*(energy[n]*.073f+soft[n]*.72f+halo*1.52f));
                    pixels[n]=ix<=0?0:Palette[ix>4095?4095:ix];
                }
            }
            tex.WritePixels(new Int32Rect(0,0,nx,ny),pixels,4*nx,0);
            d.DrawImage(tex,new Rect(-Pad-.5/scale,-Pad-.5/scale,nx/scale,ny/scale));
        }
    }
}
