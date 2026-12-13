using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using GlassDesk;

namespace GlassDeskTests
{
    internal static partial class Program
    {
        [DllImport("user32.dll", EntryPoint = "GetGuiResources")]
        private static extern uint GetSysMonGuiResources(IntPtr hProcess, uint uiFlags);

        private static void RunSystemMonitorTests(string sandbox, bool includeStress)
        {
            Run("SM1_CpuKernelIncludesIdleAndMemoryMetrics", delegate
            {
                // Kernel (80) ALREADY includes Idle (70) -> total = 80 + 20 = 100, busy = 100 - 70 = 30 -> 30.0% (NOT 10%!)
                double cpu30 = CpuSampler.ComputeCpuPercent(1000, 2000, 500, 1070, 2080, 520);
                Assert(Math.Abs(cpu30 - 30.0) < 0.05, "expected 30.0% CPU (kernel includes idle), got " + cpu30);

                // 100% idle -> dIdle == dKernel, dUser == 0 -> 0%
                double cpu0 = CpuSampler.ComputeCpuPercent(100, 100, 50, 200, 200, 50);
                Assert(cpu0 == 0.0, "100% idle must be 0%, got " + cpu0);

                // 100% busy -> dIdle == 0 -> 100%
                double cpu100 = CpuSampler.ComputeCpuPercent(100, 200, 50, 100, 250, 100);
                Assert(cpu100 == 100.0, "0 idle must be 100%, got " + cpu100);

                // MemorySampler math
                ulong used;
                double pct;
                MemorySampler.ComputeMemoryMetrics(16UL * 1073741824UL, 4UL * 1073741824UL, out used, out pct);
                Assert(used == 12UL * 1073741824UL && Math.Abs(pct - 75.0) < 0.05, "expected 12 GB / 75%, got " + pct);
                Assert(MemorySampler.FormatBytes(12UL * 1073741824UL) == "12.0 GB", "FormatBytes GB mismatch");
                Assert(MemorySampler.FormatSignedDeltaBytes(1288490189L) == "1.20 GB", "FormatSignedDeltaBytes GB mismatch");
            });

            Run("SM2_GpuLuidPhysEngAggregationAndMultiGpuSelection", delegate
            {
                int pid, phys, eng;
                string luid, engType;
                bool ok = GpuSampler.ParseGpuEngineInstanceName(
                    "pid_10528_luid_0x00000000_0x0000F8E6_phys_0_eng_10_engtype_Copy",
                    out pid, out luid, out phys, out eng, out engType);
                Assert(ok && pid == 10528 && luid == "luid_0x00000000_0x0000f8e6" && phys == 0 && eng == 10 && engType == "Copy",
                    "PDH GPU Engine instance parse failed");

                // Critical anti-inflation check:
                // - PID 100 (25%) + PID 200 (30%) on SAME node (phys_0, eng_0, 3D) => sums to 55%!
                // - PID 300 (40%) on Copy eng_3 + PID 400 (35%) on Copy eng_10 (DIFFERENT physical engines!) => MUST NOT sum to 75%!
                // - Overall GPU utilization = max(55, 40, 35) = 55.0%!
                List<GpuEngineSample> samples = new List<GpuEngineSample>
                {
                    new GpuEngineSample { Pid = 100, LuidKey = "luid_a", PhysIndex = 0, EngIndex = 0, EngType = "3D", Utilization = 25.0 },
                    new GpuEngineSample { Pid = 200, LuidKey = "luid_a", PhysIndex = 0, EngIndex = 0, EngType = "3D", Utilization = 30.0 },
                    new GpuEngineSample { Pid = 300, LuidKey = "luid_a", PhysIndex = 0, EngIndex = 3, EngType = "Copy", Utilization = 40.0 },
                    new GpuEngineSample { Pid = 400, LuidKey = "luid_a", PhysIndex = 0, EngIndex = 10, EngType = "Copy", Utilization = 35.0 },
                    new GpuEngineSample { Pid = 500, LuidKey = "luid_b", PhysIndex = 0, EngIndex = 0, EngType = "3D", Utilization = 12.0 }
                };
                Dictionary<string, double> maxByLuid;
                Dictionary<string, string> engByLuid;
                Dictionary<int, double> maxByPid;
                GpuSampler.AggregateGpuEngines(samples, out maxByLuid, out engByLuid, out maxByPid);

                Assert(Math.Abs(maxByLuid["luid_a"] - 55.0) < 0.05, "GPU LUID A expected 55.0% (busiest engine), got " + maxByLuid["luid_a"]);
                Assert(engByLuid["luid_a"] == "3D", "GPU LUID A busiest engine expected 3D");
                Assert(Math.Abs(maxByLuid["luid_b"] - 12.0) < 0.05, "GPU LUID B expected 12.0%");
                Assert(Math.Abs(maxByPid[300] - 40.0) < 0.05, "PID 300 GPU util expected 40.0%");

                // Multi-GPU selection (auto / discrete / integrated) + classification
                Assert(GpuSampler.ClassifyAdapterKind(0x10DEu, 8UL * 1073741824UL, 8UL * 1073741824UL) == GpuAdapterKind.Discrete, "RTX 8GB must classify as Discrete");
                Assert(GpuSampler.ClassifyAdapterKind(0x8086u, 128UL * 1048576UL, 8UL * 1073741824UL) == GpuAdapterKind.Integrated, "Intel 128MB must classify as Integrated");

                List<GpuAdapterMetrics> adapters = new List<GpuAdapterMetrics>
                {
                    new GpuAdapterMetrics { LuidKey = "luid_i", Name = "Intel UHD", Kind = GpuAdapterKind.Integrated, UtilizationPercent = 18.0, DedicatedTotalBytes = 128UL * 1048576UL },
                    new GpuAdapterMetrics { LuidKey = "luid_d", Name = "RTX 4060", Kind = GpuAdapterKind.Discrete, UtilizationPercent = 4.0, DedicatedTotalBytes = 8UL * 1073741824UL }
                };
                Assert(GpuSampler.SelectPrimaryGpu(adapters, "auto").LuidKey == "luid_i", "auto must select busiest active GPU");
                Assert(GpuSampler.SelectPrimaryGpu(adapters, "discrete").LuidKey == "luid_d", "discrete mode must pick dGPU");
                Assert(GpuSampler.SelectPrimaryGpu(adapters, "integrated").LuidKey == "luid_i", "integrated mode must pick iGPU");
            });

            Run("SM3_HysteresisAlertsRingBufferAndAdaptiveIntervals", delegate
            {
                // Fixed-capacity 60-slot ring buffer
                MetricsHistory hist = new MetricsHistory(60);
                for (int i = 0; i < 150; i++)
                {
                    hist.Push(i % 100, (i * 2) % 100, (i * 3) % 100, 50.0);
                }
                Assert(hist.Count == 60 && hist.Capacity == 60, "ring buffer must stay fixed at 60");
                double[] c = new double[60], g = new double[60], m = new double[60], v = new double[60];
                int copied = hist.CopyChronological(c, g, m, v);
                Assert(copied == 60 && Math.Abs(c[0] - 90.0) < 0.01 && Math.Abs(c[59] - 49.0) < 0.01, "ring buffer chronological ordering broken");

                // Hysteresis alert state machine: sustained 3 samples to enter, lower exit threshold to prevent flicker
                MetricAlertTracker tr = new MetricAlertTracker(75.0, 65.0, 90.0, 82.0, 3);
                Assert(tr.Update(78.0) == MetricAlertLevel.Normal, "1st high sample must stay Normal");
                Assert(tr.Update(79.0) == MetricAlertLevel.Normal, "2nd high sample must stay Normal");
                Assert(tr.Update(76.0) == MetricAlertLevel.Warning, "3rd sustained sample must enter Warning");
                Assert(tr.Update(70.0) == MetricAlertLevel.Warning, "70% > 65% exit threshold must hold Warning (anti-flicker)");
                Assert(tr.Update(65.0) == MetricAlertLevel.Normal, "65% <= WarnExit must return Normal");

                Assert(tr.Update(92.0) == MetricAlertLevel.Normal, "1st crit sample");
                Assert(tr.Update(93.0) == MetricAlertLevel.Normal, "2nd crit sample");
                Assert(tr.Update(91.0) == MetricAlertLevel.Critical, "3rd sustained crit sample must enter Critical");
                Assert(tr.Update(85.0) == MetricAlertLevel.Critical, "85% > 82% exit threshold must hold Critical");
                Assert(tr.Update(82.0) == MetricAlertLevel.Warning, "82% <= CritExit must step down to Warning");

                // Adaptive intervals
                Assert(SystemMetricsService.ComputeSamplingInterval(false, true, false, false, false) == TimeSpan.Zero, "hidden must pause (0)");
                Assert(SystemMetricsService.ComputeSamplingInterval(true, false, false, false, false) == TimeSpan.Zero, "disabled must pause (0)");
                Assert(SystemMetricsService.ComputeSamplingInterval(true, true, true, false, false) == TimeSpan.Zero, "locked/suppressed must pause (0)");
                Assert(SystemMetricsService.ComputeSamplingInterval(true, true, false, true, false) == TimeSpan.FromSeconds(3.0), "compact must be 3s");
                Assert(SystemMetricsService.ComputeSamplingInterval(true, true, false, false, false) == TimeSpan.FromSeconds(2.0), "expanded idle must be 2s");
                Assert(SystemMetricsService.ComputeSamplingInterval(true, true, false, false, true) == TimeSpan.FromSeconds(1.0), "expanded interactive must be 1s");
            });

            Run("SM4_MemoryOptimizerCooldownReboundAndProtectedGuard", delegate
            {
                Assert(MemoryOptimizerService.IsProtectedProcessName("System"), "System must be protected");
                Assert(MemoryOptimizerService.IsProtectedProcessName("dwm"), "dwm must be protected");
                Assert(MemoryOptimizerService.IsProtectedProcessName("explorer"), "explorer must be protected");
                Assert(!MemoryOptimizerService.IsProtectedProcessName("notepad"), "regular user app should be eligible");

                // 60s cooldown enforcement
                DateTime t0 = new DateTime(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);
                MemoryOptimizerService opt = new MemoryOptimizerService();
                bool trimCalled = false;
                MemoryOptimizeResult r1 = opt.RunLightOptimize(delegate { trimCalled = true; }, t0);
                Assert(r1.Succeeded && !r1.BlockedByCooldown && trimCalled, "first Light optimize must succeed");

                MemoryOptimizeResult r2 = opt.RunLightOptimize(delegate { }, t0.AddSeconds(15));
                Assert(!r2.Succeeded && r2.BlockedByCooldown && r2.CooldownRemainingSeconds == 45,
                    "second call within 60s must be blocked with 45s remaining, got " + r2.CooldownRemainingSeconds);

                MemoryOptimizeResult r3 = opt.RunLightOptimize(delegate { }, t0.AddSeconds(61));
                Assert(r3.Succeeded && !r3.BlockedByCooldown, "call after 60s cooldown must succeed");

                // 30s rebound math
                MemoryReboundSnapshot rb = MemoryOptimizerService.ComputeRebound(
                    4UL * 1073741824UL,
                    5UL * 1073741824UL + 214748365UL, // +1.2 GB immediate
                    4UL * 1073741824UL + 966367642UL, // +0.9 GB after 30s -> 25% rebound
                    30);
                Assert(rb.NetAvailableGainBytes > 900000000L && Math.Abs(rb.ReboundRatioPercent - 25.0) < 0.5,
                    "rebound ratio expected ~25%, got " + rb.ReboundRatioPercent);
            });

            Run("SM5_WidgetHiddenZeroSamplesConfigRoundTripAndThemes", delegate
            {
                // 1) Config persistence round-trip
                GlassDeskConfig cfg = GlassDeskConfig.CreateDefault();
                cfg.SystemMonitorWidget.Enabled = true;
                cfg.SystemMonitorWidget.GpuSelectionMode = "discrete";
                cfg.SystemMonitorWidget.ShowSparklines = false;
                cfg.SystemMonitorWidget.ShowVram = true;
                cfg.SystemMonitorWidget.SmartAlertsEnabled = false;
                cfg.SystemMonitorWidget.CompactMode = true;
                string err;
                Assert(AppDataStore.TrySave(cfg, out err), "SystemMonitor config save failed: " + err);
                GlassDeskConfig loaded = AppDataStore.Load();
                Assert(loaded.SystemMonitorWidget != null
                    && loaded.SystemMonitorWidget.GpuSelectionMode == "discrete"
                    && !loaded.SystemMonitorWidget.ShowSparklines
                    && loaded.SystemMonitorWidget.ShowVram
                    && !loaded.SystemMonitorWidget.SmartAlertsEnabled
                    && loaded.SystemMonitorWidget.CompactMode, "SystemMonitor config round-trip mismatch");

                // 2) Hidden widget MUST perform 0 background samples and release FrameClock
                int fcBefore = FrameClock.ActiveCount;
                GlassDeskHost host = IsolatedHost(Path.Combine(sandbox, "sysmon-hidden"));
                host.Config.SystemMonitorWidget.Enabled = false;
                SystemMonitorWidgetWindow win = new SystemMonitorWidgetWindow(host);
                try
                {
                    Pump(350);
                    Assert(win.MetricsService.TotalSampleCount == 0,
                        "hidden SystemMonitor widget must perform 0 samples, got " + win.MetricsService.TotalSampleCount);

                    // 3) Theme compatibility across Ocean, Starry, BTTH, and Frosted + Compact mode
                    ShowIsolated(win);
                    string[] themes = new string[] { "none", "ocean", "starry", "btth" };
                    for (int i = 0; i < themes.Length; i++)
                    {
                        host.Config.Festival.Enabled = (themes[i] != "none");
                        host.Config.Festival.Mode = themes[i];
                        FestivalEngine.ActiveSettings = host.Config.Festival;
                        win.ApplyTheme(false);
                        Pump(25);
                    }
                    win.SetCompactMode(true);
                    Pump(20);
                    win.SetCompactMode(false);
                    Pump(20);
                    win.Hide();
                    Pump(40);
                    long countAfterHide = win.MetricsService.TotalSampleCount;
                    Pump(260);
                    Assert(win.MetricsService.TotalSampleCount == countAfterHide, "samples continued after Hide()");
                }
                finally
                {
                    win.ForceClose();
                }
                Pump(30);
                Assert(FrameClock.ActiveCount == fcBefore, "SystemMonitor leaked FrameClock subscription");
            });

            if (includeStress)
            {
                Run("SM6_WidgetOpenClose100CyclesLeakCheck", delegate
                {
                    int fcBefore = FrameClock.ActiveCount;
                    GlassDeskHost host = IsolatedHost(Path.Combine(sandbox, "sysmon-100"));
                    host.Config.SystemMonitorWidget.Enabled = true;
                    Process me = Process.GetCurrentProcess();
                    uint gdiStart = 0, userStart = 0;
                    long privStart = 0;

                    for (int cycle = 1; cycle <= 100; cycle++)
                    {
                        SystemMonitorWidgetWindow w = new SystemMonitorWidgetWindow(host);
                        try
                        {
                            ShowIsolated(w);
                            w.ApplyTheme(false);
                            w.ApplyLanguage();
                            w.Hide();
                        }
                        finally
                        {
                            w.ForceClose();
                        }
                        if (cycle == 20 || cycle == 50 || cycle == 75 || cycle == 100)
                        {
                            Pump(25);
                            GC.Collect();
                            GC.WaitForPendingFinalizers();
                            me.Refresh();
                            uint gdi = GetSysMonGuiResources(me.Handle, 0);
                            uint user = GetSysMonGuiResources(me.Handle, 1);
                            long privMiB = me.PrivateMemorySize64 / (1024 * 1024);
                            Console.WriteLine("SystemMonitor cycles=" + cycle + " GDI=" + gdi + " USER=" + user + " private_MiB=" + privMiB);
                            if (cycle == 20) { gdiStart = gdi; userStart = user; privStart = privMiB; }
                            if (cycle == 100)
                            {
                                Assert(gdi <= gdiStart + 25, "GDI handle growth across 100 cycles: " + gdiStart + " -> " + gdi);
                                Assert(user <= userStart + 25, "USER handle growth across 100 cycles: " + userStart + " -> " + user);
                                Assert(privMiB <= privStart + 30, "Private memory growth across 100 cycles: " + privStart + " -> " + privMiB + " MiB");
                            }
                        }
                    }
                    Pump(30);
                    Assert(FrameClock.ActiveCount == fcBefore, "FrameClock leaked after 100 cycles");
                });
            }
        }
    }
}
