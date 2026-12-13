using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace GlassDesk
{
    public static partial class ThemeEngine
    {
        public static bool IsTranslucentTBRunning()
        {
            long now = Environment.TickCount & 0x7FFFFFFF;
            if (_lastTtbProcCheckTicks != 0 && Math.Abs(now - _lastTtbProcCheckTicks) < 1800)
            {
                return _cachedTtbRunning;
            }
            bool running = false;
            try
            {
                Process[] procs = Process.GetProcessesByName("TranslucentTB");
                if (procs != null)
                {
                    running = procs.Length > 0;
                    for (int i = 0; i < procs.Length; i++)
                    {
                        try { procs[i].Dispose(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            _cachedTtbRunning = running;
            _lastTtbProcCheckTicks = now;
            return running;
        }

        public static List<string> FindAllTranslucentTBSettingsPaths()
        {
            List<string> results = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Action<string> addIfExists = delegate(string p)
            {
                if (string.IsNullOrEmpty(p)) return;
                try
                {
                    if (File.Exists(p) && seen.Add(p)) results.Add(p);
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            };

            try
            {
                string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

                // 1. Canonical Microsoft Store MSIX package path
                addIfExists(Path.Combine(localApp, @"Packages\28017CharlesMilette.TranslucentTB_v826wp6bftszj\RoamingState\settings.json"));

                // 2. Any other Store/MSIX publisher variant
                string pkgRoot = Path.Combine(localApp, "Packages");
                if (Directory.Exists(pkgRoot))
                {
                    try
                    {
                        string[] dirs = Directory.GetDirectories(pkgRoot, "*TranslucentTB*");
                        for (int i = 0; i < dirs.Length; i++)
                        {
                            addIfExists(Path.Combine(dirs[i], @"RoamingState\settings.json"));
                        }
                    }
                    catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
                }

                // 3. Portable / GitHub ZIP next to running TranslucentTB.exe
                try
                {
                    Process[] procs = Process.GetProcessesByName("TranslucentTB");
                    if (procs != null)
                    {
                        for (int i = 0; i < procs.Length; i++)
                        {
                            try
                            {
                                string exePath = procs[i].MainModule.FileName;
                                if (!string.IsNullOrEmpty(exePath))
                                {
                                    string dir = Path.GetDirectoryName(exePath);
                                    if (!string.IsNullOrEmpty(dir) &&
                                        dir.IndexOf(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase) < 0)
                                    {
                                        addIfExists(Path.Combine(dir, "settings.json"));
                                    }
                                }
                            }
                            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
                            finally
                            {
                                try { procs[i].Dispose(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
                            }
                        }
                    }
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }

                // 4. Conventional Roaming/Local config directories
                addIfExists(Path.Combine(appData, @"TranslucentTB\settings.json"));
                addIfExists(Path.Combine(localApp, @"TranslucentTB\settings.json"));
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            return results;
        }

        public static bool IsTranslucentTBInstalled()
        {
            try
            {
                return FindAllTranslucentTBSettingsPaths().Count > 0;
            }
            catch
            {
                return false;
            }
        }

        private static void WriteTranslucentTBFiles(TaskbarStyleSpec spec)
        {
            List<string> paths = FindAllTranslucentTBSettingsPaths();
            if (paths.Count == 0) return;

            for (int i = 0; i < paths.Count; i++)
            {
                string ttbPath = paths[i];
                try
                {
                    string content = File.ReadAllText(ttbPath, Encoding.UTF8);
                    // One-time clean backup of the primary settings.json before GlassDesk modifies it
                    if (i == 0 && !File.Exists(TtbBackupPath))
                    {
                        try
                        {
                            AppDataStore.EnsureDirectory(AppDataStore.DataDir);
                            File.WriteAllText(TtbBackupPath, content, new UTF8Encoding(false));
                        }
                        catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
                    }

                    string updated = PatchTranslucentTBJson(content, spec);
                    if (!string.Equals(updated, content, StringComparison.Ordinal))
                    {
                        for (int attempt = 0; attempt < 3; attempt++)
                        {
                            try
                            {
                                File.WriteAllText(ttbPath, updated, new UTF8Encoding(false));
                                if (i == 0) SaveTaskbarFingerprint("ttb", ComputeStringSha256(updated));
                                break;
                            }
                            catch (IOException)
                            {
                                if (attempt < 2) Thread.Sleep(35);
                            }
                        }
                    }
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            }
        }

        public static void LaunchTranslucentTBDownload()
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "ms-windows-store://pdp/?productid=9PF4KZ2VN4W9",
                    UseShellExecute = true
                });
            }
            catch
            {
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "https://github.com/TranslucentTB/TranslucentTB/releases/latest",
                        UseShellExecute = true
                    });
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            }
        }
    }
}
