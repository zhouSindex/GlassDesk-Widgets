using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GlassDesk
{
    // A small, periodic directional spectrum. Every surface sample is evaluated
    // in sea coordinates, so wavelets spread and accelerate toward the lens.
    internal sealed class OceanTide
    {
        private const int N = 512;
        private const int Mask = N - 1;
        private struct State
        {
            public float X, Z, H;
        }
        private State[] field;
        private readonly int[] colour=new int[2048];
        private int[] pixels;
        private WriteableBitmap frame;
        private int iw;
        private const int Height = 558;
        private const double Margin=261;

        private void Prepare()
        {
            field = new State[N*N];
            // Integer frequencies wrap seamlessly. The quarter-period offset
            // integrates the slopes to recover the elevation used for foam.
            float[] sin=new float[N];
            for(int j=0;j<N;++j) sin[j]=(float)Math.Sin(j*Math.PI*2/N);
            int[] kx={ 1,-2,3,0,-5,2, 4,-3,7,-6,1,-2, 12,6,-10,-1,-7,5, 4,-12,17,-3,11,-14, 16,8,-28,-11,2,21, -9,-26,12,4,-14,32 };
            int[] kz={ 5,6,7,9,11,13, 9,13,18,14,15,17, 21,23,27,26,22,31, 33,38,36,41,44,50, 49,51,53,61,58,68, 72,76,86,84,102,97 };
            Parallel.For(0,N,delegate(int y)
            {
                for(int i=0;i<kx.Length;i++)
                {
                    int dx=kx[i];
                    int v=y*kz[i]+i*i*131+i*73;
                    float weight=0.38f/(1+.043f*kz[i]), norm=weight*dx*3.14f/kz[i];
                    float height=weight*9.2f/kz[i];
                    for(int x=y*N,end=x+N;x<end;x++,v+=dx)
                    {
                        float slope=sin[v&Mask];
                        field[x].X+=slope*norm;
                        field[x].Z+=slope*weight;
                        field[x].H+=sin[(v+128)&Mask]*height;
                    }
                }
            });
            // Single exposure curve from deep indigo through cyan to moon white.
            int[] tones={0x030a16,0x06182c,0x0c324e,0x125371,0x218aab,0x5ed5ec,0xbbf1fc,0xe8f6ff};
            int[] stops={0,55,129,206,338,539,780,1240};
            int k=1;
            for(int i=0;i<colour.Length;i++)
            {
                if(i>stops[k] && k<stops.Length-1)k++;
                float w=Math.Min(1,(i-stops[k-1])/(float)(stops[k]-stops[k-1]));
                int value=unchecked((int)0xff000000);
                for(int b=0;b<24;b+=8)
                    value|=((int)(((tones[k-1]>>b)&255)*(1-w)+((tones[k]>>b)&255)*w+.5f))<<b;
                colour[i]=value;
            }
        }

        private static double Ease(double x)
        {
            x=x<0?0:x>1?1:x;
            return x*x*(3-2*x);
        }

        internal void Draw(DrawingContext d,double w,double t,double horizon,double lightX,
            double brightness,double approach,double storm,bool reduced)
        {
            if(field==null) Prepare();
            double width=w+2*Margin;
            const double waterHeight=844;
            int ww=(int)Math.Min(1260,Math.Ceiling(width*.48));
            if(ww!=iw)
            {
                iw=ww;
                pixels=new int[iw*Height];
                frame=new WriteableBitmap(iw,Height,96,96,PixelFormats.Pbgra32,null);
            }
            float dx=(float)(width/iw);
            float dy=(float)(waterHeight/Height);
            float energy=(float)(storm*(reduced?.4:1));
            float gain=(float)brightness;
            // Integrate travel from absolute film time so a skipped frame never
            // changes the location of a wave. Ease out as the ship returns home.
            float motion=(float)((reduced?.4:1)*(8*t+296*Ease((t-1.4)/10)));
            float drift=(float)((11*Math.Sin(t*.51)+18*approach)*(reduced?.4:1));
            float shimmer=reduced?.54f:1;
            float skew=.016f+energy*.063f;
            float surge=1+energy*.72f;
            float left=(float)(-Margin+dx*.5);
            float mid=(float)(w*.5);
            float source=(float)lightX;
            // Keep the sample spacing fixed as the horizon moves. The last row
            // is a filter guard, clipped before any stale pixels can be seen.
            int rows=Math.Min(Height, Math.Max(1, (int)Math.Ceiling((1164-horizon)/dy)));
            Parallel.For(0,rows,delegate(int iy)
            {
                float y=(iy+.5f)*dy;
                float inv=1/(y+61);
                float uStep=103*inv;
                float v=55200*inv+motion;
                float fade=1/(1+.0048f*y);
                float near=1-fade;
                float invWidth=1/(85+y*.45f+energy*82);
                float u=left-mid;
                int off=iy*iw;
                float detail=.11f+.36f*near+.12f*energy;
                float light=fade*gain;
                float haze=1/(1+.015f*y);
                float ripples=(.32f+.68f*(1-haze))*shimmer;
                float baseLight=14+fade*31+haze*haze*149;
                float sky=95+378*haze*haze;
                float crest=(207+energy*181)*ripples;
                for(int x=0;x<iw;x++,u+=dx)
                {
                    // Project the pixel to the water and bilinearly sample swell.
                    // Adding a multiple of N keeps the integer cast a floor.
                    float tx=u*uStep+drift;
                    int a=(int)(tx+32768);
                    float ax=(tx+32768)-a;
                    float z=v+tx*(skew+.000033f*tx);
                    int b=(int)z;
                    float az=z-b;
                    int start=(b&Mask)*N;
                    int end=((b+1)&Mask)*N;
                    State p=field[start+(a&Mask)], q=field[start+((a+1)&Mask)];
                    State r=field[end+(a&Mask)],s=field[end+((a+1)&Mask)];
                    float wa=(1-ax)*(1-az),wb=ax*(1-az),wc=(1-ax)*az,wd=ax*az;
                    float sx=p.X*wa+q.X*wb+r.X*wc+s.X*wd;
                    float sz=p.Z*wa+q.Z*wb+r.Z*wc+s.Z*wd;
                    float ht=p.H*wa+q.H*wb+r.H*wc+s.H*wd;

                    // Wind ripples drift across the swell, refracted by its slope.
                    float tx2=32768-2.71f*tx+sx*2.1f;
                    if(tx2<0)tx2+=65536;
                    float tz2=2.91f*z+30-motion*.62f+ht*3.6f*surge;
                    a=(int)tx2; b=(int)tz2;
                    ax=tx2-a; az=tz2-b;
                    start=(b&Mask)*N;
                    end=((b+1)&Mask)*N;
                    p=field[start+(a&Mask)]; q=field[start+((a+1)&Mask)];
                    r=field[end+(a&Mask)]; s=field[end+((a+1)&Mask)];
                    wa=(1-ax)*(1-az); wb=ax*(1-az); wc=(1-ax)*az; wd=ax*az;
                    float fine=p.Z*wa+q.Z*wb+r.Z*wc+s.Z*wd;
                    sx+=(p.X*wa+q.X*wb+r.X*wc+s.X*wd)*detail;
                    sz+=fine*detail;

                    // A soft sky reflection lies beneath the broken lunar path.
                    float offset=(u+mid-source)*invWidth;
                    float glint=offset+.59f*sx;
                    float hot=1-glint*glint*.74f;
                    hot=hot<0?0:hot*hot;
                    float wide=1-.076f*offset*offset;
                    wide=wide<0?0:wide*wide;
                    float dz=sz*.93f-near*.81f;
                    float lobe=1-dz*dz*6.2f;
                    lobe=lobe<0?0:lobe*lobe;
                    float rim=1-(sz-.51f)*(sz-.51f)*.93f;
                    rim=rim<0?0:rim*rim;
                    float foam=ht+fine*.47f+sz*.15f-1.15f+energy*.53f;
                    if(foam<0)foam=0;
                    float diffuse=baseLight+ht*15+rim*(58+energy*73);
                    float silver=wide*(sky+rim*129)+hot*(110+lobe*(1090+hot*720)*ripples);
                    int index=(int)(diffuse+light*silver+foam*foam*crest);
                    pixels[off+x]=colour[index<0?0:index>2047?2047:index];
                }
            });
            frame.WritePixels(new Int32Rect(0,0,iw,rows),pixels,iw*4,0);
            d.PushClip(new RectangleGeometry(new Rect(-Margin,horizon-1,width,(rows-1)*dy)));
            d.DrawImage(frame,new Rect(-Margin,horizon-1,width,waterHeight));
            d.Pop();
        }
    }
}
