using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace GlassDesk
{
    /// <summary>
    /// Safe, transparent, non-elevated memory optimization service implementing two strictly controlled tiers:
    /// 1) Light (Default): frees GlassDesk's own idle caches, unused sprites/brushes &amp; runs managed GC (NEVER touches external apps).
    /// 2) Standard (Opt-in per process): trims working set (`EmptyWorkingSet`) ONLY for background applications explicitly selected by the user.
    /// Deep system-wide Standby List clearing is intentionally deferred pending independent benefit/compatibility verification.
    /// Enforces a 60-second anti-spam cooldown, forbids default auto-cleaning, and tracks 30-second post-optimization memory rebound.
    /// </summary>
    public sealed class MemoryOptimizerService
    {
        public const int CooldownSeconds = 60;
        public const int ReboundCheckDelaySeconds = 30;

        private const uint PROCESS_SET_QUOTA = 0x0100u;
        private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000u;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint dwDesiredAccess, [MarshalAs(UnmanagedType.Bool)] bool bInheritHandle, int dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("psapi.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EmptyWorkingSet(IntPtr hProcess);

        private static readonly HashSet<string> ProtectedProcessNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "System", "Idle", "Registry", "smss", "csrss", "wininit", "services", "lsass", "svchost",
            "dwm", "audiodg", "Memory Compression", "fontdrvhost", "winlogon", "sihost", "explorer",
            "MsMpEng", "NisSrv", "SecurityHealthService", "SearchIndexer", "WmiPrvSE"
        };

        private readonly object _lock = new object();
        private readonly MemorySampler _memory = new MemorySampler();
        private DateTime _lastOptimizeUtc = DateTime.MinValue;
        private ulong _lastBeforeAvail = 0UL;
        private ulong _lastAfterAvail = 0UL;
        private bool _hasPendingRebound = false;

        public static bool IsProtectedProcessName(string processName)
        {
            if (string.IsNullOrWhiteSpace(processName)) return true;
            return ProtectedProcessNames.Contains(processName.Trim());
        }

        /// <summary>
        /// Pure deterministic cooldown check (60s window). Directly unit-testable!
        /// </summary>
        public static int ComputeRemainingCooldownSeconds(DateTime lastRunUtc, DateTime nowUtc, int cooldownSec)
        {
            if (lastRunUtc == DateTime.MinValue) return 0;
            double elapsed = (nowUtc - lastRunUtc).TotalSeconds;
            if (elapsed < 0.0) return 0;
            if (elapsed >= cooldownSec) return 0;
            return (int)Math.Ceiling(cooldownSec - elapsed);
        }

        /// <summary>
        /// Pure deterministic 30-second memory rebound calculation. Directly unit-testable!
        /// </summary>
        public static MemoryReboundSnapshot ComputeRebound(
            ulong beforeAvailBytes,
            ulong afterOptimizeAvailBytes,
            ulong afterReboundAvailBytes,
            int elapsedSeconds)
        {
            long immediateGain = (long)afterOptimizeAvailBytes - (long)beforeAvailBytes;
            long netGain = (long)afterReboundAvailBytes - (long)beforeAvailBytes;
            double reboundRatio = 0.0;
            if (immediateGain > 0L)
            {
                long reclaimed = immediateGain - netGain;
                if (reclaimed > 0L)
                {
                    reboundRatio = Math.Round(Math.Min(100.0, ((double)reclaimed / (double)immediateGain) * 100.0), 1);
                }
            }
            return new MemoryReboundSnapshot
            {
                ElapsedSeconds = elapsedSeconds,
                BeforeAvailableBytes = beforeAvailBytes,
                AfterOptimizeAvailableBytes = afterOptimizeAvailBytes,
                AfterReboundAvailableBytes = afterReboundAvailBytes,
                ImmediateGainBytes = immediateGain,
                NetAvailableGainBytes = netGain,
                ReboundRatioPercent = reboundRatio
            };
        }

        public int GetCooldownRemainingSeconds(DateTime nowUtc)
        {
            lock (_lock)
            {
                return ComputeRemainingCooldownSeconds(_lastOptimizeUtc, nowUtc, CooldownSeconds);
            }
        }

        /// <summary>
        /// Lists user-accessible non-protected background processes (>= 20 MB WorkingSet) so the user can
        /// explicitly select which background apps to trim in Standard Optimize mode.
        /// </summary>
        public List<ProcessUsageEntry> ListStandardOptimizeCandidates(int maxCount)
        {
            int cap = Math.Max(5, Math.Min(40, maxCount));
            List<ProcessUsageEntry> list = new List<ProcessUsageEntry>();
            int selfPid = 0;
            try { selfPid = Process.GetCurrentProcess().Id; } catch (Exception _swEx) { AppLog.Swallow(_swEx, "MemoryOptimizer"); }

            Process[] procs = null;
            try
            {
                procs = Process.GetProcesses();
                for (int i = 0; i < procs.Length; i++)
                {
                    Process p = procs[i];
                    try
                    {
                        int pid = p.Id;
                        if (pid <= 4 || pid == selfPid) continue;
                        string name = p.ProcessName;
                        if (IsProtectedProcessName(name)) continue;
                        long ws = p.WorkingSet64;
                        if (ws < 20L * 1024L * 1024L) continue;

                        IntPtr h = OpenProcess(PROCESS_SET_QUOTA | PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
                        if (h == IntPtr.Zero) continue;
                        CloseHandle(h);

                        list.Add(new ProcessUsageEntry
                        {
                            Pid = pid,
                            Name = name,
                            WorkingSetBytes = (ulong)ws,
                            CanTrim = true
                        });
                    }
                    catch (Exception _swEx)
                    {
                        AppLog.Swallow(_swEx, "MemoryOptimizer.Enum");
                    }
                }
            }
            catch (Exception _swEx)
            {
                AppLog.Swallow(_swEx, "MemoryOptimizer.EnumAll");
            }
            finally
            {
                if (procs != null)
                {
                    for (int i = 0; i < procs.Length; i++)
                    {
                        try { procs[i].Dispose(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "MemoryOptimizer.Dispose"); }
                    }
                }
            }

            list.Sort(delegate(ProcessUsageEntry a, ProcessUsageEntry b) { return b.WorkingSetBytes.CompareTo(a.WorkingSetBytes); });
            if (list.Count > cap) list.RemoveRange(cap, list.Count - cap);
            return list;
        }

        /// <summary>
        /// Light Optimize (Default): frees ONLY GlassDesk's own idle caches, unused images/brushes,
        /// managed heap garbage, and trims GlassDesk's own working set. Zero impact on external apps or games.
        /// </summary>
        public MemoryOptimizeResult RunLightOptimize(Action trimOwnCachesCallback, DateTime nowUtc)
        {
            lock (_lock)
            {
                int rem = ComputeRemainingCooldownSeconds(_lastOptimizeUtc, nowUtc, CooldownSeconds);
                if (rem > 0)
                {
                    return new MemoryOptimizeResult
                    {
                        Mode = MemoryOptimizeMode.Light,
                        Succeeded = false,
                        BlockedByCooldown = true,
                        CooldownRemainingSeconds = rem,
                        TimestampUtc = nowUtc
                    };
                }
            }

            ulong beforeTotal, beforeAvail, beforeUsed;
            double beforePct;
            _memory.TrySample(out beforeTotal, out beforeAvail, out beforeUsed, out beforePct);

            try
            {
                if (trimOwnCachesCallback != null)
                {
                    trimOwnCachesCallback();
                }
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true);
                GC.WaitForPendingFinalizers();
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true);
                try { EmptyWorkingSet(GetCurrentProcess()); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "MemoryOptimizer.SelfTrim"); }
            }
            catch (Exception ex)
            {
                AppLog.Swallow(ex, "MemoryOptimizer.Light");
                return new MemoryOptimizeResult
                {
                    Mode = MemoryOptimizeMode.Light,
                    Succeeded = false,
                    TimestampUtc = nowUtc,
                    ErrorMessage = ex.Message
                };
            }

            ulong afterTotal, afterAvail, afterUsed;
            double afterPct;
            _memory.TrySample(out afterTotal, out afterAvail, out afterUsed, out afterPct);

            lock (_lock)
            {
                _lastOptimizeUtc = nowUtc;
                _lastBeforeAvail = beforeAvail;
                _lastAfterAvail = afterAvail;
                _hasPendingRebound = true;
            }

            return new MemoryOptimizeResult
            {
                Mode = MemoryOptimizeMode.Light,
                Succeeded = true,
                TimestampUtc = nowUtc,
                BeforeAvailableBytes = beforeAvail,
                AfterAvailableBytes = afterAvail,
                AvailableGainBytes = (long)afterAvail - (long)beforeAvail,
                BeforeUsedPercent = beforePct,
                AfterUsedPercent = afterPct,
                TrimmedProcessCount = 1,
                SkippedProcessCount = 0,
                ClearedCacheNote = "GlassDesk"
            };
        }

        /// <summary>
        /// Standard Optimize: trims working sets ONLY for the specific background process IDs chosen by the user,
        /// plus releases GlassDesk's own idle caches. Skips protected system processes &amp; inaccessible handles safely.
        /// </summary>
        public MemoryOptimizeResult RunStandardOptimize(IList<int> selectedPids, Action trimOwnCachesCallback, DateTime nowUtc)
        {
            lock (_lock)
            {
                int rem = ComputeRemainingCooldownSeconds(_lastOptimizeUtc, nowUtc, CooldownSeconds);
                if (rem > 0)
                {
                    return new MemoryOptimizeResult
                    {
                        Mode = MemoryOptimizeMode.Standard,
                        Succeeded = false,
                        BlockedByCooldown = true,
                        CooldownRemainingSeconds = rem,
                        TimestampUtc = nowUtc
                    };
                }
            }

            ulong beforeTotal, beforeAvail, beforeUsed;
            double beforePct;
            _memory.TrySample(out beforeTotal, out beforeAvail, out beforeUsed, out beforePct);

            int trimmed = 0;
            int skipped = 0;
            int selfPid = 0;
            try { selfPid = Process.GetCurrentProcess().Id; } catch (Exception _swEx) { AppLog.Swallow(_swEx, "MemoryOptimizer"); }

            try
            {
                if (trimOwnCachesCallback != null) trimOwnCachesCallback();
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true);

                if (selectedPids != null)
                {
                    HashSet<int> unique = new HashSet<int>();
                    for (int i = 0; i < selectedPids.Count; i++)
                    {
                        int pid = selectedPids[i];
                        if (pid <= 4 || pid == selfPid || !unique.Add(pid)) continue;
                        if (TryTrimSingleProcess(pid)) trimmed++;
                        else skipped++;
                    }
                }
                try { EmptyWorkingSet(GetCurrentProcess()); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "MemoryOptimizer.SelfTrim"); }
            }
            catch (Exception ex)
            {
                AppLog.Swallow(ex, "MemoryOptimizer.Standard");
                return new MemoryOptimizeResult
                {
                    Mode = MemoryOptimizeMode.Standard,
                    Succeeded = false,
                    TimestampUtc = nowUtc,
                    ErrorMessage = ex.Message
                };
            }

            ulong afterTotal, afterAvail, afterUsed;
            double afterPct;
            _memory.TrySample(out afterTotal, out afterAvail, out afterUsed, out afterPct);

            lock (_lock)
            {
                _lastOptimizeUtc = nowUtc;
                _lastBeforeAvail = beforeAvail;
                _lastAfterAvail = afterAvail;
                _hasPendingRebound = true;
            }

            return new MemoryOptimizeResult
            {
                Mode = MemoryOptimizeMode.Standard,
                Succeeded = true,
                TimestampUtc = nowUtc,
                BeforeAvailableBytes = beforeAvail,
                AfterAvailableBytes = afterAvail,
                AvailableGainBytes = (long)afterAvail - (long)beforeAvail,
                BeforeUsedPercent = beforePct,
                AfterUsedPercent = afterPct,
                TrimmedProcessCount = trimmed,
                SkippedProcessCount = skipped,
                ClearedCacheNote = "Selected"
            };
        }

        private static bool TryTrimSingleProcess(int pid)
        {
            IntPtr h = IntPtr.Zero;
            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    if (IsProtectedProcessName(p.ProcessName)) return false;
                }
                h = OpenProcess(PROCESS_SET_QUOTA | PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
                if (h == IntPtr.Zero) return false;
                return EmptyWorkingSet(h);
            }
            catch (Exception _swEx)
            {
                AppLog.Swallow(_swEx, "MemoryOptimizer.TrimOne");
                return false;
            }
            finally
            {
                if (h != IntPtr.Zero) CloseHandle(h);
            }
        }

        /// <summary>
        /// Evaluates 30-second post-optimization memory rebound so the user sees realistic net available memory retention.
        /// </summary>
        public MemoryReboundSnapshot EvaluatePendingRebound(DateTime nowUtc)
        {
            ulong beforeAvail, afterAvail;
            int elapsedSec;
            lock (_lock)
            {
                if (!_hasPendingRebound) return null;
                beforeAvail = _lastBeforeAvail;
                afterAvail = _lastAfterAvail;
                elapsedSec = (int)Math.Max(1.0, Math.Round((nowUtc - _lastOptimizeUtc).TotalSeconds));
                _hasPendingRebound = false;
            }

            ulong curTotal, curAvail, curUsed;
            double curPct;
            if (!_memory.TrySample(out curTotal, out curAvail, out curUsed, out curPct)) return null;
            return ComputeRebound(beforeAvail, afterAvail, curAvail, elapsedSec);
        }
    }
}
