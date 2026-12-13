using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace GlassDesk
{
    // All dock entry points use the same ownership and persistence rules. Desktop originals
    // stay in place. Only an explicitly owned Hidden bit may be undone by GlassDesk.
    internal static class DockShortcuts
    {
        internal const string HiddenMode = "hide_on_desktop";
        private const string KeepMode = "keep_on_desktop";

        internal sealed class Result
        {
            internal bool Changed;
            internal bool Invalid;
            internal bool Kept;
            internal string SaveError;
            internal void Notify()
            {
                if (!string.IsNullOrEmpty(SaveError))
                    DesignTokens.ShowToast(L.T("commit_disk") + " " + SaveError, null, null, 6000);
                else if (Invalid || Kept)
                    DesignTokens.ShowToast((Invalid ? L.T("dock_shortcut_invalid") + " " : "") +
                        (Kept ? L.T("dock_shortcut_kept") : ""), null, null, 6000);
            }
        }

        private static bool Same(string a, string b)
        {
            return !string.IsNullOrEmpty(a) && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        private static bool DirectChild(string path, string folder)
        {
            if (string.IsNullOrWhiteSpace(folder) || string.IsNullOrWhiteSpace(path)) return false;
            try
            {
                return Path.IsPathRooted(path) && Same(Path.GetDirectoryName(Path.GetFullPath(path)).TrimEnd('\\'),
                    Path.GetFullPath(folder).TrimEnd('\\'));
            }
            catch (ArgumentException) { return false; }
            catch (IOException) { return false; }
            catch (NotSupportedException) { return false; }
        }

        private static bool UserLink(string path)
        {
            return DirectChild(path, DesktopLayoutManager.GetLiveUserDesktop())
                && !DirectChild(path, DesktopLayoutManager.GetLivePublicDesktop())
                && DesktopLayoutManager.IsShortcutExtension(path);
        }

        internal static bool VisibleFile(string path)
        {
            try
            {
                return (File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint |
                    FileAttributes.Hidden | FileAttributes.System)) == 0;
            }
            catch (Exception) { return false; }
        }

        private static IEnumerable<DockItemConfig> All(GlassDeskConfig cfg)
        {
            if (cfg == null || cfg.Docks == null) yield break;
            foreach (DockSettings dock in cfg.Docks)
            {
                if (dock == null || dock.Items == null) continue;
                foreach (DockItemConfig it in dock.Items)
                    if (it != null && it.IsFileSystem) yield return it;
            }
        }

        private static bool Owns(DockItemConfig item, string path)
        {
            return item.ImportMode == HiddenMode && item.RemovedFromDesktop && Same(item.OriginalDesktopPath, path);
        }

        internal static bool HasOtherOwner(GlassDeskConfig cfg, DockItemConfig item, DockSettings deleting)
        {
            if (!Owns(item, item.OriginalDesktopPath)) return false;
            foreach (DockItemConfig other in All(cfg))
                if (other != item && (deleting == null || !deleting.Items.Contains(other))
                    && Owns(other, item.OriginalDesktopPath)) return true;
            return false;
        }

        internal static void KeepVisible(GlassDeskConfig cfg, DockItemConfig item)
        {
            if (item.ImportMode != HiddenMode && item.ImportMode != "move_to_dock") return;
            item.ImportMode = KeepMode;
            foreach (DockItemConfig other in All(cfg))
            {
                if (other.ImportMode != HiddenMode || !Same(other.OriginalDesktopPath, item.OriginalDesktopPath)) continue;
                other.ImportMode = KeepMode;
                other.RemovedFromDesktop = false;
                other.RestoreStatus = "kept";
                other.LastRestoreError = "";
            }
        }

        // Selecting a link twice updates its provenance without losing pinning, custom names,
        // layout metadata or extension data. A previous manual import may only have a backup path.
        private static DockItemConfig Find(IEnumerable<DockItemConfig> items, string source, string managed)
        {
            foreach (DockItemConfig it in items)
                if (it != null && it.IsFileSystem && (Same(it.Path, managed) || Same(it.Path, source) ||
                    Same(it.SourceFullPath, source) || Same(it.OriginalDesktopPath, source))) return it;
            return null;
        }

        internal static Result Import(GlassDeskConfig cfg, DockSettings dock, IEnumerable<string> files,
            bool hide, bool automatic, Action<DockItemConfig> capture)
        {
            Result result = new Result();
            if (cfg == null || dock == null || files == null || cfg.Docks == null || !cfg.Docks.Contains(dock)) return result;
            if (dock.Items == null) dock.Items = new List<DockItemConfig>();
            var previous = new List<DockItemConfig>(dock.Items);
            var pending = new List<DockItemConfig>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string file in files)
            {
                try
                {
                    if (string.IsNullOrWhiteSpace(file)) continue;
                    string src = Path.GetFullPath(file);
                    if (!seen.Add(src)) continue;
                    if (automatic)
                    {
                        var recorded = Find(All(cfg), src, src);
                        if (recorded != null && recorded.ImportMode != "move_to_dock") continue;
                    }
                    bool directory = Directory.Exists(src);
                    if (!directory && !File.Exists(src)) { result.Invalid = true; continue; }
                    bool link = !directory && DesktopLayoutManager.IsShortcutExtension(src);
                    if (link && !AppDataStore.VerifyShortcutUsable(src)) { result.Invalid = true; continue; }

                    string managed = link ? AppDataStore.ImportIfShortcut(src) : src;
                    DockItemConfig old = Find(dock.Items, src, managed);
                    if (automatic)
                    {
                        DockItemConfig found = Find(All(cfg), src, managed);
                        // Auto-collection concerns new items only. An explicit "keep" or
                        // a manual restoration must survive a future login.
                        if (found != null && (found != old || found.ImportMode != "move_to_dock")) continue;
                    }
                    if (old != null && (!link || (old.RemovedFromDesktop && !VisibleFile(src)) ||
                        (!string.IsNullOrEmpty(old.OriginalDesktopPath) && !Same(old.OriginalDesktopPath, src)))) continue;

                    var item = old == null ? new DockItemConfig() : old.CopyForImport();
                    item.Path = managed;
                    if (old != null && !Same(old.Path, managed)) item.LaunchOptions = null;
                    if (string.IsNullOrEmpty(item.Name)) item.Name = AppDataStore.CleanDisplayName(src);
                    item.SourceFullPath = src;
                    bool user = link && UserLink(src);
                    bool shared = link && DirectChild(src, DesktopLayoutManager.GetLivePublicDesktop());
                    item.SourceOriginKind = user ? "user_desktop" : shared ? "public_desktop" : "other";
                    item.OriginalDesktopPath = user || shared ? src : null;
                    item.ImportMode = KeepMode;
                    item.RemovedFromDesktop = false;
                    item.RestoreStatus = "kept";
                    item.LastRestoreError = "";
                    item.LastRestoredPath = null;
                    item.CreatedOnLastRestore = false;

                    if (link)
                    {
                        string digest;
                        bool verified = AppDataStore.VerifyManagedCopyIntegrity(src, managed, out digest);
                        if (!verified) item.Path = src;
                        item.CopyId = verified ? digest : AppDataStore.ComputeFileSha256(src);
                        if (hide && (user || shared))
                        {
                            bool owned = false;
                            foreach (var it in All(cfg))
                                if (Owns(it, src) && Same(it.CopyId, digest)) { owned = true; break; }
                            if (user && verified && (owned || VisibleFile(src)))
                            {
                                if (capture != null) capture(item);
                                item.ImportMode = HiddenMode;
                                item.RemovedFromDesktop = true;
                                item.RestoreStatus = "managed";
                                if (!owned) pending.Add(item);
                            }
                            else result.Kept = true;
                        }
                    }
                    if (old != null) dock.Items[dock.Items.IndexOf(old)] = item;
                    else dock.Items.Add(item);
                    result.Changed = true;
                }
                catch (Exception ex)
                {
                    AppLog.Warn("Dock.Import", "Could not add shortcut", ex);
                    result.Invalid = true;
                }
            }
            if (pending.Count > 0 && capture == null) DesktopLayoutManager.UpdateShortcutPositions(pending, false);
            if (result.Changed && !Commit(cfg, pending, result))
            {
                dock.Items.Clear();
                dock.Items.AddRange(previous);
                result.Changed = false;
            }
            return result;
        }

        private static bool DigestMatches(string path, DockItemConfig item)
        {
            return Same(item.CopyId, AppDataStore.ComputeFileSha256(path));
        }

        // Persist ownership before changing any attributes. A failure before the write
        // leaves every source visible. A crash after it is handled by the restore path.
        private static bool Commit(GlassDeskConfig cfg, List<DockItemConfig> pending, Result result)
        {
            string error = "";
            if (AppDataStore.IsSavingSuppressed || !AppDataStore.TrySave(cfg, out error))
            {
                result.SaveError = string.IsNullOrEmpty(error) ? L.T("commit_paused") : error;
                return false;
            }
            bool corrected = false;
            foreach (DockItemConfig item in pending)
            {
                string path = item.OriginalDesktopPath;
                try
                {
                    if (UserLink(path) && VisibleFile(path) && DirectChild(item.Path, AppDataStore.ManagedShortcutsDir)
                        && DigestMatches(path, item) && DigestMatches(item.Path, item))
                    {
                        File.SetAttributes(path, File.GetAttributes(path) | FileAttributes.Hidden);
                        DesktopLayoutManager.NotifyShortcutAttributes(path);
                        continue;
                    }
                }
                catch (Exception ex) { AppLog.Warn("Dock.Hide", "Kept original shortcut", ex); }
                item.RemovedFromDesktop = false;
                item.ImportMode = KeepMode;
                item.RestoreStatus = "kept";
                result.Kept = corrected = true;
            }
            if (corrected) AppDataStore.Save(cfg);
            return true;
        }

        internal static void Resume(GlassDeskConfig cfg)
        {
            if (AppDataStore.ConfigReadOnlyBecauseNewerSchema || AppDataStore.ConfigRecoveryLockActive) return;
            var pending = new List<DockItemConfig>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var changed = new List<DockItemConfig>();
            foreach (var item in All(cfg))
            {
                string path = item.OriginalDesktopPath;
                if (item.ImportMode != HiddenMode || !UserLink(path) || !VisibleFile(path)
                    || !DigestMatches(path, item) || !DigestMatches(item.Path, item)
                    || !AppDataStore.VerifyShortcutUsable(item.Path)) continue;
                if (seen.Add(path)) pending.Add(item);
                if (!item.RemovedFromDesktop) changed.Add(item);
                item.RemovedFromDesktop = true;
                item.RestoreStatus = "managed";
            }
            if (pending.Count > 0) DesktopLayoutManager.UpdateShortcutPositions(pending, false);
            if (pending.Count > 0 && !Commit(cfg, pending, new Result()))
                foreach (var item in changed) { item.RemovedFromDesktop = false; item.RestoreStatus = "restored"; }
        }

        // Return false to use conventional collision-safe copy recovery when the original
        // has disappeared or been replaced. A changed/foreign hidden file is never revealed.
        internal static bool TryReveal(DockItemConfig item, out string path)
        {
            path = item.OriginalDesktopPath;
            if (!Owns(item, path) || !UserLink(path) || !File.Exists(path) || !DigestMatches(path, item)) return false;
            var attr = File.GetAttributes(path);
            if ((attr & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0) return false;
            if ((attr & FileAttributes.Hidden) != 0)
            {
                File.SetAttributes(path, attr & ~FileAttributes.Hidden);
                DesktopLayoutManager.NotifyShortcutAttributes(path);
            }
            item.RemovedFromDesktop = false;
            item.RestoreStatus = "restored";
            item.LastRestoreError = "";
            item.LastRestoredPath = path;
            item.CreatedOnLastRestore = false;
            return true;
        }

        internal static ProcessStartInfo StartInfo(DockItemConfig item)
        {
            return DockLaunchPlan.Read(item).Start;
        }

        internal static string VerifiedEntry(DockItemConfig item, out bool changed)
        {
            changed=false;
            if (item==null || !item.IsFileSystem) return null;
            var options=item.LaunchOptions;
            bool replaced=options!=null && !string.IsNullOrEmpty(options.Entry);
            string path=replaced?options.Entry:item.Path;
            if (string.IsNullOrWhiteSpace(path)) return null;
            if (!DesktopLayoutManager.IsShortcutExtension(path))
                return File.Exists(path) || Directory.Exists(path) ? path : null;

            string digest=replaced?options.EntryId:item.CopyId;
            bool present=File.Exists(path);
            bool managed=DirectChild(path,AppDataStore.ManagedShortcutsDir);
            if (present && !replaced && (!managed || string.IsNullOrEmpty(digest) || digest.Length!=64))
                return path;
            if (string.IsNullOrEmpty(digest) || digest.Length!=64) return null;
            // A legacy source may point at the managed path itself. Check its recorded
            // digest as well. Never use a same-name file or changed arguments as fallback.
            if (present)
            {
                if (Same(digest,AppDataStore.ComputeFileSha256(path))) return path;
                changed=true;
            }
            string[] alternatives = replaced ? new[] { options.Source } :
                new[] { item.SourceFullPath, item.OriginalDesktopPath, item.LastRestoredPath };
            foreach (string candidate in alternatives)
            {
                if (Same(candidate,path) || !File.Exists(candidate) ||
                    !Same(Path.GetExtension(candidate),Path.GetExtension(path))) continue;
                if (Same(digest,AppDataStore.ComputeFileSha256(candidate)))
                {
                    changed=false;
                    return candidate;
                }
                changed=true;
            }
            return null;
        }
    }
}
