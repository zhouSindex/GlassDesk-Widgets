using System;
using System.IO;
using System.Collections.Generic;
using GlassDesk;

namespace GlassDeskTests
{
    internal static class ShortcutTests
    {
        private static void Check(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }

        private static string Url(string dir, string name, string value)
        {
            string path = Path.Combine(dir, name + ".url");
            File.WriteAllText(path, "[InternetShortcut]\r\nURL=" + value + "\r\n");
            return path;
        }

        private static bool Hidden(string path)
        {
            return (File.GetAttributes(path) & FileAttributes.Hidden) != 0;
        }

        public static void Run()
        {
            string data = AppDataStore.DataDirOverride;
            string user = DesktopLayoutManager.UserDesktopOverride;
            string common = DesktopLayoutManager.PublicDesktopOverride;
            string root = Directory.CreateDirectory(Path.Combine(data ?? Path.GetTempPath(), "gd-links-" + Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                AppDataStore.DataDirOverride = Path.Combine(root, "config");
                string desk = DesktopLayoutManager.UserDesktopOverride = Directory.CreateDirectory(Path.Combine(root, "user")).FullName;
                string shared = DesktopLayoutManager.PublicDesktopOverride = Directory.CreateDirectory(Path.Combine(root, "shared")).FullName;
                string sub = Directory.CreateDirectory(Path.Combine(desk, "nested")).FullName;
                var cfg = GlassDeskConfig.CreateDefault();

                string game = Url(desk, "星海 A & B", "steam://rungameid/730");
                string originalHash = AppDataStore.ComputeFileSha256(game);
                var attributes = File.GetAttributes(game);
                var added = DockShortcuts.Import(cfg, cfg.Dock, new[] { game, game }, true, false, null);
                Check(added.Changed && !added.Kept && cfg.Dock.Items.Count == 1 && Hidden(game), "duplicate or not hidden");
                Check(AppDataStore.ComputeFileSha256(game) == originalHash, "original changed");
                Check(AppDataStore.ScanRawDesktopShortcuts().Count == 0, "re-collected hidden shortcut");
                var it = cfg.Dock.Items[0];
                string backup = it.Path;
                Check(backup != game && AppDataStore.ComputeFileSha256(backup) == originalHash, "missing verified backup");
                Check(it.RemovedFromDesktop && it.SourceFullPath == game && it.CopyId == originalHash, "provenance");
                Check(AppDataStore.Load().Dock.Items[0].RemovedFromDesktop, "hidden state not persisted");
                Check(!DockShortcuts.Import(cfg, cfg.Dock, new[] { game }, true, false, null).Changed, "duplicate re-add");
                var psi = DockShortcuts.StartInfo(it);
                Check(psi.UseShellExecute && psi.FileName == backup && psi.WorkingDirectory == "", "protocol link rewritten");

                var second = DockSettings.CreateDefault();
                second.Id = "other";
                cfg.Docks.Add(second);
                DockShortcuts.Import(cfg, second, new[] { game }, true, false, null);
                Check(DockShortcuts.HasOtherOwner(cfg, it, null) && DockShortcuts.HasOtherOwner(cfg, it, cfg.Dock), "shared ownership");
                cfg.Docks.Remove(second);
                Check(!DockShortcuts.HasOtherOwner(cfg, it, null), "last reference not detected");

                string actual;
                List<DockItemConfig> restored, failed;
                List<string> paths;
                DataSafetyManager.RestoreAllManagedShortcuts(cfg, true, out restored, out paths, out failed, true);
                Check(restored.Count == 1 && failed.Count == 0 && paths[0] == game &&
                    File.GetAttributes(game) == attributes && !it.CreatedOnLastRestore, "normal exit did not reveal in place");
                cfg = AppDataStore.Load();
                it = cfg.Dock.Items[0];
                DockShortcuts.Resume(cfg);
                Check(Hidden(game) && it.RemovedFromDesktop, "manual imports did not resume on login");
                File.Move(backup, Path.Combine(root, "retired.backup"));
                Check(DockShortcuts.StartInfo(it).FileName == game, "lost backup fallback");
                DataSafetyManager.RestoreAllManagedShortcuts(cfg, true, out restored, out paths, out failed);
                Check(restored.Count == 1 && failed.Count == 0 && !Hidden(game), "lost backup restore");
                DockShortcuts.Import(cfg, cfg.Dock, new[] { game }, true, true, null);
                DockShortcuts.Resume(cfg);
                Check(!Hidden(game), "explicit restore ignored");
                Url(desk, "星海 A & B", "https://example.invalid/other");
                Check(DockShortcuts.StartInfo(it) == null, "unverified replacement launched");

                string preHidden = Url(desk, "pre-hidden", "mailto:test@example.invalid");
                File.SetAttributes(preHidden, File.GetAttributes(preHidden) | FileAttributes.Hidden);
                string publicLink = Url(shared, "public", "https://example.invalid/public");
                string nested = Url(sub, "nested", "https://example.invalid/nested");
                string doc = Path.Combine(desk, "Notes.txt");
                File.WriteAllText(doc, "keep this");
                string bad = Url(desk, "bad", "");
                string broken = Path.Combine(desk, "invalid.lnk");
                File.WriteAllBytes(broken, new byte[512]);
                added = DockShortcuts.Import(cfg, cfg.Dock, new[] { preHidden, publicLink, nested, doc, sub, bad, broken }, true, false, null);
                Check(added.Kept && added.Invalid && cfg.Dock.Items.Count == 6, "invalid/protected link handling");
                Check(!Hidden(publicLink) && !Hidden(nested) && !Hidden(doc) && !Hidden(sub) && !Hidden(bad) &&
                    !Hidden(broken) && Hidden(preHidden) && !cfg.Dock.Items[1].RemovedFromDesktop, "unowned desktop attributes changed");
                Check(DockShortcuts.StartInfo(cfg.Dock.Items[4]).FileName == doc &&
                    DockShortcuts.StartInfo(cfg.Dock.Items[5]).FileName == sub, "document or directory not launchable");

                string paused = Url(desk, "paused", "https://example.invalid/paused");
                int before = cfg.Dock.Items.Count;
                AppDataStore.RunWithoutSaving(delegate
                {
                    DockShortcuts.Import(cfg, cfg.Dock, new[] { paused }, true, false, null);
                });
                Check(!Hidden(paused) && cfg.Dock.Items.Count == before, "suppressed persistence hid source");
                using (File.Open(AppDataStore.ConfigPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    added = DockShortcuts.Import(cfg, cfg.Dock, new[] { paused }, true, false, null);
                    Check(!added.Changed && !string.IsNullOrEmpty(added.SaveError), "disk failure not surfaced");
                }
                Check(!Hidden(paused) && cfg.Dock.Items.Count == before, "failed persistence did not roll back");

                string original = Url(desk, "collision", "https://example.invalid/one");
                DockShortcuts.Import(cfg, cfg.Dock, new[] { original }, true, false, null);
                var collision = cfg.Dock.Items[before];
                File.Move(original, Path.Combine(root, "collision.backup"));
                string replacement = Url(desk, "collision", "https://example.invalid/two");
                File.SetAttributes(replacement, File.GetAttributes(replacement) | FileAttributes.Hidden);
                Check(DesktopLayoutManager.RestoreShortcutFileCleanly(collision, out actual) && actual != replacement
                    && Hidden(replacement) && !Hidden(actual) && AppDataStore.ComputeFileSha256(actual) == collision.CopyId, "collision overwrite or wrong reveal");

                // Create genuine WSH links in this temporary tree. The only launch goes to this same test binary.
                string app = typeof(ShortcutTests).Assembly.Location;
                string profile = Path.Combine(desk, "有参数.lnk");
                string simple = Path.Combine(desk, "simple.lnk");
                Check(SetupInstallerEngine.CreateWindowsShortcut(profile, app, "--profile \"A & B\"", sub, "profile"), "create link");
                Check(SetupInstallerEngine.CreateWindowsShortcut(simple, app, "", sub, "simple"), "create simple link");
                int firstLink = cfg.Dock.Items.Count;
                added = DockShortcuts.Import(cfg, cfg.Dock, new[] { profile, simple }, true, false, null);
                Check(!added.Invalid && Hidden(profile) && Hidden(simple), "real shell link import");
                var linked = cfg.Dock.Items[firstLink];
                psi = DockShortcuts.StartInfo(linked);
                Check(psi.FileName == linked.Path && psi.WorkingDirectory == "" && psi.UseShellExecute && psi.Arguments == "" &&
                    DesktopLayoutManager.FilesAreByteIdentical(profile, linked.Path), "link arguments / working folder lost");
                psi.WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden;
                using (var child = System.Diagnostics.Process.Start(psi))
                    Check(child != null && child.WaitForExit(8000) && child.ExitCode == 71, "test link launch / arguments / working folder");
                var wins = new List<TrackedAppWindow> { new TrackedAppWindow { ExePath = app },
                    new TrackedAppWindow { ExePath = Path.Combine(sub, Path.GetFileName(app)) } };
                Check(AppWindowTracker.FindForActivation(linked.Path, "", wins).Count == 0, "profile incorrectly redirected");
                Check(AppWindowTracker.FindForActivation(cfg.Dock.Items[firstLink + 1].Path, "", wins).Count == 1, "wrong running app");
                Check(AppWindowTracker.FindForActivation(publicLink, "", wins).Count == 0, "URL incorrectly redirected");
                Check(DesktopLayoutManager.RestoreShortcutFileCleanly(linked, out actual) && !Hidden(profile), "link restore");

                // A previous manual import stored only the backup filename. Re-selecting the
                // original should upgrade that record in place, including after a real reload.
                var legacy = GlassDeskConfig.CreateDefault();
                legacy.Dock.Items.Add(new DockItemConfig { Path = linked.Path, Name = "custom", IsPinned = true });
                AppDataStore.Save(legacy);
                legacy = AppDataStore.Load();
                var old = legacy.Dock.Items[0];
                added = DockShortcuts.Import(legacy, legacy.Dock, new[] { profile }, true, false, null);
                var upgraded = legacy.Dock.Items[0];
                Check(added.Changed && Hidden(profile) && legacy.Dock.Items.Count == 1 && upgraded.Path == old.Path
                    && upgraded.Name == "custom" && upgraded.IsPinned && upgraded.SourceFullPath == profile
                    && upgraded.RemovedFromDesktop, "legacy link not upgraded in place");
                Check(DesktopLayoutManager.RestoreShortcutFileCleanly(upgraded, out actual) && !Hidden(profile), "legacy restore");

                // While the app is closed a user can hide an icon themselves or replace it.
                // Either operation must keep GlassDesk from claiming the new icon.
                File.SetAttributes(profile, File.GetAttributes(profile) | FileAttributes.Hidden);
                DockShortcuts.Resume(legacy);
                Check(Hidden(profile) && !upgraded.RemovedFromDesktop, "adopted pre-existing hidden bit");
                File.SetAttributes(profile, File.GetAttributes(profile) & ~FileAttributes.Hidden);
                Check(SetupInstallerEngine.CreateWindowsShortcut(profile, app, "--profile B", sub, "changed"), "update old link");
                DockShortcuts.Resume(legacy);
                Check(!Hidden(profile) && !upgraded.RemovedFromDesktop, "hid user replacement on startup");
                File.WriteAllText(upgraded.Path, "tampered");
                Check(DockShortcuts.StartInfo(upgraded) == null, "tampered backup incorrectly launchable");
            }
            finally
            {
                AppDataStore.DataDirOverride = data;
                DesktopLayoutManager.UserDesktopOverride = user;
                DesktopLayoutManager.PublicDesktopOverride = common;
            }
        }
    }
}
