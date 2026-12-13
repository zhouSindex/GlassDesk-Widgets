using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;
using GlassDesk;

namespace GlassDeskTests
{
    internal static class DockLaunchTests
    {
        private static void Check(bool ok,string reason)
        {
            if(!ok)throw new InvalidOperationException(reason);
        }
        private static string Temp()
        {
            return Directory.CreateDirectory(Path.Combine(AppDataStore.DataDirOverride,"launch space "+Guid.NewGuid().ToString("N"))).FullName;
        }
        private static string Host
        {
            get { return Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"); }
        }
        private static DockItemConfig Shortcut(string root,string target,string args,string dir)
        {
            string file=Path.Combine(root,"工具 "+Guid.NewGuid().ToString("N")+".lnk");
            Check(SetupInstallerEngine.CreateWindowsShortcut(file,target,args,dir,"Test"),"could not create shortcut");
            return new DockItemConfig { Path=file, Name="工具", CopyId=AppDataStore.ComputeFileSha256(file),SourceFullPath=file };
        }
        private static DockItemConfig ScriptLink(string root,string script)
        {
            return Shortcut(root,Host,"-NoProfile -WindowStyle Hidden -File \""+script+"\" -Quiet",root);
        }
        internal static void MissingTarget()
        {
            string root=Temp();
            var link=Shortcut(root,Path.Combine(root,"removed.exe"),"",root);
            Check(DockShortcuts.StartInfo(link)==null,"launcher accepted a dead target inside a valid .lnk");
        }
        internal static void MissingScript()
        {
            string root=Temp();
            string script=Path.Combine(root,"启动 script.ps1");
            var link=ScriptLink(root,script);
            Check(DockShortcuts.StartInfo(link)==null,"launcher accepted missing -File behind a working PowerShell host");
            File.WriteAllText(script,"exit 0");
            var info=DockShortcuts.StartInfo(link);
            Check(info!=null && info.FileName==link.Path && info.UseShellExecute && info.Arguments=="","the launcher must retain the original link");
        }
        internal static void MissingWorkDir()
        {
            string root=Temp();
            var link=Shortcut(root,typeof(DockLaunchTests).Assembly.Location,"--profile abc",Path.Combine(root,"old bin"));
            Check(DockShortcuts.StartInfo(link)==null,"launcher ignored unavailable working directory");
        }
        internal static void StaleLegacyLink()
        {
            string root=Temp();
            var link=Shortcut(AppDataStore.ManagedShortcutsDir,Host,"-NoProfile",root);
            Check(SetupInstallerEngine.CreateWindowsShortcut(link.Path,Host,"-NoProfile -NonInteractive",root,"changed"),"could not replace test link");
            Check(AppDataStore.ComputeFileSha256(link.Path)!=link.CopyId,"identical fixture");
            Check(DockShortcuts.StartInfo(link)==null,"replaced self-referencing managed link was launched");
        }
        internal static void WindowBinding()
        {
            string root=Temp(), script=Path.Combine(root,"窗口 wrapper.ps1");
            File.WriteAllText(script,"exit 4");
            string app=typeof(DockLaunchTests).Assembly.Location;
            var item=ScriptLink(root,script);
            var windows=new List<TrackedAppWindow> {
                new TrackedAppWindow { ExePath=Path.Combine(root,Path.GetFileName(app)),Pid=1 },
                new TrackedAppWindow { ExePath=Host,Pid=2 },
                new TrackedAppWindow { ExePath=app,Pid=3,IsMinimized=true }
            };
            Check(DockLaunchPlan.Read(item).Windows(windows).Count==0,"unbound script redirected");
            item.LaunchOptions=new DockLaunchOptions {WindowExe=app,WindowLinkId=item.CopyId,
                NetworkScriptId=AppDataStore.ComputeFileSha256(script)};
            var plan=DockLaunchPlan.Read(item);
            var found=plan.Windows(windows);
            Check(found.Count==1 && found[0].Pid==3,"did not match only the exact app window");
            Check(plan.Script==script && plan.WorkDir==root && plan.Start.FileName==item.Path && plan.Start.UseShellExecute,"script policy lost");
            Check(plan.Failure(4)==L.F("dock_script_network",item.Name,4),"guard rejection not surfaced");
            Check(plan.Failure(1)==L.F("dock_script_failed",item.Name,1),"unknown failure misclassified");
            File.WriteAllText(script,"exit 5");
            Check(DockLaunchPlan.Read(item).Failure(4)==L.F("dock_script_failed",item.Name,4),"changed script inherited exit mapping");
            File.Delete(script);
            plan=DockLaunchPlan.Read(item);
            Check(plan.Start==null && plan.Windows(windows).Count==1,"missing script prevented waking a running window");
            item.LaunchOptions.WindowLinkId=new string('a',64);
            Check(DockLaunchPlan.Read(item).Windows(windows).Count==0,"stale binding reused");
        }
        internal static void ScriptExit()
        {
            string root=Temp(), script=Path.Combine(root,"failure probe.ps1");
            File.WriteAllText(script,"param([switch]$Quiet)\r\nif (-not $Quiet) { exit 1 }\r\nexit 4\r\n");
            var item=ScriptLink(root,script);
            var plan=DockLaunchPlan.Read(item);
            string failure=null;
            int reports=0;
            // Exercise the real WSH link, without running any user software.
            Action<string> onFailure=delegate(string text){ failure=text;reports++; };
            Check(DockScriptRun.TryStart(plan,onFailure),"launch did not start");
            Check(!DockScriptRun.TryStart(plan,onFailure),"concurrent clicks started duplicate scripts");
            var stop=Stopwatch.StartNew();
            while(failure==null && stop.ElapsedMilliseconds<12000)
            {
                var frame=new System.Windows.Threading.DispatcherFrame();
                var timer=new System.Windows.Threading.DispatcherTimer {Interval=TimeSpan.FromMilliseconds(70)};
                timer.Tick+=delegate{timer.Stop();frame.Continue=false;};
                timer.Start();
                System.Windows.Threading.Dispatcher.PushFrame(frame);
            }
            Check(reports==1 && failure==L.F("dock_script_failed",item.Name,4),"shell worker failure disappeared: "+failure);
        }
        internal static void Repair()
        {
            string previous=AppDataStore.DataDirOverride;
            string root=Temp();
            try
            {
                AppDataStore.DataDirOverride=Path.Combine(root,"data");
                string app=typeof(DockLaunchTests).Assembly.Location;
                string script=Path.Combine(root,"guard.ps1");
                File.WriteAllText(script,"exit 0");
                var source=ScriptLink(root,script);
                var item=Shortcut(root,Path.Combine(root,"old.exe"),"",root);
                string path=item.Path, digest=item.CopyId;
                item.RemovedFromDesktop=true;
                item.OriginalDesktopPath=path;
                item.ImportMode=DockShortcuts.HiddenMode;
                item.IsPinned=true;
                var config=GlassDeskConfig.CreateDefault();
                config.Dock.Items.Add(item);
                string error;
                Check(DockBinding.Entry(config,item,source.Path,out error),error);
                var repaired=DockShortcuts.StartInfo(item);
                Check(repaired!=null && repaired.FileName!=source.Path && DesktopLayoutManager.FilesAreByteIdentical(source.Path,repaired.FileName),"repair did not retain verified copy");
                Check(item.Path==path && item.CopyId==digest && item.IsPinned && item.RemovedFromDesktop && item.OriginalDesktopPath==path,"repair destroyed desktop ownership");
                Check(DockBinding.Window(config,item,app,out error),error);
                var settings=AppDataStore.Load().Dock.Items[0];
                Check(DockLaunchPlan.Read(settings).WindowExe==app,"lost binding at restart");
                AppDataStore.RunWithoutSaving(delegate {
                    string reason;
                    Check(!DockBinding.Entry(config,item,null,out reason),"failed save reported success");
                    Check(DockLaunchPlan.Read(item).WindowExe==app,"failed save lost binding");
                });
                File.Delete(repaired.FileName);
                Check(DockShortcuts.StartInfo(item).FileName==source.Path,"missing copy did not use trusted source");
                File.WriteAllText(source.Path,"different");
                Check(DockShortcuts.StartInfo(item)==null,"foreign shortcut executed");
                Check(DockBinding.Entry(config,item,null,out error) && item.LaunchOptions==null,"could not reset override");
            }
            finally { AppDataStore.DataDirOverride=previous; }
        }
        internal static int FixtureWindow()
        {
            var win=new System.Windows.Window {
                // A normal unowned top-level window. WPF gives tool windows an
                // invisible owner, which the application correctly filters out.
                Title="GlassDesk launch test", ShowInTaskbar=true,ShowActivated=false,
                WindowStartupLocation=System.Windows.WindowStartupLocation.Manual,
                Left=-28000,Top=-28000,Width=260,Height=144,
                WindowStyle=System.Windows.WindowStyle.None
            };
            var timer=new System.Windows.Threading.DispatcherTimer {Interval=TimeSpan.FromSeconds(1.2)};
            timer.Tick+=delegate{timer.Stop();win.Close();};
            win.Closed+=delegate{System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown();};
            win.Show(); timer.Start();
            System.Windows.Threading.Dispatcher.Run();
            return 0;
        }

        internal static void RealWindow()
        {
            string root=Temp(), script=Path.Combine(root,"no direct launch.ps1");
            File.WriteAllText(script,"exit 4");
            string exe=typeof(DockLaunchTests).Assembly.Location;
            var link=ScriptLink(root,script);
            link.LaunchOptions=new DockLaunchOptions{WindowExe=exe,WindowLinkId=link.CopyId};
            var plan=DockLaunchPlan.Read(link);
            var childInfo=new ProcessStartInfo(exe,"--fixture-window"){UseShellExecute=false,CreateNoWindow=true};
            using(var proc=Process.Start(childInfo))
            {
                bool matched=false;
                var sw=Stopwatch.StartNew();
                while(!matched && !proc.HasExited && sw.ElapsedMilliseconds<6000)
                {
                    System.Threading.Thread.Sleep(90);
                    foreach(var window in plan.Windows(null))
                        if(window.Pid==proc.Id && AppWindowTracker.IsCurrentWindow(window))matched=true;
                }
                Check(proc.WaitForExit(5500) && proc.ExitCode==0,"window fixture failed");
                Check(matched,"actual app window not found behind wrapper");
            }
            Check(plan.Windows(null).Count==0 && plan.Start.FileName==link.Path,"exit lost original wrapper");
        }
    }
}
