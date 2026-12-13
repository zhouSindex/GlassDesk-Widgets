using System;
using System.IO;
using System.Threading;
using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Controls;
using GlassDesk;

class RenderTool
{
    static readonly BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
    static void Set(object instance,string field,object value){
        FieldInfo fi=instance.GetType().GetField(field,flags);
        if(fi==null)throw new Exception("Field unavailable: "+field+"; refusing to fetch a remote catalog");
        fi.SetValue(instance,value);
    }
    static void Pump(int ms){
        var f=new DispatcherFrame();
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(ms)};
        timer.Tick+=delegate{timer.Stop();f.Continue=false;}; timer.Start();
        Dispatcher.PushFrame(f);
    }
    static GlassDeskHost Demo(string lang,int scale,bool longName){
        var h=new GlassDeskHost();
        var c=GlassDeskConfig.CreateDefault();
        L.CurrentLanguage=lang;c.Language=lang;
        c.FileBox.StoragePath=Directory.CreateDirectory("box").FullName;
        c.FileBox.SidebarMode=c.FileBox.PinToDesktop=c.Dock.PinToDesktop=false;
        c.Dock.DrawerMode=c.Dock.AutoCollectAndRestoreDesktop=false;
        c.Dock.Name=longName?"项目开发工具与常用桌面应用程序快捷方式 · 团队工作区 · GlassDesk Studio 2026":lang=="zh-CN"?"主传送带":"Desktop";
        c.Festival.Enabled=true;c.Festival.Mode="ocean";
        c.GlobalTheme.SyncAll=true;c.Dock.Width=916;c.Dock.WaterReflection=true;
        c.AiQuotaWidget.Enabled=false;c.AiQuotaWidget.AutoSyncLocalCli=false;
        c.ClockWidget.Enabled=true;c.MusicWidget.Enabled=true;
        c.Typography.Body.Scale=scale;
        TextStyles.Activate(c.Typography);
        SystemItems.Set(c.Dock,SystemItems.Computer,true);SystemItems.Set(c.Dock,SystemItems.Bin,true);
        foreach(string file in new[]{"notepad.exe","calc.exe","charmap.exe","taskmgr.exe","mspaint.exe"}){
            string path=Path.Combine(Environment.SystemDirectory,file);
            if(File.Exists(path))c.Dock.Items.Add(new DockItemConfig{Path=path,Name=Path.GetFileNameWithoutExtension(file)});
        }
        FestivalEngine.ActiveSettings=c.Festival;
        h.GetType().GetProperty("Config").SetValue(h,c,null);
        return h;
    }
    static void Capture(FrameworkElement root,string name,int density){
        int w=(int)Math.Ceiling(root.ActualWidth),h=(int)Math.Ceiling(root.ActualHeight);
        var bmp=new RenderTargetBitmap(w*density,h*density,96*density,96*density,PixelFormats.Pbgra32);
        var backdrop=new DrawingVisual(); using(var dc=backdrop.RenderOpen())dc.DrawRectangle(Window.GetWindow(root).Background,null,new Rect(0,0,w,h));bmp.Render(backdrop);bmp.Render(root);
        var enc=new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using(var stream=File.Create(name+".png"))enc.Save(stream);
    }
    [STAThread]static int Main(string[] args){
        try{
            if(args.Length!=14 || Environment.GetEnvironmentVariable("GD_SETTINGS_QA")!=Directory.GetCurrentDirectory())
                throw new InvalidOperationException("Use Render.ps1 to run the isolated settings test.");
            Thread.CurrentThread.CurrentCulture=CultureInfo.InvariantCulture;
            AppDataStore.DataDirOverride=Directory.CreateDirectory("mock").FullName;
            new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var h=Demo(args[5],int.Parse(args[6]),bool.Parse(args[7]));
            if(bool.Parse(args[9])){
                h.Config.Dock.Items.Clear();h.Config.Festival.Enabled=false;
                h.Config.MusicWidget.Enabled=h.Config.ClockWidget.Enabled=false;
            }
            for(int j=1;j<int.Parse(args[10]);j++){
                var extra=DockSettings.CreateDefault();extra.Id="virtual-"+j;
                extra.Name=(args[5]=="zh-CN"?"传送带 ":"Dock ")+(j+1);
                extra.UseCustomStyle=true;extra.PinToDesktop=false;extra.AutoCollectAndRestoreDesktop=false;
                h.Config.Docks.Add(extra);
            }
            foreach(var d in h.Config.Docks)h.DockWins.Add(new ConveyorWindow(h,d));
            var w=new SettingsWindow(h,SettingsWindow.TabSystem,h.Config.Dock.Id);
            try{
                Set(w,"_storeCatalogFetched",true);
                w.SetPaletteModeForTesting(args[1]=="dark");
                w.Width=int.Parse(args[2]);w.Height=int.Parse(args[3]);w.ShowActivated=false;
                w.Topmost=w.ShowInTaskbar=false;w.WindowStartupLocation=WindowStartupLocation.Manual;
                w.Left=-28000;w.Top=-28000;w.Opacity=0;
                w.Show();Pump(60);
                if(bool.Parse(args[8])) w.DraftBasket.Typography.Body.Scale=int.Parse(args[6])==130?115:130;
                int cycles=int.Parse(args[11]);
                int count=Application.Current.Windows.Count;
                for(int j=0;j<cycles;j++){
                    w.Hide(); Pump(25);
                    if(w.IsVisible)throw new Exception("hide failed");
                    w.Show(); Pump(25);
                    if(!w.IsVisible || Application.Current.Windows.Count!=count)throw new Exception("show failed or extra window");
                }
                if(cycles>0)Console.WriteLine("Hide/restore cycles={0}, same window count={1}",cycles,count);
                if(bool.Parse(args[13])) Probe.Run(w,Pump,delegate(string label){Capture((FrameworkElement)w.Content,"../"+label,int.Parse(args[12]));});
                foreach(string page in args[0].Split(',')){
                    if(page=="1t")w.SelectAppearanceSubTab(1);
                    else if(page=="1")w.SelectAppearanceSubTab(0);
                    else w.SelectTab(int.Parse(page));
                    Pump(76);
                    var sc=(ScrollViewer)typeof(SettingsWindow).GetField("_contentScroll",flags).GetValue(w);
                    foreach(string pos in args[4].Split(',')){
                        sc.ScrollToVerticalOffset(sc.ScrollableHeight*double.Parse(pos));Pump(35);
                        var root=(FrameworkElement)w.Content;root.UpdateLayout();
                        if(sc.ViewportWidth<1 || sc.ViewportHeight<1)
                            throw new InvalidOperationException("Page "+page+" has no usable content area");
                        if(Math.Abs(sc.VerticalOffset-sc.ScrollableHeight*double.Parse(pos))>2)
                            throw new InvalidOperationException("Page "+page+" cannot reach requested scroll position");
                        string name="../p"+page+(double.Parse(pos)==0?"":"-s"+pos);
                        Capture(root,name,int.Parse(args[12]));Audit.Check(root,sc,name);
                        Console.WriteLine("{0} {1}x{2} Viewport={3:f0}x{4:f0} Offset={5:f0}/{6:f0}",name,root.ActualWidth,root.ActualHeight,sc.ViewportWidth,sc.ViewportHeight,sc.VerticalOffset,sc.ScrollableHeight);
                    }
                }
            } finally {
                w.DraftBasket.Typography.Body.Scale=int.Parse(args[6]);
                w.ForceCloseWithoutPrompt();
                foreach(var dock in h.DockWins.ToArray())dock.ForceClose();
            }
            Pump(30);
            if(w.IsVisible || AppDataStore.EditingConfig!=null || AppDataStore.EditingBaseline!=null)throw new Exception("stale settings context");
            Console.WriteLine("Released settings preview and closed test windows.");
            return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}
