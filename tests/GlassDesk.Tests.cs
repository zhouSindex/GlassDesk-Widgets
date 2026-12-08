using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GlassDesk;

namespace GlassDeskTests
{
    internal static class Program
    {
        private static int _pass = 0;
        private static int _fail = 0;

        [STAThread]
        private static int Main()
        {
            string sandbox = Path.Combine(Path.GetTempPath(), "GlassDesk_UnitTests_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(sandbox);
            AppDataStore.DataDirOverride = sandbox;

            try
            {
                // ==================== GROUP A: DATA SAFETY ====================
                Run("A1_AtomicSaveAndBackup", delegate
                {
                    GlassDeskConfig c1 = GlassDeskConfig.CreateDefault();
                    c1.Performance.TargetFps = 60;
                    string err;
                    Assert(AppDataStore.TrySave(c1, out err), "first TrySave failed: " + err);
                    Assert(File.Exists(AppDataStore.ConfigPath), "config.json missing");

                    c1.Performance.TargetFps = 120;
                    Assert(AppDataStore.TrySave(c1, out err), "second TrySave failed: " + err);
                    Assert(File.Exists(AppDataStore.ConfigBackupPath), "config.json.bak missing");
                    Assert(Directory.GetFiles(sandbox, "*.tmp").Length == 0, "leftover .tmp file");

                    GlassDeskConfig loaded = AppDataStore.Load();
                    Assert(loaded.Performance.TargetFps == 120, "expected 120 fps, got " + loaded.Performance.TargetFps);
                });

                Run("A2_CorruptQuarantineAndBakFallback", delegate
                {
                    File.WriteAllText(AppDataStore.ConfigPath, "{ corrupted_json_truncated");
                    GlassDeskConfig recovered = AppDataStore.Load();
                    Assert(recovered != null && recovered.Performance.TargetFps == 60, "expected fallback to .bak (60 fps)");
                    string[] quarantined = Directory.GetFiles(sandbox, "config.corrupt.*.json");
                    Assert(quarantined.Length >= 1, "corrupt file was not quarantined");
                });

                Run("A4_RecoveryIndexAntiEmptyOverwrite", delegate
                {
                    GlassDeskConfig c = GlassDeskConfig.CreateDefault();
                    DockItemConfig item = new DockItemConfig();
                    item.Name = "SampleApp";
                    item.Path = Path.Combine(sandbox, "sample.lnk");
                    item.RemovedFromDesktop = true;
                    item.OriginalDesktopPath = @"C:\Users\Demo\Desktop\SampleApp.lnk";
                    c.Dock.Items.Add(item);
                    c.Docks = new List<DockSettings> { c.Dock };
                    string err;
                    Assert(AppDataStore.TrySave(c, out err), "save with item failed");
                    string beforeText = File.ReadAllText(AppDataStore.RecoveryIndexPath);
                    Assert(beforeText.Contains("SampleApp"), "recovery index missing SampleApp");

                    // Attempt to save an empty config -> recovery index must refuse empty overwrite!
                    GlassDeskConfig empty = GlassDeskConfig.CreateDefault();
                    AppDataStore.TrySave(empty, out err);
                    string afterText = File.ReadAllText(AppDataStore.RecoveryIndexPath);
                    Assert(afterText.Contains("SampleApp"), "recovery index was overwritten with empty entries!");
                });

                Run("A5_RunWithoutSavingThreadSafeSuppression", delegate
                {
                    GlassDeskConfig baseline = AppDataStore.Load();
                    int baseFps = baseline.Performance.TargetFps;
                    AppDataStore.RunWithoutSaving(delegate
                    {
                        baseline.Performance.TargetFps = 240;
                        AppDataStore.Save(baseline);
                    });
                    Assert(!AppDataStore.IsSavingSuppressed, "suppression depth leaked");
                    GlassDeskConfig disk = AppDataStore.Load();
                    Assert(disk.Performance.TargetFps == baseFps, "RunWithoutSaving unexpectedly wrote to disk");
                });

                Run("A8_NonShortcutItemReturnsSkipped", delegate
                {
                    DockItemConfig doc = new DockItemConfig();
                    doc.Name = "Notes.txt";
                    doc.Path = Path.Combine(sandbox, "Notes.txt");
                    File.WriteAllText(doc.Path, "hello");
                    doc.RemovedFromDesktop = true;
                    string restoredPath;
                    bool ok = DesktopLayoutManager.RestoreShortcutFileCleanly(doc, out restoredPath);
                    Assert(!ok && string.Equals(doc.RestoreStatus, "skipped", StringComparison.OrdinalIgnoreCase),
                        "expected skipped status, got " + doc.RestoreStatus);
                });

                // ==================== GROUP B: UPDATER TRUST & ROLLBACK ====================
                Run("B1_UpdaterTrustAndMonotonicFloor", delegate
                {
                    Assert(!AutoUpdater.IsTrustedIntegritySource(false, false), "mirror+mirror must be rejected");
                    Assert(AutoUpdater.IsTrustedIntegritySource(true, false), "direct metadata should be trusted");
                    Assert(AutoUpdater.IsTrustedIntegritySource(false, true), "direct checksum should be trusted");
                    Assert(AutoUpdater.IsAllowedOfficialReleaseUrl("https://github.com/zhouSindex/GlassDesk-Widgets/releases/download/v1.8.0/GlassDesk.exe"), "official GitHub URL rejected");
                    Assert(!AutoUpdater.IsAllowedOfficialReleaseUrl("https://evil.example.com/GlassDesk.exe"), "untrusted host accepted");

                    string reason;
                    bool dowOk = AutoUpdater.EvaluateVersionEligibility(
                        new Version(1, 8, 5, 0),
                        new Version(1, 8, 0, 0),
                        "1.9.0.0",
                        new Version(1, 8, 5, 0),
                        out reason);
                    Assert(!dowOk, "downgrade below HighestInstalledVersion was allowed!");
                });

                Run("B2_AtomicSwapAndRollbackHealth", delegate
                {
                    string updDir = Path.Combine(sandbox, "upd_swap_test");
                    Directory.CreateDirectory(updDir);
                    string target = Path.Combine(updDir, "GlassDesk.exe");
                    string fakeStaged = Path.Combine(updDir, "Fake.exe");
                    string realStaged = Path.Combine(updDir, "GlassDesk.new.exe");
                    File.WriteAllText(target, "OLD_BINARY_V170");
                    File.WriteAllText(fakeStaged, "NOT_A_PE_BINARY");

                    // Non-PE binary must be rejected before touching target!
                    string fakeErr;
                    Assert(!AutoUpdater.AtomicSwapExecutable(fakeStaged, target, AutoUpdater.ComputeFileSha256(fakeStaged), out fakeErr),
                        "Non-PE staged binary should be rejected");
                    Assert(File.ReadAllText(target) == "OLD_BINARY_V170", "target was mutated on rejected PE");

                    // Real x64 PE binary swaps atomically & preserves .bak for rollback!
                    File.Copy(typeof(GlassDeskConfig).Assembly.Location, realStaged, true);
                    string expectedSha = AutoUpdater.ComputeFileSha256(realStaged);
                    string swapErr;
                    Assert(AutoUpdater.AtomicSwapExecutable(realStaged, target, expectedSha, out swapErr), "AtomicSwapExecutable failed: " + swapErr);
                    Assert(string.Equals(AutoUpdater.ComputeFileSha256(target), expectedSha, StringComparison.OrdinalIgnoreCase), "target SHA mismatch after swap");
                    Assert(File.ReadAllText(target + ".bak") == "OLD_BINARY_V170", ".bak did not preserve old bytes");

                    string rbErr;
                    Assert(AutoUpdater.RollbackFromBackup(target, out rbErr), "RollbackFromBackup failed: " + rbErr);
                    Assert(File.ReadAllText(target) == "OLD_BINARY_V170", "rollback did not restore old binary");
                });

                // ==================== GROUP C: HERO PARTICLE EASTER EGGS ====================
                Run("C1_C3_StarryDay10PhasesBlackSunAndReducedFlash", delegate
                {
                    double[] ts = new double[] { 0.2, 1.1, 2.2, 3.2, 3.55, 4.1, 5.3, 6.6, 8.0, 9.6 };
                    ShowPhase[] expected = new ShowPhase[]
                    {
                        ShowPhase.Gather, ShowPhase.Reveal, ShowPhase.Build, ShowPhase.PreClimax,
                        ShowPhase.Climax, ShowPhase.Burst, ShowPhase.Settle, ShowPhase.Morph,
                        ShowPhase.Hold, ShowPhase.Scatter
                    };
                    for (int i = 0; i < ts.Length; i++)
                    {
                        double lt, n01;
                        ShowPhase ph = ParticleShowEngine.ResolvePhase(EasterEggShowKind.StarryDayArmillary, ts[i], out lt, out n01);
                        Assert(ph == expected[i], "phase mismatch at t=" + ts[i] + ": " + ph);
                    }

                    WriteableBitmap wb = ParticleShowEngine.RenderPreviewFrame(EasterEggShowKind.StarryDayArmillary, 320, 200, 2.5);
                    byte[] px = new byte[320 * 200 * 4];
                    wb.CopyPixels(px, 320 * 4, 0);
                    int cOff = (100 * 320 + 160) * 4;
                    Assert(px[cOff] == 0 && px[cOff + 1] == 0 && px[cOff + 2] == 0 && px[cOff + 3] >= 200,
                        string.Format("Black Sun center RGBA=({0},{1},{2},{3})", px[cOff + 2], px[cOff + 1], px[cOff], px[cOff + 3]));

                    ParticleShowEngine engRed = new ParticleShowEngine(EasterEggShowKind.StarryDayArmillary, 320, 200, 0.5, 0.62, 2026, true, true, 0);
                    WriteableBitmap tmp = new WriteableBitmap(320, 200, 96, 96, PixelFormats.Pbgra32, null);
                    double peakRed = 0.0;
                    for (int f = 1; f <= 110; f++)
                    {
                        engRed.StepAndRender(1.0 / 30.0, f / 30.0, 0.5, 0.5, false, 1.0, tmp);
                        if (engRed.CurrentExposure > peakRed) peakRed = engRed.CurrentExposure;
                    }
                    Assert(peakRed <= 1.45, "ReducedFlashMode peak exposure too high: " + peakRed);
                });

                Run("C7_AdaptiveQualityDowngradeAndRecover", delegate
                {
                    ParticleShowEngine eng = new ParticleShowEngine(EasterEggShowKind.ChristmasTree, 320, 200, 0.5, 0.5, 1, false, false, 0);
                    for (int i = 0; i < 90; i++) eng.UpdateAdaptiveQuality(0.016, 15.0);
                    Assert(eng.QualityLevel == 3, "expected L3 downgrade, got " + eng.QualityLevel);
                    for (int i = 0; i < 200; i++) eng.UpdateAdaptiveQuality(0.05, 2.0);
                    Assert(eng.QualityLevel == 0, "expected recovery back to L0, got " + eng.QualityLevel);
                });

                // ==================== GROUP D: TOKENS, SUPPORT SAVE, I18N ====================
                Run("D1_DesignTokensContrastAndGlassTiers", delegate
                {
                    UiPalette lp = DesignTokens.LightPalette;
                    UiPalette dp = DesignTokens.DarkPalette;
                    Assert(DesignTokens.ComputeContrastRatio(lp.TextColor, lp.SurfaceColor) >= 4.5, "Light Text contrast < 4.5");
                    Assert(DesignTokens.ComputeContrastRatio(lp.OnAccentColor, lp.AccentColor) >= 4.5, "Light Accent contrast < 4.5");
                    Assert(DesignTokens.ComputeContrastRatio(dp.TextColor, dp.SurfaceColor) >= 4.5, "Dark Text contrast < 4.5");
                    Assert(DesignTokens.ComputeContrastRatio(dp.OnAccentColor, dp.AccentColor) >= 4.5, "Dark Accent contrast < 4.5");
                    for (int i = 0; i < DesignTokens.ThemePalettes.Length; i++)
                    {
                        ThemeSemanticPalette tp = DesignTokens.ThemePalettes[i];
                        Assert(DesignTokens.ComputeContrastRatio(tp.OnAccent, tp.Accent) >= 4.5, "Palette contrast < 4.5: " + tp.Id);
                    }
                    Assert(Math.Abs(DesignTokens.ResolveEffectiveGlassOpacity(GlassTier.G3Panel, 0.05) - 0.72) < 0.001, "G3Panel must ignore slider");
                    Assert(Math.Abs(DesignTokens.ResolveEffectiveGlassOpacity(GlassTier.G4Toast, 0.05) - 0.88) < 0.001, "G4Toast must ignore slider");
                });

                Run("D5_SaveSupportStateOnlyIsolation", delegate
                {
                    GlassDeskConfig c = GlassDeskConfig.CreateDefault();
                    c.Performance.TargetFps = 90;
                    c.SupportPromptState = "";
                    AppDataStore.Save(c);
                    Assert(AppDataStore.SaveSupportStateOnly("supported"), "SaveSupportStateOnly returned false");
                    GlassDeskConfig r = AppDataStore.Load();
                    Assert(r.SupportPromptState == "supported" && r.Performance.TargetFps == 90, "support state or fps corrupted");
                });

                Run("D6_GZipTsvLocalizationPluralQpsAndFonts", delegate
                {
                    L.CurrentLanguage = "zh-CN";
                    Assert(L.T("set_nav_sys") == "系统", "zh-CN GZip TSV load failed");
                    L.CurrentLanguage = "en";
                    Assert(L.T("set_nav_sys") == "System", "en GZip TSV load failed");
                    L.CurrentLanguage = "qps";
                    string qpsVal = L.F("set_files_count.other", 42);
                    Assert(qpsVal.StartsWith("[") && qpsVal.EndsWith("]") && qpsVal.Contains("42"), "qps format broken: " + qpsVal);
                    Assert(L.GetPluralCategory("ru", 1) == "one" && L.GetPluralCategory("ru", 2) == "few" && L.GetPluralCategory("ru", 5) == "many", "ru plural failed");
                    Assert(L.GetFontFamilyFor("ja").Source.IndexOf("Yu Gothic UI", StringComparison.OrdinalIgnoreCase) >= 0, "ja font fallback wrong");
                    Assert(L.GetFontFamilyFor("ko").Source.IndexOf("Malgun Gothic", StringComparison.OrdinalIgnoreCase) >= 0, "ko font fallback wrong");
                    L.CurrentLanguage = "zh-CN";
                });

                // ==================== GROUP E: 3-STEP WIZARD, SNAP, FRAMECLOCK, FSW ====================
                Run("E2_QuickFirstRunWizardApplyChoices", delegate
                {
                    GlassDeskConfig wCfg = GlassDeskConfig.CreateDefault();
                    wCfg.Initialized = false;
                    QuickFirstRunWizardWindow.ApplyChoicesToConfig(wCfg, "starry", "none", false, false);
                    Assert(wCfg.Initialized, "Initialized not set");
                    Assert(wCfg.Festival.Enabled && wCfg.Festival.Mode == "starry", "starry style not applied");
                    Assert(!wCfg.GlobalTheme.SyncTaskbar, "taskbar sync should stay off");
                });

                Run("E4_RelativeMonitorPosAndMagneticEdgeSnap", delegate
                {
                    Rect mon1 = new Rect(0, 0, 1920, 1040);
                    double rx, ry;
                    DisplayPositionHelper.ComputeRelativePosition(520, 40, 880, 96, mon1, out rx, out ry);
                    Rect mon2 = new Rect(0, 0, 1366, 728);
                    double nl, nt;
                    DisplayPositionHelper.RestoreFromRelative(rx, ry, 880, 96, mon2, out nl, out nt);
                    Assert(nl >= mon2.Left && nl + 880 <= mon2.Right && nt >= mon2.Top && nt + 96 <= mon2.Bottom, "restored rect out of bounds");

                    double sl, st;
                    // Within 12 DIP of left edge & bottom edge with auto-hide taskbar ON
                    DisplayPositionHelper.SnapToWorkAreaEdges(8, 942, 400, 96, mon1, false, true, out sl, out st);
                    Assert(Math.Abs(sl - 0.0) < 0.01, "expected snap to left=0, got " + sl);
                    Assert(Math.Abs(st - (1040.0 - 8.0 - 96.0)) < 0.01, "expected +8 DIP taskbar lift, got " + st);

                    // Hold Shift bypasses magnetic edge snap
                    DisplayPositionHelper.SnapToWorkAreaEdges(8, 200, 400, 96, mon1, true, false, out sl, out st);
                    Assert(Math.Abs(sl - 8.0) < 0.01, "Shift did not bypass edge snap");
                });

                Run("E5_FrameClockRefCountSchedulerAndFswCoalescer", delegate
                {
                    object o1 = new object();
                    object o2 = new object();
                    EventHandler noop = delegate { };
                    FrameClock.Request(o1, noop);
                    FrameClock.Request(o2, noop);
                    Assert(FrameClock.ActiveCount == 2 && FrameClock.IsSubscribed, "FrameClock should have 2 owners");
                    FrameClock.Release(o1);
                    Assert(FrameClock.ActiveCount == 1 && FrameClock.IsSubscribed, "FrameClock should stay subscribed with 1 owner");
                    FrameClock.Release(o2);
                    Assert(FrameClock.ActiveCount == 0 && !FrameClock.IsSubscribed, "FrameClock must unsubscribe at 0 owners (idle 0-frame!)");

                    TimeSpan dMorning = AppScheduler.ComputeNextDayNightDelay(new DateTime(2026, 12, 8, 5, 30, 0));
                    Assert(Math.Abs(dMorning.TotalMinutes - 30.033) < 0.2, "05:30 -> 06:00 delay wrong: " + dMorning.TotalMinutes);
                    TimeSpan dAfternoon = AppScheduler.ComputeNextDayNightDelay(new DateTime(2026, 12, 8, 17, 0, 0));
                    Assert(Math.Abs(dAfternoon.TotalMinutes - 60.033) < 0.2, "17:00 -> 18:00 delay wrong: " + dAfternoon.TotalMinutes);

                    int batches = 0;
                    int totalSeen = 0;
                    using (ManualResetEventSlim done = new ManualResetEventSlim(false))
                    using (FileWatcherCoalescer fwc = new FileWatcherCoalescer(120, delegate(bool full, int cnt)
                    {
                        Interlocked.Increment(ref batches);
                        Interlocked.Add(ref totalSeen, cnt);
                        done.Set();
                    }))
                    {
                        for (int i = 0; i < 10; i++)
                        {
                            fwc.EnqueueSyntheticEvent(Path.Combine(sandbox, "file_" + (i % 3) + ".txt"), WatcherChangeTypes.Changed);
                        }
                        Assert(done.Wait(2000), "FileWatcherCoalescer did not fire within 2s");
                        Thread.Sleep(180);
                        Assert(batches == 1 && totalSeen == 3, string.Format("expected 1 batch of 3 unique paths, got batches={0} paths={1}", batches, totalSeen));
                    }
                });
            }
            finally
            {
                AppDataStore.DataDirOverride = null;
                try { Directory.Delete(sandbox, true); } catch { }
            }

            Console.WriteLine("GLASSDESK_TESTS_SUMMARY: PASS=" + _pass + " FAIL=" + _fail);
            return (_fail == 0) ? 0 : 1;
        }

        private static void Run(string name, Action test)
        {
            try
            {
                test();
                _pass++;
                Console.WriteLine("[PASS] " + name);
            }
            catch (Exception ex)
            {
                _fail++;
                Console.WriteLine("[FAIL] " + name + " -> " + ex.Message);
            }
        }

        private static void Assert(bool cond, string message)
        {
            if (!cond) throw new Exception(message);
        }
    }
}
