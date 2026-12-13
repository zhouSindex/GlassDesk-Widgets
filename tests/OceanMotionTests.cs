using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GlassDesk;

namespace GlassDeskTests
{
    internal static class OceanMotionTests
    {
        private static void Check(bool ok,string message)
        {
            if(!ok) throw new InvalidOperationException(message);
        }
        internal static byte[] Pixels(Visual v,int width,int height)
        {
            var pixels=new byte[width*height*4];
            var b=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            b.Render(v);
            b.CopyPixels(pixels,width*4,0);
            return pixels;
        }
        private static byte[] Scene(int width,int height,Action<DrawingContext> paint)
        {
            var v=new DrawingVisual();
            using(var dc=v.RenderOpen()) paint(dc);
            return Pixels(v,width,height);
        }
        internal static int Delta(byte[] a,byte[] b,int stride,int x,int y,int w,int h)
        {
            int n=0;
            for(int j=y;j<y+h;j++)
            for(int i=(j*stride+x)*4,end=i+4*w;i<end;i+=4)
                if(Math.Abs(a[i]-b[i])+Math.Abs(a[i+1]-b[i+1])+Math.Abs(a[i+2]-b[i+2])>36)n++;
            return n;
        }

        internal static void Skyline()
        {
            var sky=new OceanSkyline(1534,70,25,1.31,false,OceanSurface.Dock);
            sky.Measure(new Size(1534,153)); sky.Arrange(new Rect(0,0,1534,153));
            sky.Tick(.2); sky.UpdateLayout();
            var a=Pixels(sky,1534,153);
            sky.Tick(1.44); sky.UpdateLayout();
            var b=Pixels(sky,1534,153);
            int ship=Delta(a,b,1534,10,3,305,96);
            int wave=Delta(a,b,1534,419,118,615,30);
            int light=Delta(a,b,1534,1188,18,211,85);
            Console.WriteLine("Motion pixels ship={0} wave={1} beacon={2}",ship,wave,light);
            Check(ship>1000 && wave>400 && light>500,"idle rendering froze part of skyline");
            var jets=Scene(1534,70,delegate(DrawingContext d){new OceanBubbles(1534,70,OceanSurface.Dock).Draw(d,.11,false);});
            var up=Scene(1534,70,delegate(DrawingContext d){new OceanBubbles(1534,70,OceanSurface.Dock).Draw(d,.98,false);});
            int bubbles=Delta(jets,up,1534,0,0,1534,70);
            Console.WriteLine("Underwater bubble-only pixels changed={0}",bubbles);
            Check(bubbles>160,"no independent bubble travel");
        }

        internal static void Timeline()
        {
            // The pennant, sails and spray all have their own motion.
            Func<double,byte[]> ship=delegate(double t){
                return Scene(246,129,delegate(DrawingContext d){
                    d.PushTransform(new TranslateTransform(16,16)); OceanShip.Draw(d,t,false); d.Pop();
                });
            };
            var initial=ship(0);
            var peak=ship(1);
            Check(Delta(initial,peak,246,66,9,51,15)>45,"main pennant");
            Check(Delta(initial,peak,246,47,25,120,51)>500,"sails");
            Check(Delta(initial,peak,246,204,87,26,25)>35,"bow spray");
            Check(Delta(initial,ship(0),246,0,0,246,129)==0,"ship unstable time sampling");
            for(int j=0;j<12;j++)
            {
                var frame=ship(j*.48);
                for(int i=0;i<frame.Length;i+=4)
                    if(frame[i+3]>0)
                        Check(i/4%246>=16 && i/4%246<230 && i/4/246>=9 && i/4/246<113,"ship extends outside skyline");
            }
            Func<double,byte[]> tower=delegate(double t){
                return Scene(416,130,delegate(DrawingContext d){
                    d.PushTransform(new TranslateTransform(139,23)); OceanBeacon.Draw(d,t,false);d.Pop();
                });
            };
            var left=tower(0);
            var right=tower(3.4);
            Check(Delta(left,right,416,28,26,139,72)>350 && Delta(left,right,416,275,20,97,80)>350,"lens not sweeping both sides");
        }

        internal static void HeroProjection()
        {
            // No scene effects here. Only the ship contributes to the bounds,
            // sail fabric, flags and moving silhouette in these five views.
            Func<double,double,byte[]> render=delegate(double t,double view){
                return Scene(460,350,delegate(DrawingContext d){
                    d.PushTransform(new MatrixTransform(2,0,0,2,214,280));
                    OceanShip.DrawHero(d,t,view,false);
                    d.Pop();
                });
            };
            byte[] previous=null;
            int previousWidth=460;
            for(int j=0;j<=4;j++)
            {
                double angle=j*.25;
                var frame=render(.61,angle);
                int left=460,right=0,top=350,silk=0,azure=0;
                for(int i=0;i<frame.Length;i+=4)
                {
                    if(frame[i+3]<180)continue;
                    int x=i/4%460, y=i/4/460;
                    left=Math.Min(left,x); right=Math.Max(right,x); top=Math.Min(top,y);
                    if(y<47 && frame[i]>85 && frame[i+1]>68 && frame[i]>frame[i+2]+47) azure++;
                    if(y<209 && frame[i+2]>131 && frame[i+1]>191 && frame[i]>202) silk++;
                }
                int width=right-left+1;
                Check(top>=1 && top<48 && left>0 && right<459,"cropped hero ship");
                Check(width<previousWidth-12 && width>65,"projection did not narrow toward the stern");
                Check(azure>60 && silk>2500,"missing flag or canvas in view "+angle+" ("+azure+", "+silk+")");
                if(j==0)Check(width>360,"broadside width");
                if(j==4)Check(width<145,"stern width");
                if(previous!=null)Check(Delta(previous,frame,460,0,0,460,350)>3000,"orbit stalled");
                Check(Delta(frame,render(1.07,angle),460,0,0,460,350)>400,"sails froze during orbit");
                Check(Delta(frame,render(.61,angle),460,0,0,460,350)==0,"hero unstable time sampling");
                previous=frame;previousWidth=width;
            }
        }

        internal static void Widgets()
        {
            foreach(OceanSurface surface in Enum.GetValues(typeof(OceanSurface)))
            {
                var sky=new OceanSkyline(356,158,18,1.1,surface!=OceanSurface.Dock,surface);
                var sea=new OceanAmbient(356,158,18,surface);
                foreach(bool quiet in new[]{false,true})
                {
                    Func<double,byte[]> render=delegate(double t){
                        return Scene(356,306,delegate(DrawingContext d){
                            d.PushTransform(new TranslateTransform(0,148));
                            sky.Draw(d,t,quiet);
                            sea.Draw(d,t,quiet);d.Pop();
                        });
                    };
                    var start=render(0);var next=render(1.25);
                    Check(Delta(start,next,356,0,150,356,150)>100,surface+" underwater layer");
                    Check(Delta(start,next,356,0,3,356,136)>30,surface+" crown");
                    Check(Delta(start,render(0),356,0,0,356,306)==0,surface+" unstable time sampling");
                }
            }
        }

        internal static void Pacing()
        {
            try
            {
                var mode=new PerformanceSettings {Preset="ultra",TargetFps=0,PauseOnLockScreen=true,BatteryAutoLowPower=true};
                RenderPerformance.ApplySettings(mode);
                var clock=new OceanPacer();
                int n=0;
                for(int i=0;i<240;i++) if(clock.Advance(1+i/240.0,true))n++;
                Check(n>=29 && n<=31,"unbounded frame rate");
                RenderPerformance.SetSessionLocked(true);
                Check(!clock.Advance(2.4,true),"active while locked");
                RenderPerformance.SetSessionLocked(false);
                RenderPerformance.SetRuntimePowerState(true);
                Check(!clock.Advance(3,true),"low power animation");
                RenderPerformance.SetRuntimePowerState(false);
                Check(clock.Advance(600,true) && !clock.Advance(600.001,true),"resume storm");
            }
            finally
            {
                RenderPerformance.SetSessionLocked(false);
                RenderPerformance.SetRuntimePowerState(false);
                RenderPerformance.ApplySettings(null);
            }
        }
    }
}
