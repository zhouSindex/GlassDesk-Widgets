using System;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Windows.Threading;

namespace GlassDesk
{
    internal static class DockBinding
    {
        private static bool Save(GlassDeskConfig cfg,DockItemConfig item,DockLaunchOptions options,out string error)
        {
            error=L.T("dock_path_problem");
            if(cfg==null || !item.IsFileSystem || cfg.Docks==null ||
                !cfg.Docks.Exists(d=>d!=null && d.Items!=null && d.Items.Contains(item))) return false;
            var old=item.LaunchOptions;
            item.LaunchOptions=options;
            bool saved=false;
            try { return saved=AppDataStore.TrySave(cfg,out error,true); }
            finally { if(!saved) item.LaunchOptions=old; }
        }

        internal static bool Entry(GlassDeskConfig cfg,DockItemConfig item,string path,out string error)
        {
            if(path==null)return Save(cfg,item,null,out error);
            error=L.T("dock_path_problem");
            if(!File.Exists(path))return false;
            path=Path.GetFullPath(path);
            var opt=new DockLaunchOptions{ Entry=path };
            if(DesktopLayoutManager.IsShortcutExtension(path))
            {
                if(!AppDataStore.VerifyShortcutUsable(path))return false;
                opt.Source=path;
                opt.Entry=AppDataStore.ImportIfShortcut(path);
                opt.EntryId=AppDataStore.ComputeFileSha256(path);
                if(string.IsNullOrEmpty(opt.EntryId) || !string.Equals(opt.EntryId,AppDataStore.ComputeFileSha256(opt.Entry),StringComparison.OrdinalIgnoreCase)) return false;
            }
            else if(!string.Equals(Path.GetExtension(path),".exe",StringComparison.OrdinalIgnoreCase))return false;
            var probe=item.CopyForImport();
            probe.LaunchOptions=opt;
            var plan=DockLaunchPlan.Read(probe);
            if(plan.Start==null){error=plan.Describe();return false;}
            return Save(cfg,item,opt,out error);
        }

        internal static bool Window(GlassDeskConfig cfg,DockItemConfig item,string path,out string error)
        {
            var opt=item.LaunchOptions==null?new DockLaunchOptions():item.LaunchOptions.Copy();
            opt.WindowLinkId=opt.WindowExe=opt.NetworkScriptId=null;
            if(path!=null)
            {
                error=L.T("dock_path_problem");
                var plan=DockLaunchPlan.Read(item);
                if(plan.Changed || !File.Exists(plan.Entry) ||
                    !string.Equals(Path.GetExtension(plan.Entry),".lnk",StringComparison.OrdinalIgnoreCase)
                    || !File.Exists(path) || !string.Equals(Path.GetExtension(path),".exe",StringComparison.OrdinalIgnoreCase))return false;
                opt.WindowLinkId=AppDataStore.ComputeFileSha256(plan.Entry);
                if(string.IsNullOrEmpty(opt.WindowLinkId))return false;
                opt.WindowExe=Path.GetFullPath(path);
                if(item.LaunchOptions!=null && item.LaunchOptions.WindowLinkId==opt.WindowLinkId)
                    opt.NetworkScriptId=item.LaunchOptions.NetworkScriptId;
            }
            return Save(cfg,item,opt.Entry==null && opt.WindowExe==null?null:opt,out error);
        }
    }

    // One observer per in-flight launcher. Everything runs on the UI dispatcher.
    // We do not block the UI, kill a child, or retry the EXE behind its script.
    internal sealed class DockScriptRun
    {
        private static readonly HashSet<string> Active=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly DispatcherTimer timer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(500) };
        private readonly Stopwatch elapsed=Stopwatch.StartNew();
        private Process process;
        private readonly DockLaunchPlan plan;
        private readonly Action<string> notify;
        private double exitedAt=-1;
        private readonly string key;

        private DockScriptRun(DockLaunchPlan target,Action<string> notice)
        {
            plan=target; notify=notice; key=target.WindowExe??target.Entry;
            timer.Tick+=Poll;
        }
        internal static bool TryStart(DockLaunchPlan target,Action<string> notice)
        {
            if(target.Start==null || target.Script==null) return false;
            var run=new DockScriptRun(target,notice);
            if(!Active.Add(run.key))return false;
            try
            {
                run.process=Process.Start(target.Start);
                if(run.process==null && string.IsNullOrEmpty(target.WindowExe))run.End(null);
                else run.timer.Start();
                return true;
            }
            catch {run.End(null);throw;}
        }
        private void Poll(object sender,EventArgs args)
        {
            string problem=null;
            try
            {
                double seconds=elapsed.Elapsed.TotalSeconds;
                if(process!=null && process.HasExited)
                {
                    int code=process.ExitCode;
                    if(code!=0) problem=plan.Failure(code);
                    else if(exitedAt<0) exitedAt=seconds;
                }
                if(problem==null)
                {
                    if(!string.IsNullOrEmpty(plan.WindowExe))
                    {
                        // Some IDE launchers exit before a splash screen or main window appears.
                        if((exitedAt>=0 || process==null || seconds>=90) && plan.Windows(null).Count!=0) { End(null);return; }
                        if(seconds<90 && (exitedAt<0 || seconds-exitedAt<20))return;
                        problem=L.F("dock_window_timeout",plan.Name);
                    }
                    else if(exitedAt<0 && seconds<90)return;
                }
            }
            catch(Exception ex)
            {
                AppLog.Warn("Dock.Launch","Cannot observe launcher exit",ex);
                problem=L.F("dock_window_timeout",plan.Name);
            }
            End(problem);
        }
        private void End(string error)
        {
            timer.Stop();timer.Tick-=Poll; Active.Remove(key);
            if(process!=null){process.Dispose();process=null;}
            if(!string.IsNullOrEmpty(error))
            {
                AppLog.Warn("Dock.Launch",error,null);
                if(notify!=null)notify(error);
            }
        }
    }
}
