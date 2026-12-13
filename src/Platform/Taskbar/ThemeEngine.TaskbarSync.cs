using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace GlassDesk
{
    public static partial class ThemeEngine
    {
        private static readonly object _tbSyncLock = new object();
        private static long _tbSyncSeq = 0;
        private static int _cachedWinBuild = -1;
        private static long _lastTtbProcCheckTicks = 0;
        private static bool _cachedTtbRunning = false;
        private static ThemeSettings _lastSyncedTheme = null;
        private static TaskbarStyleSpec _activeSwcaSpec = null;
        private static System.Threading.Timer _swcaKeepAliveTimer = null;
        private static bool _swcaApplied = false;
        private static string _lastWin11AccentKey = null;

        private static string TtbBackupPath
        {
            get { return Path.Combine(AppDataStore.DataDir, "taskbar_ttb_backup.json"); }
        }

        private static string WinTaskbarBackupPath
        {
            get { return Path.Combine(AppDataStore.DataDir, "taskbar_win_backup.json"); }
        }

        public static string GetTaskbarEngineMode()
        {
            if (IsTranslucentTBRunning()) return "ttb";
            if (GetWindowsBuildNumber() < 22621) return "win10_swca";
            return IsTranslucentTBInstalled() ? "win11_ttb_stopped" : "win11_accent";
        }

        private static void ApplyTaskbarSpecInternal(TaskbarStyleSpec spec, bool isDraft)
        {
            if (spec == null) return;
            lock (_tbSyncLock)
            {
                // Tier 1: Always sync discovered TranslucentTB settings.json (accent + color + blur_radius + show_line + active state blocks)
                WriteTranslucentTBFiles(spec);

                if (IsTranslucentTBRunning())
                {
                    StopSwcaKeepAlive(false);
                    if (File.Exists(WinTaskbarBackupPath))
                    {
                        RestoreWin11RegistryBackup(true);
                    }
                    return;
                }

                // Tier 2: Native Win10 / Win11 21H2 (< 22621) live acrylic / liquid glass taskbar via SWCA
                if (GetWindowsBuildNumber() < 22621)
                {
                    _activeSwcaSpec = spec;
                    _swcaApplied = true;
                    ApplySwcaToTaskbars(spec);
                    StartSwcaKeepAlive();
                    return;
                }

                // Tier 3: Native Win11 22H2/23H2/24H2 (>= 22621) translucent acrylic taskbar tint (skip slider draft spam)
                if (!isDraft)
                {
                    ApplyWin11NativeTaskbarAccent(spec);
                }
            }
        }

        public static void SyncTaskbarTheme(ThemeSettings state, bool isDraft)
        {
            try
            {
                ThemeSettings snap = (state != null) ? state.Clone() : ThemeSettings.CreateDefault();
                _lastSyncedTheme = snap;
                TaskbarStyleSpec spec = BuildTaskbarSpec(snap);
                ApplyTaskbarSpecInternal(spec, isDraft);
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
        }

        public static void SyncTaskbarThemeAsync(ThemeSettings state, bool isDraft)
        {
            ThemeSettings snap = (state != null) ? state.Clone() : ThemeSettings.CreateDefault();
            long seq = Interlocked.Increment(ref _tbSyncSeq);
            ThreadPool.QueueUserWorkItem(delegate
            {
                if (Interlocked.Read(ref _tbSyncSeq) != seq) return;
                SyncTaskbarTheme(snap, isDraft);
            });
        }

        public static void SyncTaskbarFromRgbaAsync(string rgbaHex, ThemeSettings baseTheme, bool isDraft)
        {
            ThemeSettings snap = (baseTheme != null) ? baseTheme.Clone() : (_lastSyncedTheme != null ? _lastSyncedTheme.Clone() : ThemeSettings.CreateDefault());
            long seq = Interlocked.Increment(ref _tbSyncSeq);
            ThreadPool.QueueUserWorkItem(delegate
            {
                if (Interlocked.Read(ref _tbSyncSeq) != seq) return;
                byte r, g, b, a;
                if (!TryParseRgbaHex(rgbaHex, out r, out g, out b, out a)) return;
                int pct = (int)Math.Round(a / 2.55);
                TaskbarStyleSpec spec = CreateTaskbarSpecCore(r, g, b, pct, a, IsLiquidMaterial(snap), snap.BorderMode);
                ApplyTaskbarSpecInternal(spec, isDraft);
            });
        }

        public static void SyncTranslucentTB(string rgbaHex)
        {
            byte r, g, b, a;
            if (!TryParseRgbaHex(rgbaHex, out r, out g, out b, out a)) return;
            ThemeSettings snap = (_lastSyncedTheme != null) ? _lastSyncedTheme : ThemeSettings.CreateDefault();
            int pct = (int)Math.Round(a / 2.55);
            TaskbarStyleSpec spec = CreateTaskbarSpecCore(r, g, b, pct, a, IsLiquidMaterial(snap), snap.BorderMode);
            ApplyTaskbarSpecInternal(spec, false);
        }

        public static void RestoreTaskbar(bool restoreTtbBackup, bool broadcast)
        {
            Interlocked.Increment(ref _tbSyncSeq);
            lock (_tbSyncLock)
            {
                StopSwcaKeepAlive(true);
                RestoreWin11RegistryBackup(broadcast);
                if (restoreTtbBackup && File.Exists(TtbBackupPath))
                {
                    try
                    {
                        string orig = File.ReadAllText(TtbBackupPath, Encoding.UTF8);
                        List<string> paths = FindAllTranslucentTBSettingsPaths();
                        if (paths.Count > 0)
                        {
                            File.WriteAllText(paths[0], orig, new UTF8Encoding(false));
                        }
                        File.Delete(TtbBackupPath);
                    }
                    catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
                }
                ClearTaskbarFingerprint();
            }
        }

        public static void RestoreTaskbarAsync(bool restoreTtbBackup)
        {
            ThreadPool.QueueUserWorkItem(delegate { RestoreTaskbar(restoreTtbBackup, true); });
        }
    }
}
