using System;
using System.Windows;
using System.Windows.Media;

namespace GlassDesk
{
    // FrameClock is owned by the visible glass window. Coalesce invalidations
    // without drifting at nonintegral refresh rates or catching up after sleep.
    internal sealed class OceanPacer
    {
        internal double Seconds { get; private set; }
        private double _due;
        internal bool Advance(double now, bool principal)
        {
            if (RenderPerformance.AllowStaticGlassOnly || RenderPerformance.IsPausedForLock ||
                OceanStageWindow.IsAnyActive || now + .0005 < _due && now >= Seconds) return false;
            double fps = RenderPerformance.AllowAmbientParticles ? (principal ? 30 : 20) : (principal ? 20 : 12);
            if (OceanTheme.Reduced) fps = Math.Min(12,fps);
            double step = 1 / fps;
            if (_due <= 0 || now < Seconds || now - _due > step) _due = now;
            _due += step;
            Seconds = now;
            return true;
        }
    }

    internal sealed class OceanAmbient : FrameworkElement
    {
        private readonly DrawingGroup _water;
        private readonly OceanBubbles _bubbles;
        private readonly OceanPacer _pacer = new OceanPacer();
        private readonly double _phase;
        private readonly bool _dock;
        private readonly RectangleGeometry _boundary;
        private static readonly DrawingGroup Light = OceanTheme.Make(delegate(DrawingContext d)
        {
            OceanTheme.Glow(d,0,0,99,32,0x9e6cffff);
        });

        public OceanAmbient(double w,double h,double radius,OceanSurface surface)
        {
            Width=w; Height=h;
            IsHitTestVisible=false;
            _phase=41*(int)surface;
            _dock=surface==OceanSurface.Dock;
            _water=OceanTheme.Water(w,h,radius,surface);
            _boundary=new RectangleGeometry(new Rect(0,0,w,h),radius,radius);
            _boundary.Freeze();
            _bubbles=new OceanBubbles(w,h,surface);
        }
        protected override void OnRender(DrawingContext d)
        {
            Draw(d,_pacer.Seconds,OceanTheme.Reduced);
        }
        internal void Draw(DrawingContext d,double seconds,bool reduced)
        {
            d.DrawDrawing(_water);
            d.PushClip(_boundary);
            double t=seconds*(reduced?.43:1);
            for (int i=0;i<(_dock?5:2);i++)
            {
                double p=t*.71+_phase*.23+2.7*i;
                double cx=Width*((i+.5)/(_dock?5:2)) + Math.Sin(p)*52;
                OceanTheme.At(d,cx,1,.83+.25*Math.Sin(p),.81+.2*Math.Cos(p));
                d.PushOpacity(.47+.19*Math.Sin(p)); d.DrawDrawing(Light); d.Pop(); d.Pop();
            }
            int groups=_dock ? (int)Math.Min(4,Math.Max(1,Width/420)) : 2;
            for (int i=0;i<groups;i++)
            {
                double offset=(Width+128)*(.45+i/(double)groups);
                double x=Width+9-((t*(19+4*i)+offset+_phase)%(Width+128));
                double y=Height*((i%2==0?.29:.76)+.105*Math.Sin(t*.8+2.8*i+_phase));
                double size=.74+.18*Math.Cos(t*.47+i);
                OceanTheme.At(d,x,y,size*(1+.06*Math.Sin(5*t+i)),size);
                d.PushOpacity(_dock?.39:.22); d.DrawDrawing(OceanTheme.Shoal); d.Pop(); d.Pop();
            }
            _bubbles.Draw(d,seconds,reduced);
            d.Pop();
        }
        internal void Tick(double dt,double elapsed)
        {
            if(_pacer.Advance(elapsed,_dock)) InvalidateVisual();
        }
    }

    // Local origin is the upper-left corner of the glass surface. Only the
    // strip above it is redrawn. Its siblings own all input and launch logic.
    internal sealed class OceanSkyline : FrameworkElement
    {
        internal const double Top=148;
        private readonly OceanPacer _pacer=new OceanPacer();
        private readonly double _width,_inset,_scale;
        private readonly bool _panel;
        private readonly OceanSurface _surface;
        private readonly TranslateTransform _origin=new TranslateTransform(0,Top);
        private readonly OceanWaves _waves;
        private static readonly Random Seeds = new Random();
        private readonly OceanEvents _events;
        private double _lastEventTick = -1, _activeSeconds;
        internal bool ShowEvents { get; set; }
        private static readonly DrawingGroup SplashLight=OceanTheme.Make(delegate(DrawingContext d)
        {
            OceanTheme.Glow(d,88,55,115,55,0x5945ebff);
        });
        private static readonly DrawingGroup Sparkle=OceanTheme.Make(delegate(DrawingContext d)
        {
            OceanTheme.Glow(d,0,0,9,9,0xb484f9ff);
            OceanTheme.Spark(d,0,0,6,0xfffff4);
        });

        internal OceanSkyline(double width,double height,double radius,double scale,bool panel,OceanSurface surface)
        {
            _width=Width=width; Height=Top+5;
            _scale=Math.Max(0,scale);
            _inset=Math.Max(0,Math.Min(Math.Min(height,width)/2,radius));
            _panel=panel; _surface=surface;
            _waves=new OceanWaves(_width,_inset,_scale,panel);
            if (!panel && _scale>.19)
            {
                int seed;
                lock(Seeds) seed=Seeds.Next();
                _events=new OceanEvents(_width,_scale,seed);
                ShowEvents=true;
            }
            _origin.Freeze();
            IsHitTestVisible=false;
            ClipToBounds=false;
        }

        internal void Tick(double seconds)
        {
            if(!_pacer.Advance(seconds,!_panel)) return;
            var settings=FestivalEngine.EffectiveSettings;
            bool enabled=settings==null || !settings.OceanEventsOff;
            if(_events!=null && _lastEventTick>=0 && enabled && !OceanStageWindow.IsAnyActive)
            {
                double delta=seconds-_lastEventTick;
                if(delta>0 && delta<.5) _activeSeconds+=delta;
            }
            _lastEventTick=seconds;
            if(!enabled) _activeSeconds=0;
            InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc)
        {
            dc.PushTransform(_origin);
            Draw(dc,_pacer.Seconds,OceanTheme.Reduced);
            dc.Pop();
        }
        internal void Draw(DrawingContext d,double seconds,bool reduced)
        {
            double t=seconds*(reduced?.44:1), sc=_scale;
            if (_panel) PanelOrnament(d,t);
            else if (sc>.19)
            {
                OceanTheme.At(d,18*sc,-97*sc,sc,sc);
                d.DrawDrawing(SplashLight);
                OceanShip.Draw(d,seconds,reduced);
                d.Pop();
                if(_width>=465*sc)
                {
                    OceanTheme.At(d,_width-181*sc,-95*sc,sc,sc);
                    OceanBeacon.Draw(d,t,reduced);
                    d.Pop();
                }
            }
            if(ShowEvents && _events!=null)
            {
                var settings=FestivalEngine.EffectiveSettings;
                if(settings==null || !settings.OceanEventsOff)
                    _events.Draw(d,_lastEventTick<0 ? seconds : _activeSeconds,reduced);
            }
            _waves.Draw(d,t,reduced);
        }


        private void PanelOrnament(DrawingContext d,double t)
        {
            double size=Math.Min(36,34*_scale);
            if(size<7) return;
            double x=_width-_inset-size*.55;
            double p=t*1.9+1.73*(int)_surface;
            bool jelly=_surface==OceanSurface.Music, ray=_surface==OceanSurface.Quota;
            if(_surface==OceanSurface.Files)
            {
                OceanTheme.At(d,x-size*.79,0,size/54,size/54);
                d.DrawDrawing(OceanTheme.Art.Coral);d.Pop();
            }
            DrawingImage shape=_surface==OceanSurface.Clock ? OceanTheme.Art.Moon :
                jelly ? OceanTheme.Art.Medusa : ray ? OceanTheme.Art.Manta : OceanTheme.Art.Pearl;
            double sweep=ray?-.6*size*(1+Math.Sin(p*.7)) : size*.083*Math.Cos(p*.75);
            double bob=Math.Sin(p)*(jelly?.112:ray?.091:.053);
            double width=size*(jelly?1+.093*Math.Sin(p*2):1);
            double height=size*(ray?.84+.18*Math.Cos(p*2):jelly?.94-.1*Math.Sin(p*2):1);
            double y=-size*(.56+bob);
            d.PushTransform(new RotateTransform((ray?14:6)*Math.Cos(p),x+sweep,y));
            d.DrawImage(shape,new Rect(x+sweep-width*.5,y-height*.5,width,height));
            d.Pop();
            double s=.56+.31*Math.Sin(p*1.4);
            OceanTheme.At(d,x+sweep-size*.63,y-1,s,s);d.DrawDrawing(Sparkle);d.Pop();
        }
    }

    internal static class OceanBeacon
    {
        // Two concentric beams rotate around the lantern. The projected length,
        // angle and brightness change continuously as the lens turns toward us.
        private static readonly DrawingGroup Fan=OceanTheme.Make(delegate(DrawingContext d)
        {
            OceanTheme.Fill(d,OceanTheme.Grad(0,0x01fff6d3,0x42fff2b7,0x9affdfa4,0xecfff8dc),
                "M-220,-28 Q-230,-3 -220,27 L0,2 L0,-2Z");
            OceanTheme.Fill(d,OceanTheme.Grad(0,0x01ffe7b1,0x4bfff3be,0xebfffed9),
                "M-216,-7 L-216,5 L1,1 L1,-1Z");
        });
        private static readonly DrawingGroup Flare=OceanTheme.Make(delegate(DrawingContext d)
        {
            OceanTheme.Glow(d,0,0,45,44,0xc5ffcd70);
            OceanTheme.Glow(d,0,0,17,17,0xeafffece);
            OceanTheme.Glow(d,0,0,72,3,0xd9fff5ba);
            OceanTheme.Spark(d,0,0,12,0xffffff);
        });
        private static readonly Pen Feather=OceanTheme.P(0xffffed,1.6);
        private static readonly Brush Haze=OceanTheme.B(0xe4fff6cb);
        static OceanBeacon() { Feather.Freeze(); Haze.Freeze(); }

        internal static void Draw(DrawingContext d,double time,bool reduced)
        {
            d.DrawDrawing(OceanTheme.Art.Tower);
            double a=2*Math.PI*time/6.8;
            double lens=Math.Sin(a), lateral=Math.Cos(a);
            double shine=Math.Pow(.5+.5*lens,8)*(reduced?.44:1);
            double side=lateral<0?.56:1;
            double focus=.17+.83*Math.Abs(lateral);
            double axis=12+28*lens;
            // The attenuated far end stays within the desktop window padding.
            double reach=lateral*side;
            d.PushTransform(new MatrixTransform(reach,-axis/220,0,.45+.45*focus,102,32));
            d.PushOpacity((.18+.78*focus)*(.79+.21*lens));
            d.DrawDrawing(Fan); d.Pop(); d.Pop();
            OceanTheme.At(d,102,32,.55+shine,.59+.66*shine);
            d.PushOpacity(.58+.42*shine);d.DrawDrawing(Flare);d.Pop();d.Pop();
            for(int j=0;j<9;j++)
            {
                double pos=.12+.82*((j*.31+time*.19)%1);
                double y=32+pos*(axis+12*Math.Sin(j*11.8+time*2));
                double r=.35+.54*Math.Abs(lateral)*Math.Abs(Math.Sin(j+time*1.7));
                d.DrawEllipse(Haze,null,new Point(102-208*reach*pos,y),r,r);
            }
            // Small flock climbing and gliding above the rocks.
            for(int i=0;i<3;i++)
            {
                double f=time*.55+.51*i;
                double x=-24+24*i+29*Math.Cos(f);
                double y=19+8*Math.Sin(f*2.2)+i%2*8;
                double wing=4.6*Math.Sin(6.5*time+i*.9)-2;
                double span=6.2+1.3*i;
                d.DrawLine(Feather,new Point(x-span,y+wing),new Point(x-3,y-1));
                d.DrawLine(Feather,new Point(x-3,y-1),new Point(x,y+1));
                d.DrawLine(Feather,new Point(x,y+1),new Point(x+3,y-1.5));
                d.DrawLine(Feather,new Point(x+3,y-1.5),new Point(x+span,y+wing-1));
            }
        }
    }


    // Sample a superposition of travelling swells in two depth bands. Peaks
    // advance horizontally, with short capillary ripples breaking into foam.
    internal sealed class OceanWaves
    {
        private static readonly Brush Far=OceanTheme.V(0xc38bfbff,0xbc2086b4,0xd30f417d);
        private static readonly Brush Near=OceanTheme.V(0xf0d2fffe,0xc323c9d7,0x95056790);
        private static readonly Pen Edge=OceanTheme.P(0xdaa4fcff,.92);
        private static readonly Pen Foam=OceanTheme.P(0xfffffff4,1.55);
        private static readonly Brush Droplet=OceanTheme.B(0xe5ddffff);
        private static readonly DrawingGroup Glint=OceanTheme.Make(delegate(DrawingContext d)
        {
            OceanTheme.Glow(d,0,0,10,5,0xaa92f9ff);
            OceanTheme.Spark(d,0,0,5.4,0xffffff);
        });
        private readonly double _x,_span,_height,_step;
        private readonly int _count;
        private readonly bool _panel;
        static OceanWaves()
        {
            Far.Freeze();Near.Freeze();Edge.Freeze();Foam.Freeze();Droplet.Freeze();
        }
        internal OceanWaves(double w,double inset,double scale,bool panel)
        {
            _panel=panel;
            _x=inset; _span=Math.Max(0,w-2*inset);
            _height=panel?Math.Min(5,scale*6):Math.Min(19,scale*16);
            _count=(int)Math.Max(2,Math.Min(600,Math.Ceiling(_span/4.5)));
            _step=_span/_count;
        }
        private double HeightAt(double x,double time,bool far)
        {
            double loc=x-_x;
            double fade=Math.Min(1,Math.Min(loc,_span-loc)/18);
            double a=loc*(far?.024:.039)+time*(far?1.42:-2.34);
            double b=loc*.063-time*1.36;
            double y=.46+.22*Math.Sin(a)+.13*Math.Sin(b)+.055*Math.Cos(a*2.1+b);
            y+=.067*Math.Sin(2*a-.82)+.041*Math.Cos(.143*loc-4.33*time);
            return -_height*fade*y*(far?1.1:.82);
        }
        internal void Draw(DrawingContext d,double time,bool reduced)
        {
            if(_height<.38 || _span<2) return;
            if(_panel) time*=.73;
            for(int band=0;band<2;band++)
            {
                bool far=band==0;
                var path=new StreamGeometry();
                using(var c=path.Open())
                {
                    c.BeginFigure(new Point(_x,0),true,true);
                    for(int i=1;i<=_count;i++)
                    {
                        double x=_x+i*_step;
                        double y=HeightAt(x,time,far);
                        c.LineTo(new Point(x,y),true,true);
                    }
                    c.LineTo(new Point(_x+_span,2),false,false);
                    c.LineTo(new Point(_x,2),false,false);
                }
                path.Freeze();
                d.DrawGeometry(far?Far:Near,Edge,path);
            }
            // Surface glints travel with the near swell instead of blinking in place.
            for(int i=0;i<(_panel?2:Math.Ceiling(_span/79));i++)
            {
                double t=(time*(.38+.03*(i%4))+i*.779)%1;
                double x=_x+(i*79+time*51+Math.Sin(i*2.7)*12+_span)%_span;
                double life=Math.Sin(Math.PI*t);
                double l=life*life*Math.Min(Math.Min(x-_x,_span+_x-x),4+7*(i%3));
                if(l<.55) continue;
                double y=HeightAt(x,time,false);
                d.DrawLine(Foam,new Point(x-l,HeightAt(x-l,time,false)+.36),new Point(x+l,HeightAt(x+l,time,false)+.36));
                if(_panel || reduced || i%3!=0) continue;
                double radius=.95*life;
                d.DrawEllipse(Droplet,null,new Point(x,y-9*life),radius,radius);
                d.DrawEllipse(Droplet,null,new Point(x+5,y-4*life),radius*.62,radius*.62);
                double size=life*life*life;
                OceanTheme.At(d,x,y,size,size);d.DrawDrawing(Glint);d.Pop();
            }
        }
    }
}

namespace GlassDesk
{
    // The settings preview uses the same drawing code and frame service as the dock.
    internal sealed class OceanBanner : FrameworkElement
    {
        private readonly OceanSkyline _sky = new OceanSkyline(620,48,0,.92,false,OceanSurface.Dock);
        private readonly OceanAmbient _sea = new OceanAmbient(620,35,0,OceanSurface.Dock);
        private readonly OceanPacer _pacer = new OceanPacer();
        private readonly RectangleGeometry _corners = new RectangleGeometry(new Rect(0,0,620,132),16,16);
        private readonly TranslateTransform _surface = new TranslateTransform(0,99);
        internal OceanBanner()
        {
            Width=620;Height=132;IsHitTestVisible=false;
            _sky.ShowEvents=false;
            _corners.Freeze(); _surface.Freeze();
            Loaded+=delegate { RenderPerformance.SettingsChanged+=Sync; Sync(); };
            IsVisibleChanged+=delegate { Sync(); };
            Unloaded+=delegate { RenderPerformance.SettingsChanged-=Sync; FrameClock.Release(this); };
        }
        private void Sync()
        {
            if (IsLoaded && IsVisible && !RenderPerformance.AllowStaticGlassOnly && !RenderPerformance.IsPausedForLock)
                FrameClock.Request(this,Advance);
            else FrameClock.Release(this);
        }
        private void Advance(object sender,EventArgs args)
        {
            if (_pacer.Advance(RenderPerformance.NowSeconds,false)) InvalidateVisual();
        }
        internal void Draw(DrawingContext dc,double seconds,bool reduced)
        {
            dc.PushClip(_corners); dc.DrawDrawing(OceanTheme.Night);
            dc.PushTransform(_surface);
            _sky.Draw(dc,seconds,reduced);
            _sea.Draw(dc,seconds,reduced);
            dc.Pop();dc.Pop();
        }
        protected override void OnRender(DrawingContext dc)
        {
            Draw(dc,_pacer.Seconds,OceanTheme.Reduced);
        }
    }
}
