using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.Serialization;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Threading;

namespace GlassDesk
{
    [DataContract]
    public sealed class DockLaunchOptions
    {
        [DataMember(EmitDefaultValue=false)] public string Entry { get; set; }
        [DataMember(EmitDefaultValue=false)] public string Source { get; set; }
        [DataMember(EmitDefaultValue=false)] public string EntryId { get; set; }
        [DataMember(EmitDefaultValue=false)] public string WindowExe { get; set; }
        [DataMember(EmitDefaultValue=false)] public string WindowLinkId { get; set; }
        [DataMember(EmitDefaultValue=false)] public string NetworkScriptId { get; set; }
        internal DockLaunchOptions Copy() { return (DockLaunchOptions)MemberwiseClone(); }
    }

    // The file sent to ShellExecute and the process owning a real app window can differ.
    // Never substitute the window executable for a launcher with arguments.
    internal sealed class DockLaunchPlan
    {
        internal string Entry, Target, WorkDir, Script, WindowExe, Missing;
        internal bool Changed;
        internal ProcessStartInfo Start;
        private string name;
        internal string Name { get { return name; } }
        private bool networkGuard;
        private bool argumentsPresent;

        internal static string EntryOf(DockItemConfig item)
        {
            var opt=item.LaunchOptions;
            return opt!=null && !string.IsNullOrEmpty(opt.Entry)?opt.Entry:item.Path;
        }
        private static bool Is(string a,string b) { return string.Equals(a,b,StringComparison.OrdinalIgnoreCase); }
        private static bool LocalAbsolute(string path)
        {
            return !string.IsNullOrEmpty(path) && path.Length>2 && path[1]==':' && (path[2]=='\\' || path[2]=='/');
        }
        private static string Expand(string path)
        {
            return string.IsNullOrWhiteSpace(path)?null:Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
        }

        // Inspect only an explicit, literal PowerShell file operand. Do not evaluate
        // commands, variables, encoded input or anything from the script itself.
        private static string ScriptFile(string target,string args,string workDir)
        {
            string exe=Path.GetFileName(target);
            if ((!Is(exe,"pwsh.exe") && !Is(exe,"powershell.exe")) || string.IsNullOrWhiteSpace(args)) return null;
            var tokens=Regex.Matches(args,"\"[^\"]*\"|[^\\s\"]+");
            for(int j=0;j<tokens.Count;j++)
            {
                var token=tokens[j].Value.Trim('"');
                if(Is(token,"-Command")||Is(token,"-c")||Is(token,"-EncodedCommand")||Is(token,"-enc")||Is(token,"-CommandWithArgs"))break;
                if(!Is(token,"-File")&&!Is(token,"-f")) continue;
                if(++j==tokens.Count)break;
                string file=Expand(tokens[j].Value);
                if(string.IsNullOrEmpty(file)||file=="-")break;
                if(LocalAbsolute(file))return file;
                if(LocalAbsolute(workDir) && !Path.IsPathRooted(file))return Path.GetFullPath(Path.Combine(workDir,file));
                break;
            }
            return null;
        }

        internal static DockLaunchPlan Read(DockItemConfig item)
        {
            var plan=new DockLaunchPlan();
            if(item==null || !item.IsFileSystem) return plan;
            plan.name=item.DisplayName;
            plan.Entry=DockShortcuts.VerifiedEntry(item,out plan.Changed);
            if(string.IsNullOrEmpty(plan.Entry))
            {
                plan.Missing=plan.Entry=EntryOf(item);
                return plan;
            }
            string path=plan.Entry;
            var opt=item.LaunchOptions;
            string ext=Path.GetExtension(path);
            bool link=DesktopLayoutManager.IsShortcutExtension(path) && !Directory.Exists(path);
            if(link && Is(ext,".lnk"))
            {
                string args,dir;
                plan.Target=Expand(AppWindowTracker.ReadLink(path,out args,out dir));
                plan.argumentsPresent=!string.IsNullOrWhiteSpace(args);
                plan.WorkDir=Expand(dir);
                plan.Script=ScriptFile(plan.Target,args,plan.WorkDir);
                if(opt!=null && !string.IsNullOrEmpty(opt.WindowExe) &&
                    !string.IsNullOrEmpty(opt.WindowLinkId) && Is(opt.WindowLinkId,AppDataStore.ComputeFileSha256(path)))
                {
                    plan.WindowExe=opt.WindowExe;
                    plan.networkGuard=plan.Script!=null && !string.IsNullOrEmpty(opt.NetworkScriptId)
                        && Is(opt.NetworkScriptId,AppDataStore.ComputeFileSha256(plan.Script));
                }
                // PIDL-only, advertised, packaged and shell namespace links stay with Windows.
                if(string.IsNullOrEmpty(plan.Target) && !AppDataStore.VerifyShortcutUsable(path)) plan.Missing=path;
                else if(LocalAbsolute(plan.Target) && !File.Exists(plan.Target) && !Directory.Exists(plan.Target)) plan.Missing=plan.Target;
                else if(plan.Script!=null && !File.Exists(plan.Script)) plan.Missing=plan.Script;
                else if(LocalAbsolute(plan.WorkDir) && !Directory.Exists(plan.WorkDir)) plan.Missing=plan.WorkDir;
            }
            else if(link && !AppDataStore.VerifyShortcutUsable(path)) plan.Missing=path;
            else if(!link) plan.Target=path;
            if(plan.Missing!=null)return plan;
            plan.Start=new ProcessStartInfo { FileName=path, UseShellExecute=true };
            if(!link)
            {
                string dir=Path.GetDirectoryName(path);
                if(!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) plan.Start.WorkingDirectory=dir;
            }
            return plan;
        }

        internal List<TrackedAppWindow> Windows(List<TrackedAppWindow> snapshot)
        {
            // An explicit binding may wake an already-running app even when its script
            // has gone missing. A replaced or unverified link cannot reach this branch.
            if(!string.IsNullOrEmpty(WindowExe))return AppWindowTracker.FindForActivation(WindowExe,name,snapshot);
            if(Start==null || argumentsPresent || string.IsNullOrEmpty(Target) || !Is(Path.GetExtension(Target),".exe"))
                return new List<TrackedAppWindow>();
            return AppWindowTracker.FindForActivation(Target,name,snapshot);
        }

        internal string Failure(int code)
        {
            return L.F(networkGuard && (code==2||code==4) ? "dock_script_network":"dock_script_failed",name,code);
        }

        internal string Describe()
        {
            var text=new StringBuilder();
            if(Changed)text.AppendLine(L.T("dock_path_mismatch"));
            else if(Start==null)text.AppendLine(L.T("dock_path_problem"));
            Detail(text,"dock_path_entry",Entry,Changed?null:Missing);
            if(!Is(Target,Entry))Detail(text,"dock_path_target",Target,Missing);
            Detail(text,"dock_path_script",Script,Missing);
            Detail(text,"dock_path_workdir",WorkDir,Missing);
            Detail(text,"dock_path_window",WindowExe,File.Exists(WindowExe)?null:WindowExe);
            return text.ToString().TrimEnd();
        }
        private static void Detail(StringBuilder text,string label,string path,string missing)
        {
            if(string.IsNullOrEmpty(path))return;
            text.AppendLine().Append(L.T(label));
            if(Is(path,missing)) text.Append("  (").Append(L.T("dock_path_missing")).Append(")");
            text.AppendLine().AppendLine(path);
        }
    }
}
