using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace GlassDesk
{
    /// <summary>
    /// Hysteresis alert tracker preventing indicator color flickering around thresholds:
    /// - Enters Warning only after `RequiredSustainedSamples` consecutive readings >= WarnEnter (75%).
    /// - Exits Warning only after falling <= WarnExit (65%).
    /// - Enters Critical only after `RequiredSustainedSamples` consecutive readings >= CritEnter (90%).
    /// - Exits Critical only after falling <= CritExit (82%).
    /// Pure deterministic state machine — directly unit-testable!
    /// </summary>
    public sealed class MetricAlertTracker
    {
        public readonly double WarnEnter;
        public readonly double WarnExit;
        public readonly double CritEnter;
        public readonly double CritExit;
        public readonly int RequiredSustainedSamples;

        private MetricAlertLevel _level = MetricAlertLevel.Normal;
        private int _warnStreak = 0;
        private int _critStreak = 0;

        public MetricAlertLevel Level { get { return _level; } }

        public MetricAlertTracker()
            : this(75.0, 65.0, 90.0, 82.0, 3)
        {
        }

        public MetricAlertTracker(double warnEnter, double warnExit, double critEnter, double critExit, int requiredSustainedSamples)
        {
            WarnEnter = warnEnter;
            WarnExit = warnExit;
            CritEnter = critEnter;
            CritExit = critExit;
            RequiredSustainedSamples = Math.Max(1, requiredSustainedSamples);
        }

        public void Reset()
        {
            _level = MetricAlertLevel.Normal;
            _warnStreak = 0;
            _critStreak = 0;
        }

        public MetricAlertLevel Update(double percent)
        {
            if (percent < 0.0 || double.IsNaN(percent))
            {
                _warnStreak = 0;
                _critStreak = 0;
                _level = MetricAlertLevel.Normal;
                return _level;
            }

            if (percent >= CritEnter) _critStreak++;
            else _critStreak = 0;

            if (percent >= WarnEnter) _warnStreak++;
            else _warnStreak = 0;

            if (_level == MetricAlertLevel.Normal)
            {
                if (_critStreak >= RequiredSustainedSamples) _level = MetricAlertLevel.Critical;
                else if (_warnStreak >= RequiredSustainedSamples) _level = MetricAlertLevel.Warning;
            }
            else if (_level == MetricAlertLevel.Warning)
            {
                if (_critStreak >= RequiredSustainedSamples) _level = MetricAlertLevel.Critical;
                else if (percent <= WarnExit) _level = MetricAlertLevel.Normal;
            }
            else // Critical
            {
                if (percent <= WarnExit) _level = MetricAlertLevel.Normal;
                else if (percent <= CritExit) _level = MetricAlertLevel.Warning;
            }
            return _level;
        }
    }

    /// <summary>
    /// Coordinated, zero-WPF system resource monitoring service for CPU, GPU/VRAM, and physical RAM.
    /// - Single-flight background ThreadPool execution (never spawns a dedicated long-lived thread and never piles up tasks).
    /// - Adaptive polling cadence helper: 2s normal, 1s expanded-interactive, 3s compact, paused when hidden/locked/suppressed.
    /// - Fixed-capacity 60-slot ring buffer history, hysteresis alert state machines, sustained smart reminder,
    ///   and on-demand Top-5 process leaderboard query.
    /// </summary>
    public sealed class SystemMetricsService : IDisposable
    {
        private readonly object _lock = new object();
        private readonly CpuSampler _cpu = new CpuSampler();
        private readonly MemorySampler _memory = new MemorySampler();
        private readonly GpuSampler _gpu = new GpuSampler();
        private readonly MetricsHistory _history = new MetricsHistory(MetricsHistory.DefaultCapacity);

        private readonly MetricAlertTracker _cpuAlert = new MetricAlertTracker();
        private readonly MetricAlertTracker _gpuAlert = new MetricAlertTracker();
        private readonly MetricAlertTracker _memAlert = new MetricAlertTracker();

        private int _inFlight = 0;
        private int _topQueryInFlight = 0;
        private long _totalSampleCount = 0;
        private SystemMetricsSnapshot _latest = SystemMetricsSnapshot.CreateEmpty(DateTime.MinValue);

        // Sustained smart reminder state (triggers after >= 15s sustained Critical with 180s cooldown)
        private DateTime _highLoadSinceUtc = DateTime.MinValue;
        private string _highLoadMetric = "";
        private DateTime _lastReminderUtc = DateTime.MinValue;

        // Cached per-PID CPU baselines used ONLY when Top-5 CPU panel is open
        private Dictionary<int, TimeSpan> _prevProcCpu = new Dictionary<int, TimeSpan>();
        private DateTime _prevProcCpuUtc = DateTime.MinValue;

        public MetricsHistory History { get { return _history; } }

        public long TotalSampleCount
        {
            get { return Interlocked.Read(ref _totalSampleCount); }
        }

        public SystemMetricsSnapshot LatestSnapshot
        {
            get { lock (_lock) { return _latest.Clone(); } }
        }

        /// <summary>
        /// Adaptive sampling interval policy:
        /// - Hidden / disabled / suppressed / locked -> Zero (paused, 0 samples!)
        /// - Compact collapsed -> 3s
        /// - Expanded &amp; interactive (hovered or Top-5 panel open) -> 1s
        /// - Expanded idle -> 2s
        /// Directly unit-testable!
        /// </summary>
        public static TimeSpan ComputeSamplingInterval(bool isVisible, bool isEnabled, bool isPausedOrSuppressed, bool isCompact, bool isInteractive)
        {
            if (!isVisible || !isEnabled || isPausedOrSuppressed) return TimeSpan.Zero;
            if (isCompact) return TimeSpan.FromSeconds(3.0);
            if (isInteractive) return TimeSpan.FromSeconds(1.0);
            return TimeSpan.FromSeconds(2.0);
        }

        /// <summary>
        /// Primes CPU baseline synchronously (sub-0.01 ms) so the first scheduled sample produces a real delta.
        /// </summary>
        public void PrimeBaseline()
        {
            double ignored;
            _cpu.TrySample(out ignored);
        }

        /// <summary>
        /// Suspends sampling and releases PDH GPU handles cleanly while hidden, locked, or suppressed.
        /// </summary>
        public void PauseAndReleaseResources()
        {
            _gpu.ReleaseQuery();
            lock (_lock)
            {
                _prevProcCpu.Clear();
                _prevProcCpuUtc = DateTime.MinValue;
            }
        }

        public void RefreshGpuCatalog()
        {
            _gpu.RefreshAdapterCatalog();
        }

        /// <summary>
        /// Executes one single-flight background sample on ThreadPool.
        /// If a previous sample is still running, silently skips to guarantee zero queue buildup.
        /// </summary>
        public bool RequestSampleAsync(string gpuSelectionMode, bool smartAlertsEnabled, Action<SystemMetricsSnapshot> onCompleted)
        {
            if (Interlocked.CompareExchange(ref _inFlight, 1, 0) != 0) return false;

            string mode = SystemMonitorWidgetSettings.NormalizeGpuSelectionMode(gpuSelectionMode);
            ThreadPool.QueueUserWorkItem(delegate
            {
                SystemMetricsSnapshot snap = null;
                try
                {
                    snap = SampleNowInternal(mode, smartAlertsEnabled, DateTime.UtcNow);
                }
                catch (Exception _swEx)
                {
                    AppLog.Swallow(_swEx, "SystemMetricsService");
                }
                finally
                {
                    Interlocked.Exchange(ref _inFlight, 0);
                }

                if (snap != null && onCompleted != null)
                {
                    try { onCompleted(snap); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SystemMetricsService"); }
                }
            });
            return true;
        }

        public SystemMetricsSnapshot SampleNowInternal(string gpuSelectionMode, bool smartAlertsEnabled, DateTime nowUtc)
        {
            SystemMetricsSnapshot snap = SystemMetricsSnapshot.CreateEmpty(nowUtc);

            double cpuPct;
            if (_cpu.TrySample(out cpuPct))
            {
                snap.CpuPercent = cpuPct;
            }

            ulong memTotal, memAvail, memUsed;
            double memPct;
            if (_memory.TrySample(out memTotal, out memAvail, out memUsed, out memPct))
            {
                snap.MemoryTotalBytes = memTotal;
                snap.MemoryAvailableBytes = memAvail;
                snap.MemoryUsedBytes = memUsed;
                snap.MemoryPercent = memPct;
            }

            GpuAdapterMetrics primaryGpu;
            List<GpuAdapterMetrics> allGpus;
            if (_gpu.TrySample(gpuSelectionMode, out primaryGpu, out allGpus))
            {
                snap.AllGpus = allGpus;
                if (primaryGpu != null)
                {
                    snap.GpuPercent = primaryGpu.UtilizationPercent;
                    snap.ActiveGpuName = primaryGpu.Name ?? "";
                    snap.ActiveGpuKind = primaryGpu.Kind;
                    snap.ActiveGpuLuid = primaryGpu.LuidKey ?? "";
                    snap.ActiveGpuBusiestEngine = primaryGpu.BusiestEngineName ?? "";
                    snap.VramUsedBytes = primaryGpu.DedicatedUsedBytes;
                    snap.VramTotalBytes = primaryGpu.DedicatedTotalBytes;
                    snap.VramPercent = primaryGpu.VramPercent;
                }
            }

            lock (_lock)
            {
                snap.CpuAlert = _cpuAlert.Update(snap.CpuPercent);
                snap.GpuAlert = _gpuAlert.Update(snap.GpuPercent);
                snap.MemoryAlert = _memAlert.Update(snap.MemoryPercent);

                EvaluateSmartReminderLocked(snap, smartAlertsEnabled, nowUtc);
                _history.Push(snap.CpuPercent, snap.GpuPercent, snap.MemoryPercent, snap.VramPercent);
                _latest = snap.Clone();
            }

            Interlocked.Increment(ref _totalSampleCount);
            return snap;
        }

        private void EvaluateSmartReminderLocked(SystemMetricsSnapshot snap, bool enabled, DateTime nowUtc)
        {
            snap.SmartReminderMetric = "";
            snap.SmartReminderPercent = 0.0;
            if (!enabled)
            {
                _highLoadSinceUtc = DateTime.MinValue;
                _highLoadMetric = "";
                return;
            }

            // Pick highest sustained critical metric (prefer memory -> cpu -> gpu)
            string candMetric = "";
            double candPct = 0.0;
            if (snap.MemoryAlert == MetricAlertLevel.Critical && snap.MemoryPercent >= 88.0) { candMetric = "memory"; candPct = snap.MemoryPercent; }
            else if (snap.CpuAlert == MetricAlertLevel.Critical && snap.CpuPercent >= 88.0) { candMetric = "cpu"; candPct = snap.CpuPercent; }
            else if (snap.GpuAlert == MetricAlertLevel.Critical && snap.GpuPercent >= 88.0) { candMetric = "gpu"; candPct = snap.GpuPercent; }

            if (string.IsNullOrEmpty(candMetric))
            {
                _highLoadSinceUtc = DateTime.MinValue;
                _highLoadMetric = "";
                return;
            }

            if (!string.Equals(_highLoadMetric, candMetric, StringComparison.Ordinal))
            {
                _highLoadMetric = candMetric;
                _highLoadSinceUtc = nowUtc;
                return;
            }

            bool sustained = (nowUtc - _highLoadSinceUtc).TotalSeconds >= 15.0;
            bool cooled = (_lastReminderUtc == DateTime.MinValue) || ((nowUtc - _lastReminderUtc).TotalSeconds >= 180.0);
            if (sustained && cooled)
            {
                snap.SmartReminderMetric = candMetric;
                snap.SmartReminderPercent = candPct;
                _lastReminderUtc = nowUtc;
            }
        }

        /// <summary>
        /// On-demand Top-5 process leaderboard query (runs ONLY when user clicks a metric row).
        /// Always disposes every Process handle deterministically in finally blocks.
        /// </summary>
        public bool QueryTopProcessesAsync(string metricKind, Action<List<ProcessUsageEntry>> onCompleted)
        {
            if (Interlocked.CompareExchange(ref _topQueryInFlight, 1, 0) != 0) return false;
            string kind = (metricKind ?? "memory").Trim().ToLowerInvariant();

            ThreadPool.QueueUserWorkItem(delegate
            {
                List<ProcessUsageEntry> result = new List<ProcessUsageEntry>();
                try
                {
                    result = QueryTopProcessesSync(kind, 5);
                }
                catch (Exception _swEx)
                {
                    AppLog.Swallow(_swEx, "SystemMetricsService.Top5");
                }
                finally
                {
                    Interlocked.Exchange(ref _topQueryInFlight, 0);
                }
                if (onCompleted != null)
                {
                    try { onCompleted(result); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SystemMetricsService.Top5"); }
                }
            });
            return true;
        }

        public List<ProcessUsageEntry> QueryTopProcessesSync(string metricKind, int maxCount)
        {
            int cap = Math.Max(1, Math.Min(20, maxCount));
            List<ProcessUsageEntry> rows = new List<ProcessUsageEntry>();
            string kind = (metricKind ?? "memory").Trim().ToLowerInvariant();
            Dictionary<int, double> gpuByPid = (kind == "gpu") ? _gpu.GetLastPidGpuUtilizationSnapshot() : null;

            Process[] procs = null;
            try
            {
                procs = Process.GetProcesses();
                if (kind == "cpu")
                {
                    rows = MeasureTopCpuProcesses(procs);
                }
                else
                {
                    for (int i = 0; i < procs.Length; i++)
                    {
                        Process p = procs[i];
                        try
                        {
                            int pid = p.Id;
                            if (pid <= 4) continue;
                            string name = p.ProcessName;
                            if (string.IsNullOrEmpty(name)) continue;

                            if (kind == "gpu")
                            {
                                double g;
                                if (gpuByPid == null || !gpuByPid.TryGetValue(pid, out g) || g <= 0.05) continue;
                                rows.Add(new ProcessUsageEntry
                                {
                                    Pid = pid,
                                    Name = name,
                                    GpuPercent = Math.Round(g, 1),
                                    WorkingSetBytes = (p.WorkingSet64 > 0L) ? (ulong)p.WorkingSet64 : 0UL
                                });
                            }
                            else
                            {
                                long ws = p.WorkingSet64;
                                if (ws <= 0L) continue;
                                rows.Add(new ProcessUsageEntry
                                {
                                    Pid = pid,
                                    Name = name,
                                    WorkingSetBytes = (ulong)ws
                                });
                            }
                        }
                        catch (Exception _swEx)
                        {
                            AppLog.Swallow(_swEx, "SystemMetricsService.TopProc");
                        }
                    }
                }
            }
            catch (Exception _swEx)
            {
                AppLog.Swallow(_swEx, "SystemMetricsService.TopProcs");
            }
            finally
            {
                if (procs != null)
                {
                    for (int i = 0; i < procs.Length; i++)
                    {
                        try { procs[i].Dispose(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SystemMetricsService.DisposeProc"); }
                    }
                }
            }

            if (kind == "cpu")
            {
                rows.Sort(delegate(ProcessUsageEntry a, ProcessUsageEntry b) { return b.CpuPercent.CompareTo(a.CpuPercent); });
            }
            else if (kind == "gpu")
            {
                rows.Sort(delegate(ProcessUsageEntry a, ProcessUsageEntry b) { return b.GpuPercent.CompareTo(a.GpuPercent); });
            }
            else
            {
                rows.Sort(delegate(ProcessUsageEntry a, ProcessUsageEntry b) { return b.WorkingSetBytes.CompareTo(a.WorkingSetBytes); });
            }

            if (rows.Count > cap) rows.RemoveRange(cap, rows.Count - cap);
            return rows;
        }

        private List<ProcessUsageEntry> MeasureTopCpuProcesses(Process[] procs)
        {
            List<ProcessUsageEntry> rows = new List<ProcessUsageEntry>();
            DateTime nowUtc = DateTime.UtcNow;
            Dictionary<int, TimeSpan> curTimes = new Dictionary<int, TimeSpan>();
            Dictionary<int, string> names = new Dictionary<int, string>();
            Dictionary<int, ulong> wss = new Dictionary<int, ulong>();

            for (int i = 0; i < procs.Length; i++)
            {
                Process p = procs[i];
                try
                {
                    if (p.Id <= 4) continue;
                    curTimes[p.Id] = p.TotalProcessorTime;
                    names[p.Id] = p.ProcessName;
                    wss[p.Id] = (p.WorkingSet64 > 0L) ? (ulong)p.WorkingSet64 : 0UL;
                }
                catch (Exception _swEx)
                {
                    AppLog.Swallow(_swEx, "SystemMetricsService.CpuProc");
                }
            }

            Dictionary<int, TimeSpan> prevMap;
            DateTime prevUtc;
            lock (_lock)
            {
                prevMap = _prevProcCpu;
                prevUtc = _prevProcCpuUtc;
                _prevProcCpu = curTimes;
                _prevProcCpuUtc = nowUtc;
            }

            double elapsedMs = (prevUtc == DateTime.MinValue) ? 0.0 : (nowUtc - prevUtc).TotalMilliseconds;
            if (elapsedMs < 150.0 || elapsedMs > 15000.0 || prevMap.Count == 0)
            {
                // First click priming: take a brief 220ms second reading on ThreadPool so user immediately sees real CPU Top-5
                Thread.Sleep(220);
                DateTime t2 = DateTime.UtcNow;
                double dMs = (t2 - nowUtc).TotalMilliseconds;
                if (dMs < 50.0) dMs = 50.0;
                double denom = dMs * Math.Max(1, Environment.ProcessorCount);

                Dictionary<int, TimeSpan> cur2 = new Dictionary<int, TimeSpan>();
                for (int i = 0; i < procs.Length; i++)
                {
                    Process p = procs[i];
                    try
                    {
                        if (p.Id <= 4) continue;
                        TimeSpan ts1;
                        if (!curTimes.TryGetValue(p.Id, out ts1)) continue;
                        TimeSpan ts2 = p.TotalProcessorTime;
                        cur2[p.Id] = ts2;
                        double dProcMs = (ts2 - ts1).TotalMilliseconds;
                        if (dProcMs < 0.0) continue;
                        double pct = Math.Min(100.0, (dProcMs / denom) * 100.0);
                        if (pct >= 0.05)
                        {
                            rows.Add(new ProcessUsageEntry
                            {
                                Pid = p.Id,
                                Name = names.ContainsKey(p.Id) ? names[p.Id] : p.ProcessName,
                                CpuPercent = Math.Round(pct, 1),
                                WorkingSetBytes = wss.ContainsKey(p.Id) ? wss[p.Id] : 0UL
                            });
                        }
                    }
                    catch (Exception _swEx)
                    {
                        AppLog.Swallow(_swEx, "SystemMetricsService.CpuProc2");
                    }
                }
                lock (_lock)
                {
                    _prevProcCpu = cur2;
                    _prevProcCpuUtc = t2;
                }
                return rows;
            }

            double normalDenom = elapsedMs * Math.Max(1, Environment.ProcessorCount);
            foreach (KeyValuePair<int, TimeSpan> kv in curTimes)
            {
                TimeSpan prevTs;
                if (!prevMap.TryGetValue(kv.Key, out prevTs)) continue;
                double dProcMs = (kv.Value - prevTs).TotalMilliseconds;
                if (dProcMs < 0.0) continue;
                double pct = Math.Min(100.0, (dProcMs / normalDenom) * 100.0);
                if (pct >= 0.05)
                {
                    rows.Add(new ProcessUsageEntry
                    {
                        Pid = kv.Key,
                        Name = names[kv.Key],
                        CpuPercent = Math.Round(pct, 1),
                        WorkingSetBytes = wss[kv.Key]
                    });
                }
            }
            return rows;
        }

        public void Dispose()
        {
            _gpu.Dispose();
            lock (_lock)
            {
                _prevProcCpu.Clear();
            }
        }
    }
}
