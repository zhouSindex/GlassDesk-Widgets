using System;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Windows;
using System.Windows.Media;
using GlassDesk;

namespace GlassDeskTests
{
    internal static class OceanVoyageTests
    {
        private static void Check(bool ok,string message)
        {
            if(!ok) throw new InvalidOperationException(message);
        }

        private static int Tick(OceanEvents events,DrawingVisual v,double seconds)
        {
            using(var d=v.RenderOpen()) events.Draw(d,seconds,false);
            return events.CurrentKind;
        }
        internal static void Encounters()
        {
            var v=new DrawingVisual();
            double[] lengths={6.4,7.2,7.6,8.4};
            Check(OceanEvents.Count==lengths.Length,"missing encounter");
            foreach(int seed in new[]{0,-87,731,int.MaxValue})
            {
                var events=new OceanEvents(990,1,seed);
                int previous=-1,state=-1,mask=0,count=0;
                double start=0,finish=0;
                for(int frame=0;frame<=1460;frame++)
                {
                    double now=frame*.5;
                    int kind=Tick(events,v,now);
                    if(state==kind) continue;
                    if(kind>=0)
                    {
                        Check(kind<lengths.Length && state==-1 && kind!=previous,"overlap or repeated encounter");
                        if(previous<0) Check(now>=5 && now<=10,"first encounter");
                        else Check(now-finish>=35 && now-finish<=70,"rest between encounters");
                        mask|=1<<kind;
                        if(++count%OceanEvents.Count==0)
                        {
                            Check(mask==(1<<OceanEvents.Count)-1,"incomplete shuffle");
                            mask=0;
                        }
                        previous=kind;
                        start=now;
                    }
                    else
                    {
                        finish=now;
                        Check(Math.Abs(finish-start-lengths[previous])<=.5,"encounter duration");
                    }
                    state=kind;
                }
                Check(count>=12,"encounters stopped");
                // A skipped frame, repaint or resume cannot advance the shuffle.
                double seek=start+2;
                int replay=Tick(events,v,seek);
                double p=events.CurrentProgress;
                Tick(events,v,seek+24*3600);
                Check(replay==previous && Tick(events,v,seek)==replay && p==events.CurrentProgress,"seek changed encounter");
                Check(Tick(new OceanEvents(990,1,seed),v,seek)==replay,"unstable seed");
                Check(Tick(events,v,double.NaN)==-1 && Tick(events,v,-1)==-1,"invalid event time");
                Check(Tick(new OceanEvents(200,1,seed),v,seek)==-1,"ship crowded off the dock");
            }

            foreach(bool reduced in new[]{false,true})
            {
                var frames=new byte[OceanEvents.Count][];
                for(int kind=0;kind<OceanEvents.Count;kind++)
                {
                    var pixels=frames[kind]=Sample(960,1,kind,.5,reduced);
                    var other=Sample(960,1,kind,.31,reduced);
                    Check(OceanMotionTests.Delta(pixels,other,960,0,0,960,160)>80,"static encounter "+kind);
                    for(int i=0;i<kind;i++)
                        Check(OceanMotionTests.Delta(pixels,frames[i],960,0,0,960,160)>120,"identical scenes");
                    Check(Visible(pixels,960,1)>180,"invisible encounter "+kind);
                    Check(Visible(Sample(410,1,kind,.5,reduced),410,1)>60,"narrow encounter "+kind);
                    Check(Visible(Sample(1240,1.6,kind,.5,reduced),1240,1.6)>180,"large encounter "+kind);
                }
            }
            using(var d=v.RenderOpen())
            {
                foreach(double p in new[]{-.2,0,1,1.2,double.NaN})
                    OceanEvents.DrawSample(d,960,1,0,p,false);
                OceanEvents.DrawSample(d,960,1,-1,.5,false);
                OceanEvents.DrawSample(d,960,1,OceanEvents.Count,.5,false);
                OceanEvents.DrawSample(d,0,1,2,.5,false);
                OceanEvents.DrawSample(d,double.PositiveInfinity,1,2,.5,false);
                OceanEvents.DrawSample(d,960,double.NaN,2,.5,false);
                OceanEvents.DrawSample(d,960,0,2,.5,false);
            }
            Check(v.Drawing==null || v.Drawing.Bounds.IsEmpty,"unexpected out-of-range drawing");
        }
        private static byte[] Sample(int width,double scale,int kind,double progress,bool reduced)
        {
            var v=new DrawingVisual();
            using(var d=v.RenderOpen())
            {
                d.PushTransform(new TranslateTransform(0,150));
                OceanEvents.DrawSample(d,width,scale,kind,progress,reduced);
                d.Pop();
            }
            return OceanMotionTests.Pixels(v,width,160);
        }
        private static int Visible(byte[] pixels,int width,double scale)
        {
            int count=0;
            int left=(int)(240*scale),right=width-(width>=465*scale?(int)(180*scale):0);
            int top=(int)(150-Math.Min(140,106*scale));
            for(int i=3;i<pixels.Length;i+=4)
            {
                if(pixels[i]<=16)continue;
                int x=i/4%width,y=i/4/width;
                Check(y>=top && y<150 && x>=left && x<right,"encounter escaped its lane");
                count++;
            }
            return count;
        }

        private static byte[] Shot(OceanStageArt art,int w,int h,double t,bool quiet)
        {
            var visual=new DrawingVisual();
            using(var dc=visual.RenderOpen()) art.Paint(dc,w,h,t,quiet);
            var frame=OceanMotionTests.Pixels(visual,w,h);
            int colored=0;
            for(int i=0;i<frame.Length;i+=4)
            {
                if(frame[i+3]<248) throw new Exception("uncovered pixel at "+t);
                if(frame[i]+frame[i+1]+frame[i+2]>175) colored++;
            }
            Check(colored>frame.Length/160,"empty stage at "+t);
            return frame;
        }
        internal static void Timeline()
        {
            var movie=new OceanStageArt();
            Check(OceanStageWindow.Duration==16,"film length changed");
            foreach(bool quiet in new[]{true,false})
            foreach(var size in new[]{new Size(112,196),new Size(320,180),new Size(420,151)})
            {
                int w=(int)size.Width,h=(int)size.Height;
                var first=Shot(movie,w,h,.42,quiet);
                byte[] last=first;
                foreach(double time in new[]{3.84,5.63,7.79,9.22,10.55,11.77,13.4,15.9})
                {
                    var next=Shot(movie,w,h,time,quiet);
                    Check(OceanMotionTests.Delta(last,next,w,0,0,w,h)>w*h/7,"static shot at "+time);
                    last=next;
                }
                Check(OceanMotionTests.Delta(first,Shot(movie,w,h,.42,quiet),w,0,0,w,h)==0,"seek changed first shot");
            }
            foreach(double time in new[]{5.78,8.44,10.70,11.27,11.45,11.74,12.84})
            {
                var a=Shot(movie,320,180,time-.00001,false);
                var b=Shot(movie,320,180,time+.00001,false);
                Check(OceanMotionTests.Delta(a,b,320,0,0,320,180)<320*180/24,"unmasked cut at "+time);
            }
            // Jump to the occluded camera switch from different parts of the film.
            Shot(movie,320,180,10.01,false);
            var crossing=Shot(movie,320,180,11.31,false);
            var direct=Shot(new OceanStageArt(),320,180,11.31,false);
            Check(OceanMotionTests.Delta(crossing,direct,320,0,0,320,180)==0,"portal depends on the preceding frame");
            var burst=Shot(movie,320,180,10.83,false);
            var softer=Shot(movie,320,180,10.83,true);
            long fullEnergy=0,quietEnergy=0;
            for(int j=0;j<burst.Length;j+=4)
            {
                fullEnergy+=burst[j]+burst[j+1]+burst[j+2];
                quietEnergy+=softer[j]+softer[j+1]+softer[j+2];
            }
            Check(quietEnergy*100<fullEnergy*89,"reduced flash left full thunder energy");
            var storm=Shot(movie,320,180,7.34,false);
            var calm=Shot(movie,320,180,7.34,true);
            Check(OceanMotionTests.Delta(storm,calm,320,0,0,320,180)>8000,"quiet mode ineffective");
            Check(!OceanStageWindow.IsAnyActive,"offscreen renderer opened a window");
        }

        internal static void ActiveTime()
        {
            var prior=FestivalEngine.PreviewSettings;
            var config=FestivalSettings.CreateDefault();
            try
            {
                config.Mode="ocean"; config.Enabled=true; config.EasterEggsEnabled=false;
                FestivalEngine.PreviewSettings=config;
                var sky=new OceanSkyline(1320,70,22,1.1,false,OceanSurface.Dock);
                var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
                var events=(OceanEvents)typeof(OceanSkyline).GetField("_events",flags).GetValue(sky);
                var clock=typeof(OceanSkyline).GetField("_activeSeconds",flags);
                var visual=new DrawingVisual();
                Action paint=delegate {
                    using(var dc=visual.RenderOpen())
                    {
                        dc.PushTransform(new TranslateTransform(0,140));
                        sky.Draw(dc,10.3,false);
                        dc.Pop();
                    }
                };
                sky.Tick(.1);
                for(int i=1;i<=107;i++) sky.Tick(.1+i*.1);
                paint();
                Check(events.CurrentKind>=0,"live event did not start");
                double progress=events.CurrentProgress;
                sky.Tick(603);
                paint();
                Check(events.CurrentProgress==progress,"suspended time counted");
                var ongoing=OceanMotionTests.Pixels(visual,1320,170);
                config.OceanEventsOff=true;
                sky.Tick(603.3);
                paint();
                var stopped=OceanMotionTests.Pixels(visual,1320,170);
                Check(OceanMotionTests.Delta(ongoing,stopped,1320,260,0,860,140)>0,"opt-out still drew encounter");
                Check((double)clock.GetValue(sky)==0,"opt out did not stop the clock");
                config.OceanEventsOff=false;
                sky.Tick(603.5);
                paint();
                Check(events.CurrentKind==-1,"resumed mid-event");
            }
            finally { FestivalEngine.PreviewSettings=prior; }
        }

        internal static void Settings()
        {
            var serializer=new DataContractJsonSerializer(typeof(FestivalSettings));
            var config=FestivalSettings.CreateDefault();
            Check(!config.OceanEventsOff,"off by default");
            using(var legacy=new MemoryStream(Encoding.UTF8.GetBytes("{\"Enabled\":true,\"Mode\":\"ocean\"}")))
                config=(FestivalSettings)serializer.ReadObject(legacy);
            Check(!config.OceanEventsOff && config.EasterEggsEnabled,"legacy settings lost events");
            var draft=config.Clone();
            Check(config.ContentEquals(draft),"initial draft differs");
            draft.OceanEventsOff=true;
            Check(!config.OceanEventsOff && !draft.ContentEquals(config) && !config.ContentEquals(draft),"draft change ignored");
            var copy=draft.Clone();
            Check(copy.OceanEventsOff && copy.ContentEquals(draft),"clone lost opt-out");
            using(var json=new MemoryStream())
            {
                serializer.WriteObject(json,copy);
                json.Position=0;
                var saved=(FestivalSettings)serializer.ReadObject(json);
                Check(saved.OceanEventsOff && saved.ContentEquals(draft),"roundtrip lost opt-out");
                saved.OceanEventsOff=false;
                Check(saved.ContentEquals(config),"unrelated theme options changed");
            }
        }
    }
}
