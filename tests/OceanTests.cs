using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GlassDesk;

namespace GlassDeskTests
{
    internal static class OceanTests
    {
        private static void Check(bool ok,string msg)
        {
            if (!ok) throw new Exception(msg);
        }
        internal static void Run()
        {
            var prior = FestivalEngine.PreviewSettings;
            var cfg = FestivalSettings.CreateDefault();
            try
            {
                cfg.Enabled = true;
                cfg.Mode = "ocean";
                cfg.EasterEggsEnabled = false;
                FestivalEngine.PreviewSettings = cfg;
                Check(OceanTheme.Active && !OceanTheme.CanPlay,"ocean opt out");
                cfg.EasterEggsEnabled = true;
                Check(OceanTheme.CanPlay && FestivalEngine.GetPalette("ocean").Key=="ocean","palette / playback");
                Check(OceanTheme.Scale(800,0,1)==0 && OceanTheme.Scale(1200,180,1.5)<1.4,"headroom");
                Check(OceanTheme.Emblem(false).IsFrozen && OceanTheme.Folder(true).IsFrozen && OceanTheme.Banner().IsFrozen,"cache");
                var layer=new FestivalVisualLayer();
                foreach (var size in new[] { new Size(60,40),new Size(298,166),new Size(1534,79) })
                {
                    layer.Configure("ocean",38,size.Width,size.Height,20,false);
                    Check(layer.BgCanvas.Children.Count==1 && layer.BgCanvas.Children[0] is OceanAmbient,"missing ocean layer");
                    layer.Tick(.12,2);
                    layer.Configure("none",38,size.Width,size.Height,20,false);
                    Check(layer.BgCanvas.Children.Count==0,"leaking ocean scene");
                }
                var stage=new DrawingVisual();
                foreach (double seconds in new double[] {1,4.9,8.6,11.5})
                {
                    using(var d=stage.RenderOpen()) OceanStageWindow.DrawScene(d,960,540,seconds,false);
                    Check(stage.Drawing.Bounds.Width>=950,"empty scene");
                }
                cfg.ReducedFlashMode=true;
                Check(OceanTheme.Reduced,"reduced flash");
                using(var d=stage.RenderOpen()) OceanStageWindow.DrawScene(d,290,410,9,true);
                Check(!OceanStageWindow.IsAnyActive,"offscreen renderer opened a stage");
                cfg.Enabled=false;
                Check(!OceanTheme.Active && !OceanTheme.CanPlay,"disabled scene");
                cfg.Enabled=true;
                cfg.ReducedFlashMode=false;
                string folder=Environment.GetEnvironmentVariable("GD_OCEAN_PREVIEW");
                if(!string.IsNullOrEmpty(folder)) Preview(folder);
            }
            finally { FestivalEngine.PreviewSettings=prior; }
        }

        internal static void Save(Visual view,int w,int h,string path)
        {
            var bitmap = new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
            bitmap.Render(view);
            var encoder=new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using(var output=File.Create(path)) encoder.Save(output);
        }
        private static void Preview(string folder)
        {
            var v = new DrawingVisual();
            using(var d=v.RenderOpen())
            {
                d.DrawRectangle(new LinearGradientBrush(Color.FromRgb(4,15,34),Color.FromRgb(10,64,83),90),null,new Rect(0,0,1400,980));
                d.PushTransform(new TranslateTransform(24,24));
                string[] frames={"moon","dragon","seal"};
                double[] times={1.75,8.2,14.9};
                for(int i=0;i<3;i++)
                {
                    var scene=new DrawingVisual();
                    using(var art=scene.RenderOpen()) OceanStageWindow.DrawScene(art,1600,900,times[i],false);
                    Save(scene,1600,900,Path.Combine(folder,"ocean-"+frames[i]+".png"));
                    d.PushTransform(new TranslateTransform(i*456,0));
                    d.PushClip(new RectangleGeometry(new Rect(0,0,440,247.5),15,15));
                    d.PushTransform(new ScaleTransform(.275,.275));
                    d.DrawDrawing(scene.Drawing);
                    d.Pop();d.Pop();d.Pop();
                }
                d.PushTransform(new TranslateTransform(0,414));
                d.DrawDrawing(OceanTheme.Skyline(1352,94,25,1.31,false));
                d.DrawDrawing(OceanTheme.Water(1352,94,25));
                d.Pop();
                d.PushTransform(new TranslateTransform(0,588));
                d.DrawDrawing(OceanTheme.Skyline(365,290,20,.96,true));
                d.DrawDrawing(OceanTheme.Water(365,290,20));
                d.DrawImage(OceanTheme.Emblem(false),new Rect(14,10,38,38));
                for(int i=0;i<4;i++)
                {
                    d.PushTransform(new TranslateTransform(18+i*84,80));
                    if(i==1) OceanTheme.Hover(d,76,78);
                    d.DrawImage(OceanTheme.Folder(i==1),new Rect(8,8,60,52));d.Pop();
                }
                d.Pop();
                d.DrawImage(OceanTheme.Banner(),new Rect(413,589,930,198));
                d.Pop();
            }
            Save(v,1400,980,Path.Combine(folder,"ocean-check.png"));
        }
    }
}
