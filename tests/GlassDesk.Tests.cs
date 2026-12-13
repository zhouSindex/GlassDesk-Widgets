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
    internal static partial class Program
    {
        private static int _pass = 0;
        private static int _fail = 0;

        [STAThread]
        private static int Main(string[] args)
        {
            if(args.Length==1 && args[0]=="--fixture-window")return DockLaunchTests.FixtureWindow();
            // When launched by our own fixture link, verify both quoting and "Start in".
            // No user application is involved. Never recursively run the test suite.
            if (args.Length > 0)
                return args.Length == 2 && args[0] == "--profile" && args[1] == "A & B"
                    && Path.GetFileName(Environment.CurrentDirectory) == "nested" ? 71 : 72;
            string sandbox = Path.Combine(Path.GetTempPath(), "GlassDesk_UnitTests_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(sandbox);
            AppDataStore.DataDirOverride = sandbox;

            try
            {
                Run("J1_SettingsFailureAndCompensation", delegate
                {
                    var cfg = GlassDeskConfig.CreateDefault();
                    var draft = new AppearanceDraftBasket();
                    draft.ResetFromConfig(cfg);
                    draft.GlobalTheme.SyncAll = !cfg.GlobalTheme.SyncAll;
                    string err;
                    Assert(AppDataStore.TrySave(cfg, out err), err);
                    var before = File.ReadAllText(AppDataStore.ConfigPath);
                    bool startup = false;
                    Func<Action> change = delegate { startup = true; return delegate { startup = false; }; };
                    using (File.Open(AppDataStore.ConfigPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                        Assert(!SettingsCommit.TryApply(cfg, draft, change, out err), "locked file accepted");
                    Assert(!startup && draft.GlobalTheme.SyncAll != cfg.GlobalTheme.SyncAll, "lost draft or rollback");
                    Assert(!SettingsCommit.TryApply(cfg, draft, delegate { throw new UnauthorizedAccessException(); }, out err), "denied");
                    Assert(before == File.ReadAllText(AppDataStore.ConfigPath), "old data changed");
                    Assert(SettingsCommit.TryApply(cfg, draft, change, out err), err);
                    Assert(startup && AppDataStore.Load().GlobalTheme.SyncAll == draft.GlobalTheme.SyncAll, "retry failed");
                });
                Run("J2_PreviewAutosaveIsolation", delegate
                {
                    var cfg = GlassDeskConfig.CreateDefault();
                    var snap = new SystemSettingsSnapshot();
                    snap.CaptureFrom(cfg, false);
                    AppDataStore.HasSystemPreview = true;
                    AppDataStore.EditingBaseline = snap;
                    AppDataStore.EditingConfig = cfg;
                    try
                    {
                        cfg.StartExpandedOnBoot = !snap.StartExpandedOnBoot;
                        AppDataStore.Save(cfg);
                        Assert(AppDataStore.Load().StartExpandedOnBoot == snap.StartExpandedOnBoot, "leaked draft");
                    }
                    finally { AppDataStore.HasSystemPreview = false; AppDataStore.EditingConfig = null; AppDataStore.EditingBaseline = null; }
                });
                Run("J3_LayoutInterruptedWriteAndBackup", delegate
                {
                    var snap = DesktopLayoutSnapshot.CreateEmpty();
                    snap.CellW = 83;
                    string path = DesktopLayoutManager.SnapshotPath;
                    Assert(DesktopLayoutManager.SaveSnapshot(snap), "first save");
                    snap.CellW = 99;
                    using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                        Assert(!DesktopLayoutManager.SaveSnapshot(snap), "lock ignored");
                    Assert(DesktopLayoutManager.LoadSnapshot().CellW == 83, "lost old layout");
                    Assert(DesktopLayoutManager.SaveSnapshot(snap), "second save");
                    File.WriteAllText(path, "{");
                    Assert(DesktopLayoutManager.LoadSnapshot().CellW == 83, "backup unreadable");
                    Assert(Directory.GetFiles(sandbox, "*.tmp.*").Length == 0, "orphan temp");
                });
                Run("J4_ZoneRoundTripAndCollision", delegate
                {
                    string src = Path.Combine(sandbox, "origin.url");
                    File.WriteAllText(src, "[InternetShortcut]\r\nURL=https://example.org/\r\n");
                    using (var writer = new StreamWriter(DesktopLayoutManager.OpenZone(src, true)))
                        writer.Write("[ZoneTransfer]\r\nZoneId=3\r\n");
                    string dir = Directory.CreateDirectory(Path.Combine(sandbox, "restore")).FullName;
                    string occupied = Path.Combine(dir, "origin.url");
                    File.WriteAllBytes(occupied, File.ReadAllBytes(src));
                    Assert(!DesktopLayoutManager.FilesAreByteIdentical(src, occupied), "missing ADS accepted");
                    var copy = AppDataStore.ImportIfShortcut(src);
                    Assert(copy != src && DesktopLayoutManager.FilesAreByteIdentical(copy, src), "managed copy");
                    bool made;
                    var dest = DesktopLayoutManager.CopyShortcutNoOverwrite(copy, dir, "origin.url", out made);
                    Assert(made && dest != occupied && DesktopLayoutManager.FilesAreByteIdentical(dest, src), "restore");
                    Assert(DesktopLayoutManager.CopyShortcutNoOverwrite(copy, dir, "origin.url", out made) == dest && !made, "idempotence");
                });
                Run("J5_ArchiveContractAndRollback", delegate
                {
                    string target = Directory.CreateDirectory(Path.Combine(sandbox, "theme")).FullName;
                    string marker = Path.Combine(target, "old");
                    File.WriteAllText(marker, "old");
                    for (int i = 0; i < 8; i++)
                    {
                        var pack = new ThemePackManifest { NameEn = "Test", Id = i == 0 ? "other" : "selected",
                            Version = i == 1 ? "1.1" : "1.0", MinAppVersion = i == 2 ? "99.0" : "2.0" };
                        string zip = Path.Combine(sandbox, "theme" + i + ".zip");
                        using (var archive = System.IO.Compression.ZipFile.Open(zip, System.IO.Compression.ZipArchiveMode.Create))
                        using (var writer = new StreamWriter(archive.CreateEntry("manifest.json").Open()))
                            writer.Write(ThemeStoreManager.SerializeManifest(pack));
                        string sha = AppDataStore.ComputeFileSha256(zip);
                        using (var stream = File.OpenRead(zip))
                            Assert(string.Equals(ThemeStoreManager.StreamArchive(stream, zip + ".part", -1, null, null), sha,
                                StringComparison.OrdinalIgnoreCase), "stream hash");
                        if (i == 3) sha = null;
                        if (i == 4) sha = new string('z', 64);
                        if (i == 5) sha = new string('a', 64);
                        string err;
                        ThemePackManifest parsed;
                        bool ok = ThemePackSecurityValidator.ValidateAndExtractZipSafely(zip, target, sha, "selected", "1.0",
                            delegate { return i == 6; }, out parsed, out err);
                        Assert(ok == (i == 7) && File.Exists(marker) == !ok, "swap " + i + " " + err);
                    }
                });
                Run("K1_DirectorySortingAndCancellation", delegate
                {
                    var root = Directory.CreateDirectory(Path.Combine(sandbox, "equal")).FullName;
                    var time = DateTime.Now.AddDays(-1);
                    foreach (var name in new[] { "c", "a", "b" })
                    {
                        var path = Path.Combine(root, name);
                        File.WriteAllText(path, "123");
                        File.SetLastWriteTime(path, time);
                    }
                    foreach (string mode in new[] { "recent", "size_desc", "folders_recent", "type", "name" })
                    for (int i = 0; i < 10; i++)
                    {
                        var list = BoxDirectory.Scan(root, mode, delegate { return false; });
                        Assert(list.Count == 3 && list[0].Name == "a" && list[2].Name == "c", "unstable order");
                    }
                    Assert(BoxDirectory.Scan(root, "name", delegate { return true; }) == null, "stale scan");
                    bool failed = false;
                    try { BoxDirectory.Scan(root + "-missing", "recent", delegate { return false; }); }
                    catch (DirectoryNotFoundException) { failed = true; }
                    Assert(failed, "missing folder looked empty");
                });
                Run("K2_IconLruPressure", delegate
                {
                    var bmp = BitmapSource.Create(96, 96, 96, 96, PixelFormats.Bgra32, null, new byte[96*96*4], 384);
                    bmp.Freeze();
                    var cache = new IconLru(16*1024*1024);
                    for (int i = 1; i <= 1000; i++)
                    {
                        cache.Add(i.ToString(), bmp);
                        Assert(cache.Get("1") != null && cache.Bytes <= 16*1024*1024, "hot key lost or over budget");
                        if (i == 250 || i == 251 || i == 252 || i == 1000)
                            Console.WriteLine("LRU " + i + " bytes=" + cache.Bytes + " hits=" + cache.Hits);
                    }
                    Assert(cache.Get("2") == null && cache.Get("1000") != null, "eviction order");
                });
                Run("L1_SystemItemsIsolationAndMigration", delegate
                {
                    var cfg = GlassDeskConfig.CreateDefault();
                    cfg.ConfigSchemaVersion = 2;
                    cfg.Dock.Items.Add(new DockItemConfig { Name = "test", Path = "a", IsPinned = true });
                    AppDataStore.Save(cfg);
                    string previous = File.ReadAllText(AppDataStore.ConfigPath);
                    cfg = AppDataStore.Load();
                    Assert(cfg.ConfigSchemaVersion == 3 && File.ReadAllText(Path.Combine(sandbox, "config.v2.bak")) == previous, "migration");
                    Assert(cfg.Dock.Items[0].IsFileSystem && cfg.Dock.Items[0].IsPinned, "legacy item");
                    var second = DockSettings.CreateDefault();
                    second.Id = "two";
                    cfg.Docks.Add(second);
                    foreach (var dock in cfg.Docks)
                        foreach (string kind in SystemItems.Kinds)
                        {
                            Assert(SystemItems.Set(dock, kind, true), "add");
                            Assert(!SystemItems.Set(dock, kind, true), "duplicate");
                        }
                    SystemItems.Set(second, SystemItems.Bin, false);
                    var unknown = new DockItemConfig { Kind = "future", Name = "future", Path = "x.lnk", RemovedFromDesktop = true };
                    second.Items.Add(unknown);
                    AppDataStore.Save(cfg);
                    cfg = AppDataStore.Load();
                    Assert(SystemItems.Has(cfg.Dock, SystemItems.Bin) && !SystemItems.Has(cfg.Docks[1], SystemItems.Bin), "dock isolation");
                    Assert(!cfg.Docks[1].Items[1].CanOperate && !SystemItems.Open("future"), "unknown kind");
                    Assert(!AppDataStore.HasAnyHiddenDesktopShortcut(cfg) && DataSafetyManager.CollectManagedShortcutRecords(cfg).Count == 0, "recovery leak");
                    string ignored;
                    Assert(!DesktopLayoutManager.RestoreShortcutFileCleanly(unknown, out ignored), "unexpected restore");
                    Assert(BinWatcher.Resolve(true, null) && !BinWatcher.Resolve(true, false), "state recovery");
                });
                Run("L2_WindowsShellIconsAndFolderIDs", delegate
                {
                    foreach (string kind in SystemItems.Kinds)
                    {
                        IntPtr folder = SystemItems.Folder(kind);
                        Assert(folder != IntPtr.Zero, "missing shell ID");
                        System.Runtime.InteropServices.Marshal.FreeCoTaskMem(folder);
                        foreach (double dpi in new[] { 1.0, 1.25, 1.5, 2.0 })
                        {
                            var icon = SystemItems.Icon(kind, dpi, false);
                            Assert(icon != null && icon.IsFrozen, "stock icon " + kind);
                        }
                    }
                    Assert(SystemItems.Icon(SystemItems.Bin, 1, true) != null, "full bin");
                });
                Run("M1_IndependentTypographyDraftAndRetry", delegate
                {
                    var cfg = GlassDeskConfig.CreateDefault();
                    var draft = new AppearanceDraftBasket();
                    draft.ResetFromConfig(cfg);
                    draft.Typography.Body.Family = "Segoe UI";
                    draft.Typography.Body.Scale = 125;
                    draft.Typography.Icons = new FontChoice { Scale = 85, Weight = 600 };
                    Assert(cfg.Typography.Body.Scale == 100 && draft.HasDirtyChanges(cfg), "preview leaked");
                    Assert(draft.Typography.For(2).Scale == 125, "link");
                    draft.ResetFromConfig(cfg);
                    Assert(!draft.HasDirtyChanges(cfg), "cancel");
                    draft.Typography.Numbers = new FontChoice { Weight = 500, Scale = 130 };
                    string error;
                    Assert(SettingsCommit.TryApply(cfg, draft, null, out error), error);
                    var loaded = AppDataStore.Load();
                    Assert(loaded.Typography.Same(draft.Typography) && cfg.Typography.Numbers == null, "persistence");
                    Assert(new FontChoice { Scale = 200 }.Copy().Scale == 130, "scale cap");
                });
                Run("M2_FontFallbackAndIdempotentScaling", delegate
                {
                    Assert(TextStyles.Available("Segoe UI"), "installed font");
                    Assert(!TextStyles.Available("GlassDesk_Missing_Font_abc") && !TextStyles.Available("file:///font"), "missing font");
                    var settings = new TypographySettings { Icons = new FontChoice { Scale = 130, Weight = 600 } };
                    TextStyles.Activate(settings);
                    var text = new System.Windows.Controls.TextBlock { Text = "长文件名.docx", FontSize = 10, MaxHeight = 30, LineHeight = 14 };
                    TextStyles.Role(text, 1);
                    TextStyles.Apply(text);
                    TextStyles.Apply(text);
                    Assert(text.FontSize == 13 && text.FontWeight == FontWeights.SemiBold && text.TextWrapping == TextWrapping.NoWrap, "type role");
                    TextStyles.Activate(null);
                    TextStyles.Apply(text);
                    Assert(text.FontSize == 10, "reset drift");
                });
                Run("J6_ReadOnlyAndRecoveryLock", delegate
                {
                    var previous = AppDataStore.DataDirOverride;
                    try
                    {
                        AppDataStore.DataDirOverride = Directory.CreateDirectory(Path.Combine(sandbox, "locked")).FullName;
                        var cfg = GlassDeskConfig.CreateDefault();
                        cfg.ConfigSchemaVersion = 99;
                        AppDataStore.Save(cfg);
                        var future = AppDataStore.Load();
                        var draft = new AppearanceDraftBasket();
                        draft.ResetFromConfig(future);
                        string error;
                        Assert(!SettingsCommit.TryApply(future, draft, null, out error) && AppDataStore.ConfigReadOnlyBecauseNewerSchema, "schema guard");
                        File.WriteAllText(AppDataStore.ConfigPath, "{bad");
                        var safe = AppDataStore.Load();
                        draft.ResetFromConfig(safe);
                        Assert(!SettingsCommit.TryApply(safe, draft, null, out error) && AppDataStore.ConfigRecoveryLockActive, "recovery lock");
                    }
                    finally { AppDataStore.DataDirOverride = previous; AppDataStore.ResetDiagnosticFlags(); }
                });
                Run("M3_LanguagesAndScaledText", delegate
                {
                    foreach (var language in L.Languages)
                    {
                        L.CurrentLanguage = language.Code;
                        foreach (int percent in new[] { 85, 100, 130 })
                        {
                            var style = new FontChoice { Family = "Segoe UI", Scale = percent };
                            var label = new System.Windows.Controls.TextBlock { FontFamily = TextStyles.Resolve(style, 1),
                                Text = SystemItems.Label(SystemItems.Bin) + " 项目计划书最终版.docx 12:08 99%", FontSize = 11 * percent / 100.0,
                                MaxWidth = 80, TextTrimming = TextTrimming.CharacterEllipsis };
                            label.Measure(new Size(80, 40));
                            Assert(label.DesiredSize.Width <= 80 && label.DesiredSize.Height <= 30, "label overflow");
                        }
                    }
                    L.CurrentLanguage = "zh-CN";
                });
                Run("J7_StreamLimitsAndCancellation", delegate
                {
                    string part = Path.Combine(sandbox, "limit.part");
                    bool oversized = false, cancelled = false;
                    string large = Path.Combine(sandbox, "large.tmp");
                    using (var src = File.Create(large))
                    {
                        src.SetLength(ThemePackSecurityValidator.MaxTotalUncompressedBytes + 1);
                        try { ThemeStoreManager.StreamArchive(src, part, -1, null, null); }
                        catch (InvalidDataException) { oversized = true; }
                        Assert(oversized && new FileInfo(part).Length <= ThemePackSecurityValidator.MaxTotalUncompressedBytes, "actual limit");
                        File.Delete(part);
                        src.Position = 0;
                        try { ThemeStoreManager.StreamArchive(src, part, -1, delegate { return src.Position > 0; }, null); }
                        catch (OperationCanceledException) { cancelled = true; }
                        Assert(cancelled && src.Position == 65536, "late cancel");
                        File.Delete(part);
                    }
                    File.Delete(large);
                });
                Run("I1_DockOrderIndex", delegate
                {
                    var index = new DockOrderIndex();
                    var items = new List<DockItemConfig>();
                    for (int i = 0; i < 100; ++i) items.Add(new DockItemConfig { Name = "same" });
                    items.Add(items[0]);
                    var random = new Random(232);
                    for (int move = 0; move < 200; ++move)
                    {
                        int pos = random.Next(items.Count);
                        var item = items[pos];
                        items.RemoveAt(pos);
                        items.Insert(random.Next(items.Count + 1), item);
                        index.Reset(items);
                        foreach (var value in items)
                            Assert(index.Find(value) == items.IndexOf(value), "order mismatch");
                    }
                    var stale = items[0];
                    items.Clear();
                    index.Reset(items);
                    Assert(index.Find(stale) == -1 && index.Find(null) == -1, "stale reference");
                });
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

                    // Skipping or closing the First-Run Wizard MUST apply the curated BTTH Flame Lotus flagship preset cleanly
                    // while keeping Dock.UseCustomStyle = false so BTTH decorations and future theme switches ALWAYS work!
                    GlassDeskConfig skipCfg = GlassDeskConfig.CreateDefault();
                    skipCfg.Initialized = false;
                    QuickFirstRunWizardWindow.ApplySkippedDefaultPreset(skipCfg);
                    Assert(skipCfg.Initialized, "skip preset must mark Initialized");
                    Assert(skipCfg.GlobalTheme.ActiveStorePackId == "btth_flame_lotus" && skipCfg.GlobalTheme.ColorPreset == "obsidian_dark" && skipCfg.GlobalTheme.GlassMaterial == "frosted" && skipCfg.GlobalTheme.CustomOpacity == 29 && !skipCfg.GlobalTheme.SyncAll, "skip GlobalTheme mismatch");
                    Assert(!skipCfg.Dock.UseCustomStyle && skipCfg.Dock.LocalTheme.GlassMaterial == "frosted" && skipCfg.Dock.LocalTheme.CustomOpacity == 29, "skip Dock must keep UseCustomStyle=false so BTTH/themes apply");
                    Assert(skipCfg.Dock.CornerRadius == 25.0 && skipCfg.Dock.StaticPagedMode && skipCfg.Dock.WaterReflection && skipCfg.Dock.ScalePercent == 75 && !skipCfg.Dock.AutoScaleToScreen, "skip Dock layout mismatch");
                    Assert(skipCfg.Dock.Items.Count == 0 && !skipCfg.Dock.AutoCollectAndRestoreDesktop, "skip Dock must stay clean without personal shortcuts");
                    Assert(skipCfg.FileBox.SidebarMode && skipCfg.FileBox.SidebarSide == "right" && skipCfg.FileBox.LocalTheme.GlassMaterial == "liquid" && skipCfg.FileBox.LocalTheme.CustomOpacity == 82, "skip FileBox mismatch");
                    Assert(skipCfg.Festival.Enabled && skipCfg.Festival.Mode == "btth" && !skipCfg.Festival.BtthIntroSeen, "skip BTTH festival mismatch");
                    Assert(skipCfg.Performance.Preset == "high" && skipCfg.Performance.TargetFps == 120, "skip Performance mismatch");
                    Assert(skipCfg.SystemTaskbarMode == SystemTaskbarManager.ModeAutoHide && skipCfg.WindowGenieAnimationEnabled, "skip SystemTaskbarMode mismatch");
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

                // ==================== GROUP F: SCALING, TASKBAR, GENIE & INTERACTIVE EASTER EGGS ====================
                Run("F1_AdaptiveDockScaleCurveAndConfigDefaults", delegate
                {
                    int s768 = DisplayPositionHelper.ComputeAdaptiveDockScalePercent(new Rect(0, 0, 1366, 728));
                    int s1080 = DisplayPositionHelper.ComputeAdaptiveDockScalePercent(new Rect(0, 0, 1920, 1040));
                    int s1440 = DisplayPositionHelper.ComputeAdaptiveDockScalePercent(new Rect(0, 0, 2560, 1400));
                    int s4k = DisplayPositionHelper.ComputeAdaptiveDockScalePercent(new Rect(0, 0, 3840, 2120));
                    int sTiny = DisplayPositionHelper.ComputeAdaptiveDockScalePercent(new Rect(0, 0, 640, 320));
                    int sHuge = DisplayPositionHelper.ComputeAdaptiveDockScalePercent(new Rect(0, 0, 7680, 4200));

                    Assert(s768 == 80, "768p scale expected 80, got " + s768);
                    Assert(s1080 == 100, "1080p scale expected 100, got " + s1080);
                    Assert(s1440 >= 115 && s1440 <= 125, "1440p scale expected ~120, got " + s1440);
                    Assert(s4k == 135, "4K scale expected 135, got " + s4k);
                    Assert(sTiny == 75, "tiny clamp expected 75, got " + sTiny);
                    Assert(sHuge == 135, "huge clamp expected 135, got " + sHuge);

                    DockSettings defDock = DockSettings.CreateDefault();
                    Assert(defDock.AutoScaleToScreen && defDock.ScalePercent == 100, "CreateDefault dock should auto-scale at 100");

                    // Legacy JSON without AutoScaleToScreen/ScalePercent must deserialize with AutoScaleToScreen=false & ScalePercent=100
                    File.WriteAllText(AppDataStore.ConfigPath, "{\"Dock\":{\"Id\":\"main\",\"Width\":760,\"ScalePercent\":250}}");
                    GlassDeskConfig loadedLegacy = AppDataStore.Load();
                    Assert(!loadedLegacy.Dock.AutoScaleToScreen, "legacy deserialized dock must NOT auto-jump scale");
                    Assert(loadedLegacy.Dock.ScalePercent == 100, "out-of-range ScalePercent must normalize to 100, got " + loadedLegacy.Dock.ScalePercent);
                });

                Run("F2_SystemTaskbarModeNormalizationAndBackupPath", delegate
                {
                    Assert(SystemTaskbarManager.NormalizeMode(null) == SystemTaskbarManager.ModeKeep, "null -> keep");
                    Assert(SystemTaskbarManager.NormalizeMode("keep") == SystemTaskbarManager.ModeKeep, "keep -> keep");
                    Assert(SystemTaskbarManager.NormalizeMode("autohide") == SystemTaskbarManager.ModeAutoHide, "autohide -> autohide");
                    Assert(SystemTaskbarManager.NormalizeMode("AUTO_HIDE") == SystemTaskbarManager.ModeAutoHide, "AUTO_HIDE -> autohide");
                    Assert(SystemTaskbarManager.NormalizeMode("hide") == SystemTaskbarManager.ModeHide, "hide -> hide");
                    Assert(SystemTaskbarManager.NormalizeMode("closed") == SystemTaskbarManager.ModeHide, "closed -> hide");
                    Assert(SystemTaskbarManager.NormalizeMode("garbage") == SystemTaskbarManager.ModeKeep, "invalid -> keep");

                    Assert(SystemTaskbarManager.BackupFilePath.StartsWith(sandbox, StringComparison.OrdinalIgnoreCase),
                        "BackupFilePath must honor sandbox DataDirOverride");

                    GlassDeskConfig cfg = GlassDeskConfig.CreateDefault();
                    Assert(cfg.SystemTaskbarMode == "keep" && cfg.WindowGenieAnimationEnabled, "defaults wrong");
                    cfg.SystemTaskbarMode = "unknown_mode";
                    string err;
                    Assert(AppDataStore.TrySave(cfg, out err), "TrySave failed: " + err);
                    GlassDeskConfig reloaded = AppDataStore.Load();
                    Assert(reloaded.SystemTaskbarMode == "keep", "Load should reset unknown SystemTaskbarMode to keep, got " + reloaded.SystemTaskbarMode);
                });

                Run("F3_GenieStripCurveAndShortcutWindowMatch", delegate
                {
                    Rect win = new Rect(200, 180, 1000, 640);
                    Rect icon = new Rect(680, 16, 48, 48); // Conveyor icon above window

                    Rect s0Top = WindowGenieStageWindow.ComputeGenieStripRect(0.0, 0, 28, win, icon, false);
                    Rect s0Bot = WindowGenieStageWindow.ComputeGenieStripRect(0.0, 27, 28, win, icon, false);
                    Assert(Math.Abs(s0Top.Left - win.Left) < 0.01 && Math.Abs(s0Top.Width - win.Width) < 0.01 && Math.Abs(s0Top.Top - win.Top) < 0.01,
                        "t=0 top strip must match exact window");
                    Assert(Math.Abs(s0Bot.Bottom - win.Bottom) < 0.01, "t=0 bottom strip must match window bottom");

                    // At mid-suction, the strip closest to the top icon (idx=0) must taper narrower than the trailing strip (idx=27)!
                    Rect sMidTop = WindowGenieStageWindow.ComputeGenieStripRect(0.45, 0, 28, win, icon, false);
                    Rect sMidBot = WindowGenieStageWindow.ComputeGenieStripRect(0.45, 27, 28, win, icon, false);
                    Assert(sMidTop.Width < sMidBot.Width,
                        string.Format("expected Genie taper (topW {0:F1} < botW {1:F1})", sMidTop.Width, sMidBot.Width));

                    Rect s1Top = WindowGenieStageWindow.ComputeGenieStripRect(1.0, 0, 28, win, icon, false);
                    Rect s1Bot = WindowGenieStageWindow.ComputeGenieStripRect(1.0, 27, 28, win, icon, false);
                    Assert(s1Top.Left >= icon.Left - 0.1 && s1Top.Right <= icon.Right + 0.1 && s1Bot.Bottom <= icon.Bottom + 0.1,
                        "t=1 strips must converge inside iconRect");

                    // Reverse pop-out: t=0 inside icon, t=1 full window
                    Rect r0 = WindowGenieStageWindow.ComputeGenieStripRect(0.0, 0, 28, win, icon, true);
                    Rect r1 = WindowGenieStageWindow.ComputeGenieStripRect(1.0, 0, 28, win, icon, true);
                    Assert(Math.Abs(r0.Width - icon.Width) < 0.01, "reverse t=0 must start at icon width");
                    Assert(Math.Abs(r1.Width - win.Width) < 0.01 && Math.Abs(r1.Top - win.Top) < 0.01, "reverse t=1 must restore full window");

                    // Smart shortcut -> running window matcher
                    Assert(AppWindowTracker.DoesWindowMatchShortcut(
                        @"C:\Program Files\Google\Chrome\Application\chrome.exe", "Chrome",
                        @"C:\Program Files\Google\Chrome\Application\chrome.exe", "chrome", "New Tab - Google Chrome"), "exact exe match failed");
                    Assert(AppWindowTracker.DoesWindowMatchShortcut(
                        @"C:\Users\Demo\AppData\Local\Discord\Update.exe", "Discord",
                        @"C:\Users\Demo\AppData\Local\Discord\app-1.0.9162\Discord.exe", "Discord", "Discord"), "Squirrel Update.exe match failed");
                    Assert(AppWindowTracker.DoesWindowMatchShortcut(
                        @"C:\Program Files\Tencent\QQNT\QQ.exe", "QQ",
                        @"C:\Program Files\Tencent\QQNT\QQNT.exe", "QQNT", "QQ"), "same-folder sibling stem match failed");
                    Assert(!AppWindowTracker.DoesWindowMatchShortcut(
                        @"C:\Windows\System32\cmd.exe", "Command Prompt",
                        @"C:\Windows\System32\notepad.exe", "notepad", "Untitled - Notepad"), "unrelated system exe must not match");
                });

                Run("F4_InteractiveEasterEggClickToAdvance", delegate
                {
                    WriteableBitmap wb = new WriteableBitmap(320, 200, 96, 96, PixelFormats.Pbgra32, null);
                    ParticleShowEngine tree = new ParticleShowEngine(EasterEggShowKind.ChristmasTree, 320, 200, 0.5, 0.5, 2026, false, true, 0);
                    tree.InteractiveMode = true;

                    // Act 0 must stay in scenic Build indefinitely without advancing to text until clicked!
                    tree.StepAndRender(0.033, 0.2, 0.5, 0.5, false, 1.0, wb);
                    Assert(tree.CurrentPhase == ShowPhase.Gather && tree.InteractiveAct == 0, "expected Gather at 0.2s");
                    tree.StepAndRender(0.033, 30.0, 0.5, 0.5, false, 1.0, wb);
                    Assert(tree.InteractiveAct == 0 && tree.CurrentPhase == ShowPhase.Build && !tree.IsScatterComplete,
                        "Act 0 must hold in scenic Build at t=30s, got phase=" + tree.CurrentPhase);
                    Assert(tree.GetInteractiveSubtitleAlpha(30.0) <= 0.001, "subtitle must remain hidden in Act 0");

                    // Left-Click #1 -> Climax -> Morph -> Hold indefinitely!
                    Assert(tree.AdvanceInteractiveAct(30.0) && tree.InteractiveAct == 1, "first click should advance to Act 1");
                    tree.StepAndRender(0.033, 30.20, 0.5, 0.5, false, 1.0, wb);
                    Assert(tree.CurrentPhase == ShowPhase.Climax, "expected Climax right after first click, got " + tree.CurrentPhase);
                    tree.StepAndRender(0.033, 31.00, 0.5, 0.5, false, 1.0, wb);
                    Assert(tree.CurrentPhase == ShowPhase.Morph, "expected Morph during text transition, got " + tree.CurrentPhase);
                    tree.StepAndRender(0.033, 65.00, 0.5, 0.5, false, 1.0, wb);
                    Assert(tree.CurrentPhase == ShowPhase.Hold && !tree.IsScatterComplete, "Act 1 must hold greeting text indefinitely at t=65s");
                    Assert(tree.GetInteractiveSubtitleAlpha(65.0) >= 0.99, "subtitle must be fully visible in Act 1 Hold");

                    // Left-Click #2 -> Scatter -> Complete!
                    Assert(tree.AdvanceInteractiveAct(65.0) && tree.InteractiveAct == 2, "second click should advance to Act 2");
                    tree.StepAndRender(0.033, 65.40, 0.5, 0.5, false, 1.0, wb);
                    Assert(tree.CurrentPhase == ShowPhase.Scatter && !tree.IsScatterComplete, "expected active Scatter at +0.4s");
                    Assert(tree.GetInteractiveVignetteOutFactor(65.40) < 0.95, "vignette should fade out during Scatter");
                    tree.StepAndRender(0.033, 66.25, 0.5, 0.5, false, 1.0, wb);
                    Assert(tree.IsScatterComplete, "scatter should complete cleanly after 1.1s");

                    // Also verify Starry Day interactive Act 1 executes Climax -> Burst -> Morph -> Hold cleanly
                    ParticleShowEngine sun = new ParticleShowEngine(EasterEggShowKind.StarryDayArmillary, 320, 200, 0.5, 0.5, 2026, true, true, 0);
                    sun.InteractiveMode = true;
                    sun.StepAndRender(0.033, 12.0, 0.5, 0.5, false, 1.0, wb);
                    Assert(sun.CurrentPhase == ShowPhase.Build, "Starry Day Act 0 must hold in Build at t=12s");
                    sun.AdvanceInteractiveAct(12.0);
                    sun.StepAndRender(0.033, 12.15, 0.5, 0.5, false, 1.0, wb);
                    Assert(sun.CurrentPhase == ShowPhase.Climax, "Starry Day Act 1 expected Climax");
                    sun.StepAndRender(0.033, 12.60, 0.5, 0.5, false, 1.0, wb);
                    Assert(sun.CurrentPhase == ShowPhase.Burst, "Starry Day Act 1 expected Burst");
                    sun.StepAndRender(0.033, 13.60, 0.5, 0.5, false, 1.0, wb);
                    Assert(sun.CurrentPhase == ShowPhase.Morph, "Starry Day Act 1 expected Morph");
                    sun.StepAndRender(0.033, 25.00, 0.5, 0.5, false, 1.0, wb);
                    Assert(sun.CurrentPhase == ShowPhase.Hold, "Starry Day Act 1 expected Hold indefinitely");
                });

                Run("F5_WhatsNewSummaryAndUpgradeTrigger", delegate
                {
                    Assert(AppInfo.Version == "2.10.0" && AppInfo.ShortVersion == "v2.10.0", "AppInfo version expected 2.10.0");

                    // 1) Fresh install must NOT double-pop What's New alongside the welcome wizard
                    GlassDeskConfig fresh = GlassDeskConfig.CreateDefault();
                    Assert(!WhatsNewWindow.ShouldAutoShowOnStartup(fresh, true, "2.10.0"), "fresh install must not auto-pop What's New");

                    // 2) Upgraded user from legacy config (empty LastSeenWhatsNewVersion) MUST see What's New once
                    GlassDeskConfig legacyUpgraded = GlassDeskConfig.CreateDefault();
                    legacyUpgraded.Update.LastSeenWhatsNewVersion = "";
                    Assert(WhatsNewWindow.ShouldAutoShowOnStartup(legacyUpgraded, false, "2.10.0"), "legacy upgrade must auto-pop What's New");

                    // 3) Upgraded user from older version (2.9.0 -> 2.10.0) MUST see What's New once
                    legacyUpgraded.Update.LastSeenWhatsNewVersion = "2.9.0";
                    Assert(WhatsNewWindow.ShouldAutoShowOnStartup(legacyUpgraded, false, "2.10.0"), "2.9.0 -> 2.10.0 must auto-pop What's New");

                    // 4) Already saw 2.10.0 -> must NOT pop again
                    legacyUpgraded.Update.LastSeenWhatsNewVersion = "2.10.0";
                    Assert(!WhatsNewWindow.ShouldAutoShowOnStartup(legacyUpgraded, false, "2.10.0"), "same version must not re-pop What's New");

                    // 5) Concise release note extractor parses HIGHLIGHTS block & strips markdown/SHA256 cleanly
                    string sampleMd =
                        "## v2.0.0\n<!-- HIGHLIGHTS_START -->\n" +
                        "- **传送带自由缩放**：支持自动适配不同屏幕与 60%-150% 手动调节。\n" +
                        "- **任务栏三档切换**：保留、隐藏或关闭，按 `Ctrl+Alt+T` 一键找回。\n" +
                        "<!-- HIGHLIGHTS_END -->\n" +
                        "- `GlassDesk.exe` SHA256SUMS\n";
                    List<WhatsNewBullet> parsed = WhatsNewWindow.ExtractConciseReleaseBullets(sampleMd, 5);
                    Assert(parsed.Count == 2, "expected 2 concise highlights, got " + parsed.Count);
                    Assert(parsed[0].Title == "传送带自由缩放" && !parsed[0].Desc.Contains("**"), "markdown markers not stripped cleanly");
                    Assert(parsed[1].Title == "任务栏三档切换" && !parsed[1].Desc.Contains("`"), "backticks not stripped cleanly");
                });

                // ==================== GROUP G: BTTH FLAME LOTUS THEME ====================
                Run("G1_BtthEntranceGate24hWaitHeldReleaseAndEscSkip", delegate
                {
                    // 1) Press before arrival (3.19s) MUST be ignored, and 24h Wait MUST stay strictly at tau=1.05!
                    BtthEntranceGate g = new BtthEntranceGate(false);
                    Assert(!g.TryPress(3.19), "early press at 3.19s must be ignored");
                    Assert(g.ClickSec < 0.0 && Math.Abs(g.GetMaterialTau(86400.0) - 1.05) < 0.0001, "24h Wait must hold strictly at tau=1.05");
                    Assert(g.GetPhase(86400.0) == BtthStagePhase.Wait, "24h Wait must remain in Wait phase");

                    // 2) First valid press at 86400s commits once; double-click at 86401s is ignored; exact 5.80s descent (incl. 3 Celestial Arrays)!
                    Assert(g.TryPress(86400.0), "valid press in Wait must succeed");
                    Assert(!g.TryPress(86401.0), "second press during Transform must be ignored");
                    Assert(Math.Abs(g.ClickSec - 86400.0) < 0.0001, "ClickSec must lock to first valid press");
                    Assert(!g.IsDone(86405.79), "must not finish at +5.79s");
                    Assert(g.IsDone(86405.80) && g.GetPhase(86405.80) == BtthStagePhase.Docked, "must finish cleanly at +5.80s");
                    Assert(g.GetDockCrossfadeWeight(86405.65) == 0.0, "docked lotus must stay hidden until v=5.70s");
                    double xfMid = g.GetDockCrossfadeWeight(86405.75);
                    Assert(xfMid > 0.45 && xfMid < 0.55, "crossfade midpoint expected ~0.5, got " + xfMid);
                    Assert(g.GetDockCrossfadeWeight(86405.80) == 1.0, "crossfade must reach 1.0 at v=5.80s");

                    // 3) Mouse already held from long-press replay MUST observe release before accepting a new press!
                    BtthEntranceGate gHeld = new BtthEntranceGate(true);
                    Assert(!gHeld.TryPress(5.0), "held mouse must not confirm Wait without release");
                    gHeld.NotifyLeftButtonReleased();
                    Assert(gHeld.TryPress(5.1), "fresh press after release must confirm Wait");

                    // 4) Esc skip finishes immediately without playing Transform!
                    BtthEntranceGate gEsc = new BtthEntranceGate(false);
                    gEsc.Skip();
                    Assert(gEsc.IsDone(0.5) && gEsc.ClickSec < 0.0 && gEsc.GetDockCrossfadeWeight(0.5) == 1.0, "Esc skip must dock immediately without ClickSec");
                });

                Run("G2_BtthPaletteL0L3BudgetsHermiteAndAdaptiveCrown", delegate
                {
                    // 1) 6-stop异火 LUT endpoints & cyclic 4-color fused heterofire LUT wrap parity
                    byte r0, g0, b0, r1, g1, b1;
                    BtthPalette.SampleFlameRgb(0.0, out r0, out g0, out b0);
                    BtthPalette.SampleFlameRgb(1.0, out r1, out g1, out b1);
                    Assert(r0 == 0xFF && g0 == 0xF8 && b0 == 0xDC, "q=0.00 must be #FFF8DC");
                    Assert(r1 == 0x9C && g1 == 0x42 && b1 == 0x45, "q=1.00 must be #9C4245");

                    byte hr0, hg0, hb0, hr1, hg1, hb1;
                    BtthPalette.SampleHeterofireRgb(0.0, out hr0, out hg0, out hb0);
                    BtthPalette.SampleHeterofireRgb(1.0, out hr1, out hg1, out hb1);
                    Assert(hr0 == 0x3C && hg0 == 0xE8 && hb0 == 0xD6, "heterofire q=0.0 must be Jade-Cyan #3CE8D6");
                    Assert(hr0 == hr1 && hg0 == hg1 && hb0 == hb1, "heterofire LUT must wrap seamlessly at 0.0 == 1.0");

                    // 2) Hermite descent curve lands on exact destination anchor at v=6.30s (error <= 0.01 px)
                    Point dest = new Point(960.0, 760.0);
                    Point landed = BtthStageRenderer.ComputeDescentCurve(900.0, 420.0, dest.X, dest.Y, 1080.0, BtthEntranceGate.HandoffStartVSec);
                    Assert(Math.Abs(landed.X - dest.X) < 0.01 && Math.Abs(landed.Y - dest.Y) < 0.01, "Hermite curve endpoint drift");

                    // 3) Stage renderer budgets across L0..L3 + Wait rotating shockwave burst <= MaxWaitParticles + no premature L3 drop
                    BtthStageRenderer r = new BtthStageRenderer(1920, 1080, 0, 2026);
                    BtthEntranceGate g = new BtthEntranceGate(false);
                    r.RenderFrame(g, 1.01, 0.5, 0.72, false, null);
                    Assert(r.LastActiveParticleCount <= BtthStageRenderer.MaxStageParticlesL0, "L0 burst exceeded 2480");
                    // Test Wait shockwave + void-glass obsidian shatter peak (blastElapsed = 0.50s -> t = 4.77s)
                    r.RenderFrame(g, 4.77, 0.5, 0.72, true, null);
                    Assert(r.LastActiveParticleCount > 160 && r.LastActiveParticleCount <= BtthStageRenderer.MaxWaitParticles,
                        "Wait shockwave + void shatter expected (160..MaxWaitParticles], got " + r.LastActiveParticleCount);
                    Assert(r.QualityTier == 0, "Wait shockwave + void shatter must stay locked at highest quality L0");
                    // Test Click detonation of surviving obsidian shards (click at 4.77s, sample at 5.22s)
                    Assert(g.TryPress(4.77), "Click at 4.77s must commit");
                    r.RenderFrame(g, 5.22, 0.5, 0.72, true, null);
                    Assert(r.LastActiveParticleCount <= BtthStageRenderer.MaxStageParticlesL0, "Click detonation exceeded L0 cap");
                    Assert(r.QualityTier == 0, "Click detonation must stay locked at highest quality L0");
                    r.ForceQualityTier(3);
                    r.RenderFrame(g, 5.22, 0.5, 0.72, false, null);
                    Assert(r.LastActiveParticleCount == 0, "L3 must render 0 active particles");
                    r.ReleaseBuffers();

                    // 4) Adaptive docked crown sizing & tight top headroom graceful step-down
                    double cw, ch, hp; bool hid;
                    BtthDockedDecorElement.ComputeAdaptiveCrownSize(720, 1.0, 1.0, 140, out cw, out ch, out hp, out hid);
                    Assert(!hid && cw >= 120 && ch >= 50, "normal dock headroom should show full crown");
                    BtthDockedDecorElement.ComputeAdaptiveCrownSize(720, 1.0, 1.0, 46, out cw, out ch, out hp, out hid);
                    Assert(!hid && ch <= 44, "tight 46 DIP headroom must step down cleanly, got h=" + ch);
                    BtthDockedDecorElement.ComputeAdaptiveCrownSize(720, 1.0, 1.0, 18, out cw, out ch, out hp, out hid);
                    Assert(hid, "18 DIP headroom must safely hide crown without moving Dock");
                });

                Run("G3_BtthStoreIsolationFileBoxWcagAndIntroPersistence", delegate
                {
                    // 1) btth MUST NOT appear in the 10-item Festival dropdown list!
                    for (int i = 0; i < FestivalEngine.AllFestivalKeys.Length; i++)
                    {
                        Assert(!FestivalEngine.IsBtthKey(FestivalEngine.AllFestivalKeys[i]), "btth must NOT pollute AllFestivalKeys dropdown!");
                    }
                    // 2) btth_flame_lotus MUST exist in official Theme Store catalog and resolve palette cleanly
                    List<ThemePackManifest> packs = ThemeStoreManager.GetFallbackOfficialCatalog();
                    ThemePackManifest btthPack = null;
                    for (int i = 0; i < packs.Count; i++)
                    {
                        if (string.Equals(packs[i].Id, "btth_flame_lotus", StringComparison.OrdinalIgnoreCase)) { btthPack = packs[i]; break; }
                    }
                    Assert(btthPack != null && btthPack.FestivalMode == "btth", "btth_flame_lotus store pack missing");
                    FestivalSettings fs = ThemeStoreManager.BuildFestivalSettingsFromPack(btthPack, FestivalSettings.CreateDefault());
                    Assert(FestivalEngine.ResolveActiveFestivalKey(fs) == "btth", "btth store pack failed to resolve active key");
                    Assert(FestivalEngine.GetPalette("btth") != null, "btth palette missing");
                    Assert(!fs.BtthIntroSeen, "staging pack must NOT pre-mark BtthIntroSeen");

                    // 3) FileBox WCAG >= 4.5:1 backing calculation even over worst-case pure white wallpaper!
                    Color textCol = Color.FromRgb(0xE8, 0xF0, 0xF8);
                    Color backCol = Color.FromRgb(0x10, 0x19, 0x26);
                    double safeA = BtthPalette.ComputeSafeBackingAlpha(textCol, backCol, 0.20, 4.5);
                    byte aByte = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(safeA * 255.0)));
                    Color worstComp = BtthPalette.BlendOverOpaque(Color.FromArgb(aByte, backCol.R, backCol.G, backCol.B), Color.FromRgb(255, 255, 255));
                    double cr = BtthPalette.ComputeWcagContrast(textCol, worstComp);
                    Assert(cr >= 4.5, "FileBox worst-case white-wallpaper contrast must be >= 4.5, got " + cr);

                    // 4) Regression check: HideDecor() MUST clear ActiveFestivalKey so SyncPositionOnly never resurrects stale BTTH overlay during drag!
                    FestivalFrameDecorWindow decorWin = new FestivalFrameDecorWindow();
                    try
                    {
                        decorWin.SyncToHost(100, 100, 600, 68, 24, false, 1.0, true, IntPtr.Zero, "btth", 40, false);
                        Assert(decorWin.ActiveFestivalKey == "btth", "expected staged activeKey=btth");
                        decorWin.HideDecor();
                        Assert(decorWin.ActiveFestivalKey == "none", "HideDecor must reset ActiveFestivalKey to none");
                        decorWin.SyncPositionOnly(180, 140, true, 1.0);
                        Assert(!decorWin.IsVisible, "SyncPositionOnly after HideDecor must NEVER show stale BTTH window");
                    }
                    finally
                    {
                        decorWin.ForceClose();
                    }
                });

                Run("G4_BtthTripleGatesHermiteAndLandingIgnition", delegate
                {
                    // 1) Ordered 3-gate crossings (1->2->3), diameter ratios (.72/.46/.28 * D0), C1 continuity & exact calyx landing!
                    BtthTripleGateFx fx = new BtthTripleGateFx();
                    int bw = 1152, bh = 648;
                    double entryX = 580.0, entryY = 240.0, entryVx = 42.0, entryVy = 28.0, entryR0 = 175.0;
                    double targetX = 576.0, targetY = 532.0, targetCw = 192.0, targetCh = 82.0;
                    fx.InitializeFromEntry(bw, bh, entryX, entryY, entryVx, entryVy, entryR0, 0.0, 0.0, 0.0, targetX, targetY, targetCw, targetCh);

                    double d0 = entryR0 * 2.0;
                    int prevHits = 0;
                    for (double v = BtthTripleGateFx.EntryVSec; v <= BtthTripleGateFx.HandoffEndVSec + 0.001; v += 1.0 / 60.0)
                    {
                        fx.AdvanceGateCrossings(v);
                        Assert(fx.HitGateCount >= prevHits, "gate HitGateCount must be monotonic");
                        prevHits = fx.HitGateCount;
                    }
                    Assert(fx.HitGateCount == 3, "all 3 gates must be crossed, got " + fx.HitGateCount);
                    Assert(fx.GetGateHitTime(0) > BtthTripleGateFx.EntryVSec && fx.GetGateHitTime(0) < fx.GetGateHitTime(1) && fx.GetGateHitTime(1) < fx.GetGateHitTime(2),
                        "gate hit timestamps must strictly ascend 1->2->3");

                    // Diameter ratios after each gate's +/-0.12s shrink window
                    BtthLotusPose pAfter1 = fx.SamplePose(fx.GetGateHitTime(0) + 0.13);
                    BtthLotusPose pAfter2 = fx.SamplePose(fx.GetGateHitTime(1) + 0.13);
                    BtthLotusPose pAfter3 = fx.SamplePose(fx.GetGateHitTime(2) + 0.13);
                    double r1 = (pAfter1.Radius * 2.0) / d0;
                    double r2 = (pAfter2.Radius * 2.0) / d0;
                    double r3 = (pAfter3.Radius * 2.0) / d0;
                    Assert(Math.Abs(r1 - 0.72) <= 0.025, "Gate 1 ratio expected ~0.72, got " + r1);
                    Assert(Math.Abs(r2 - 0.46) <= 0.025, "Gate 2 ratio expected ~0.46, got " + r2);
                    Assert(Math.Abs(r3 - 0.28) <= 0.025, "Gate 3 ratio expected ~0.28, got " + r3);

                    // C1 position & velocity continuity across Gate 3 knot (v = 4.56s)
                    double eps = 0.001;
                    BtthLotusPose pBeforeG3 = fx.SamplePose(BtthTripleGateFx.Gate3VSec - eps);
                    BtthLotusPose pAtG3 = fx.SamplePose(BtthTripleGateFx.Gate3VSec);
                    BtthLotusPose pAfterG3 = fx.SamplePose(BtthTripleGateFx.Gate3VSec + eps);
                    double posJump = Math.Sqrt(Math.Pow((pBeforeG3.CalyxX + pAfterG3.CalyxX) * 0.5 - pAtG3.CalyxX, 2)
                                             + Math.Pow((pBeforeG3.CalyxY + pAfterG3.CalyxY) * 0.5 - pAtG3.CalyxY, 2));
                    double velDiff = Math.Sqrt(Math.Pow(pAfterG3.Vx - pBeforeG3.Vx, 2) + Math.Pow(pAfterG3.Vy - pBeforeG3.Vy, 2));
                    double refSpd = Math.Max(100.0, Math.Sqrt(pAtG3.Vx * pAtG3.Vx + pAtG3.Vy * pAtG3.Vy));
                    Assert(posJump <= 0.25, "Gate 3 C0/C1 position kink too large: " + posJump);
                    Assert(velDiff <= Math.Max(4.0, refSpd * 0.05), "Gate 3 velocity kink too large: " + velDiff + " vs ref " + refSpd);

                    // Direct post-Array-3 touchdown glide right onto Dock lotus seat & exact stationary calyx landing at v=5.70s
                    double postG3Dist = Math.Sqrt(Math.Pow(targetX - pAtG3.CalyxX, 2) + Math.Pow(targetY - pAtG3.CalyxY, 2));
                    Assert(postG3Dist >= bh * 0.07 && postG3Dist <= bh * 0.30, "post-Array-3 direct touchdown distance out of range: " + postG3Dist);
                    BtthLotusPose pLand = fx.SamplePose(BtthTripleGateFx.ArriveVSec);
                    double landErr = Math.Sqrt(Math.Pow(pLand.CalyxX - targetX, 2) + Math.Pow(pLand.CalyxY - targetY, 2));
                    double landSpd = Math.Sqrt(pLand.Vx * pLand.Vx + pLand.Vy * pLand.Vy);
                    Assert(landErr <= 1.0, "calyx landing error > 1px: " + landErr);
                    Assert(landSpd <= 2.0, "terminal speed must be <= 2 px/s, got " + landSpd);
                    Assert(Math.Abs(pLand.CrownW - targetCw) <= 1.0 && Math.Abs(pLand.CrownH - targetCh) <= 1.0,
                        "seated crown dimensions drifted from host target");

                    // 2) Dropped-frame multi-gate jump (single jump 2.82 -> 5.20 must cross all 3 arrays with ordered wave ages)
                    BtthTripleGateFx fxDrop = new BtthTripleGateFx();
                    fxDrop.InitializeFromEntry(bw, bh, entryX, entryY, entryVx, entryVy, entryR0, 0.0, 0.0, 0.0, targetX, targetY, targetCw, targetCh);
                    fxDrop.AdvanceGateCrossings(5.20);
                    Assert(fxDrop.HitGateCount == 3, "dropped-frame jump must settle all 3 gates, got " + fxDrop.HitGateCount);
                    double a0 = 5.20 - fxDrop.GetGateHitTime(0);
                    double a1 = 5.20 - fxDrop.GetGateHitTime(1);
                    double a2 = 5.20 - fxDrop.GetGateHitTime(2);
                    Assert(a0 > a1 && a1 > a2 && a2 > 0.0, "dropped-frame wave ages must remain strictly ordered");

                    // 3) Mid-flight Dock drag replanning after Array 3 must NOT rewind HitGateCount and must land on NEW anchor!
                    BtthLotusPose preDrag = fxDrop.SamplePose(5.20);
                    fxDrop.UpdateLiveTarget(5.20, 740.0, 490.0, targetCw, targetCh);
                    BtthLotusPose postDrag = fxDrop.SamplePose(5.20);
                    Assert(fxDrop.HitGateCount == 3, "mid-flight replan must never rewind Gate 3");
                    Assert(Math.Abs(preDrag.CalyxX - postDrag.CalyxX) <= 0.25 && Math.Abs(preDrag.CalyxY - postDrag.CalyxY) <= 0.25,
                        "mid-flight replan caused position jump");
                    BtthLotusPose newLand = fxDrop.SamplePose(BtthTripleGateFx.ArriveVSec);
                    double newErr = Math.Sqrt(Math.Pow(newLand.CalyxX - 740.0, 2) + Math.Pow(newLand.CalyxY - 490.0, 2));
                    Assert(newErr <= 1.0, "replanned target landing error > 1px: " + newErr);

                    // 4) Dock 0.70s 2-stage landing ignition state machine & Esc settled-state bypass
                    BtthDockedDecorElement dockEl = new BtthDockedDecorElement();
                    dockEl.Configure(112, 148, 720, 92, 24, 1.0, 1.0, 140, 1.0, true, false);
                    dockEl.SetAwaitingLanding(true);
                    Assert(dockEl.IgnitionElapsedSec < 0.0 && !dockEl.IsIgnitionSettled, "awaiting state must hold ignition < 0");
                    dockEl.TriggerLandingIgnition();
                    dockEl.Step(0.25);
                    Assert(dockEl.IgnitionElapsedSec >= 0.24 && dockEl.IgnitionElapsedSec < 0.70 && !dockEl.IsIgnitionSettled,
                        "mid-ignition must stay unsettled");
                    dockEl.Step(0.50);
                    Assert(dockEl.IsIgnitionSettled, "ignition must settle at >= 0.70s");
                    dockEl.SetAwaitingLanding(true);
                    dockEl.SetSettledFullState();
                    Assert(dockEl.IsIgnitionSettled, "SetSettledFullState must bypass ignition directly to settled");

                    // 5) Full BtthStageRenderer 3-Array sweep stays strictly within L0 cap (<= 2480) & settles all 3 arrays
                    BtthStageRenderer sr = new BtthStageRenderer(1920, 1080, 0, 2026);
                    BtthEntranceGate sg = new BtthEntranceGate(false);
                    Assert(sg.TryPress(4.77), "stage click must succeed");
                    double[] samples = new double[] { 2.82, 3.24, 4.05, 4.95, 5.40, 5.75 };
                    for (int i = 0; i < samples.Length; i++)
                    {
                        sr.RenderFrame(sg, 4.77 + samples[i], 0.50, 0.80, 192.0, 82.0, false, null);
                        Assert(sr.LastActiveParticleCount <= BtthStageRenderer.MaxStageParticlesL0,
                            "Triple-Gate frame v=" + samples[i] + " exceeded L0 cap: " + sr.LastActiveParticleCount);
                    }
                    Assert(sr.TripleGate.HitGateCount == 3, "stage renderer must cross all 3 gates");
                    sr.ReleaseBuffers();
                });

                // ==================== GROUP H: MUSIC NEON VISUALIZER & GLASS CLOCK WIDGETS ====================
                Run("H1_MusicFftSpectrumClockLunarAndWidgetConfig", delegate
                {
                    // 1) Silence PCM produces zeroed 32-band spectrum
                    int n = SystemAudioSpectrumEngine.FftSize;
                    float[] pcm = new float[n];
                    float[] bands = new float[SystemAudioSpectrumEngine.BandCount];
                    SystemAudioSpectrumEngine.ComputeSpectrumBandsFromPcm(pcm, 48000, bands);
                    float silenceMax = 0f;
                    for (int i = 0; i < bands.Length; i++) if (bands[i] > silenceMax) silenceMax = bands[i];
                    Assert(silenceMax < 0.001f, "silence must produce zero spectrum, got " + silenceMax);

                    // 2) 440 Hz sine wave concentrates energy in low-mid bands, not high treble
                    for (int i = 0; i < n; i++) pcm[i] = (float)(0.8 * Math.Sin(2.0 * Math.PI * 440.0 * i / 48000.0));
                    SystemAudioSpectrumEngine.ComputeSpectrumBandsFromPcm(pcm, 48000, bands);
                    float peak440 = 0f; int peak440Idx = 0;
                    for (int i = 0; i < bands.Length; i++) { if (bands[i] > peak440) { peak440 = bands[i]; peak440Idx = i; } }
                    Assert(peak440 > 0.35f, "440Hz FFT peak too low: " + peak440);
                    Assert(peak440Idx >= 8 && peak440Idx <= 16, "440Hz peak band out of expected range: " + peak440Idx);
                    Assert(bands[30] < 0.12f, "440Hz leaked into top treble band: " + bands[30]);

                    // 3) 3200 Hz sine wave shifts peak cleanly to upper bands, not bass
                    for (int i = 0; i < n; i++) pcm[i] = (float)(0.8 * Math.Sin(2.0 * Math.PI * 3200.0 * i / 48000.0));
                    SystemAudioSpectrumEngine.ComputeSpectrumBandsFromPcm(pcm, 48000, bands);
                    float peak3200 = 0f; int peak3200Idx = 0;
                    for (int i = 0; i < bands.Length; i++) { if (bands[i] > peak3200) { peak3200 = bands[i]; peak3200Idx = i; } }
                    Assert(peak3200 > 0.35f, "3200Hz FFT peak too low: " + peak3200);
                    Assert(peak3200Idx > peak440Idx + 6, "3200Hz peak must sit well above 440Hz peak (" + peak3200Idx + " vs " + peak440Idx + ")");
                    Assert(bands[1] < 0.12f, "3200Hz leaked into bass band: " + bands[1]);

                    // 4) Chinese Lunar calendar & 24h/12h clock formatting
                    string lunar = ClockWidgetWindow.FormatChineseLunarDate(new DateTime(2026, 12, 11));
                    Assert(!string.IsNullOrEmpty(lunar) && lunar.StartsWith("农历"), "unexpected lunar string: " + lunar);
                    string hhmm, ss, ampm;
                    ClockWidgetWindow.FormatClockParts(new DateTime(2026, 12, 11, 21, 5, 9), true, out hhmm, out ss, out ampm);
                    Assert(hhmm == "21:05" && ss == "09" && ampm == "", "24h format mismatch: " + hhmm + ":" + ss + " " + ampm);
                    ClockWidgetWindow.FormatClockParts(new DateTime(2026, 12, 11, 21, 5, 9), false, out hhmm, out ss, out ampm);
                    Assert(hhmm == "09:05" && ss == "09" && ampm == "PM", "12h PM format mismatch: " + hhmm + ":" + ss + " " + ampm);
                    ClockWidgetWindow.FormatClockParts(new DateTime(2026, 12, 11, 0, 0, 0), false, out hhmm, out ss, out ampm);
                    Assert(hhmm == "12:00" && ss == "00" && ampm == "AM", "12h midnight format mismatch: " + hhmm + ":" + ss + " " + ampm);

                    // 5) Independent widget toggles & style normalization round-trip through config save/load
                    GlassDeskConfig wcfg = GlassDeskConfig.CreateDefault();
                    wcfg.MusicWidget.Enabled = false;
                    wcfg.MusicWidget.VisualMode = "ring";
                    wcfg.MusicWidget.ColorScheme = "btth";
                    wcfg.MusicWidget.ScalePercent = 120;
                    wcfg.ClockWidget.Enabled = true;
                    wcfg.ClockWidget.Style = "neon";
                    wcfg.ClockWidget.Use24Hour = false;
                    wcfg.ClockWidget.ShowSeconds = false;
                    wcfg.ClockWidget.ShowLunar = true;
                    string err;
                    Assert(AppDataStore.TrySave(wcfg, out err), "widget config save failed: " + err);
                    GlassDeskConfig wloaded = AppDataStore.Load();
                    Assert(wloaded.MusicWidget != null && !wloaded.MusicWidget.Enabled && wloaded.MusicWidget.VisualMode == "ring" && wloaded.MusicWidget.ColorScheme == "btth" && wloaded.MusicWidget.ScalePercent == 120,
                        "MusicWidget config failed round-trip");
                    Assert(wloaded.ClockWidget != null && wloaded.ClockWidget.Enabled && wloaded.ClockWidget.Style == "neon" && !wloaded.ClockWidget.Use24Hour && !wloaded.ClockWidget.ShowSeconds && wloaded.ClockWidget.ShowLunar,
                        "ClockWidget config failed round-trip");
                    Assert(MusicWidgetSettings.NormalizeVisualMode("unknown") == "bars", "invalid visual mode must fallback to bars");
                    Assert(ClockWidgetSettings.NormalizeStyle("unknown") == "glass", "invalid clock style must fallback to glass");
                });

                Run("Q01_WeeklyGateDoesNotRewriteOfficialReadings", delegate
                {
                    DateTime n = DateTime.UtcNow;
                    foreach (string pk in new string[] { "gemini", "chatgpt", "claude" })
                    {
                        var raw = new AiProviderSnapshot { ProviderKey=pk, FiveHourPercent=0, SevenDayPercent=100, SevenDayResetUtc=n.AddDays(1), SourceKind="live_api" };
                        var view = AiQuotaMonitorService.ApplyAccountManualAndRollover(raw,null,n);
                        Assert(view.FiveHourPercent == 100 && raw.FiveHourPercent == 0 && view.SevenDayResetUtc == n.AddDays(1),"weekly cap bypassed or raw reading lost");
                        raw.SevenDayPercent=99;
                        Assert(AiQuotaMonitorService.ApplyAccountManualAndRollover(raw,null,n).FiveHourPercent==0,"gate failed to release");
                    }
                });
                Run("Q02_CodexPercentIsNotAFraction", delegate {
                    var s=AiQuotaMonitorService.ParseChatGptUsageJson("{\"primary_window\":{\"used_percent\":1},\"secondary_window\":{\"used_percent\":0.5}}",DateTime.UtcNow);
                    Assert(s.FiveHourPercent==1 && s.SevenDayPercent==0.5,"1 percent reported as exhausted");
                });
                Run("Q03_CodexReplayingSameLineKeepsDeadline", delegate {
                    string line="{\"timestamp\":\"2026-12-11T09:00:00-08:00\",\"payload\":{\"rate_limits\":{\"primary\":{\"used_percent\":10,\"reset_after_seconds\":3600}}}}";
                    DateTime n=new DateTime(2026,12,11,17,0,0,DateTimeKind.Utc);
                    var s=AiQuotaMonitorService.ParseCodexSessionRateLimitJson(line,n.AddMinutes(9));
                    Assert(s.LastUpdatedUtc==n && s.FiveHourResetUtc==n.AddHours(1),"rereading log extended countdown");
                });
                Run("Q04_CodexWeeklyOnlyAndNonCodexLimit", delegate {
                    var s=AiQuotaMonitorService.ParseCodexSessionRateLimitJson("{\"rate_limits\":{\"primary\":{\"window_minutes\":10080,\"used_percent\":43}}}",DateTime.UtcNow);
                    Assert(s.SevenDayPercent==43 && s.FiveHourPercent<0,"weekly window confused with 5h");
                    Assert(AiQuotaMonitorService.ParseCodexSessionRateLimitJson("{\"rate_limits\":{\"limit_id\":\"other\",\"primary\":{\"used_percent\":66}}}",DateTime.UtcNow)==null,"foreign window reused");
                });
                Run("Q05_AbsoluteResetVariants", delegate {
                    DateTime n=new DateTime(2026,12,11,17,0,0,DateTimeKind.Utc);
                    var s=AiQuotaMonitorService.ParseChatGptUsageJson("{\"primary_window\":{\"used_percent\":2,\"reset_at\":\"2026-12-11T10:00:00-08:00\",\"reset_after_seconds\":99},\"secondary_window\":{\"used_percent\":3,\"resets_at\":1800000000000}}",n);
                    Assert(s.FiveHourResetUtc==n.AddHours(1) && s.SevenDayResetUtc==new DateTime(2027,1,15,8,0,0,DateTimeKind.Utc),"wrong ISO or ms deadline");
                });
                Run("Q06_SingleBucketDoesNotInventSecondWindow", delegate {
                    var s=AiQuotaMonitorService.ParseAgyUsageJson("{\"groups\":[{\"name\":\"Gemini\",\"buckets\":[{\"window\":\"5h\",\"remaining_fraction\":0.2}]}]}",DateTime.UtcNow);
                    Assert(s.SevenDayPercent<0 && s.FiveHourPercent==80,"duplicated daily data into week");
                });
                Run("Q07_UnknownAndLastSecondAreNotRestored", delegate {
                    var n=DateTime.UtcNow;
                    Assert(!AiQuotaMonitorService.FormatResetSummary(null,n,true).Contains("满"),"unknown time shown as full");
                    Assert(AiQuotaMonitorService.FormatResetSummary(n.AddMilliseconds(210),n,true).StartsWith("00:00:01"),"restored early");
                    Assert(AiQuotaMonitorService.ComputeRemainingPercent(double.NaN)<0,"NaN leaked");
                });
                Run("Q08_ManualNextMinuteDoesNotSkipADay", delegate {
                    var n=new DateTime(2026,12,11,10,2,45,DateTimeKind.Local).ToUniversalTime();
                    Assert(AiQuotaMonitorService.ParseFlexibleResetInput("10:03",false,300,n)==n.AddSeconds(15),"skipped next minute");
                });
                Run("Q09_BadOrTruncatedPayload", delegate {
                    Assert(AiQuotaMonitorService.ParseChatGptUsageJson("{\"primary_window\":{\"used_percent\":",DateTime.UtcNow)==null,"truncated response became available");
                    Assert(AiQuotaMonitorService.ParseChatGptUsageJson("{\"primary_window\":{\"used_percent\":\"NaN\"}}",DateTime.UtcNow)==null,"bad percent accepted");
                });
                Run("Q10_ExpiredOnlineSnapshotRequiresSync", delegate {
                    var n=DateTime.UtcNow;
                    var raw=new AiProviderSnapshot { SourceKind="live_api", FiveHourPercent=90, FiveHourResetUtc=n, SevenDayPercent=20 };
                    var view=AiQuotaMonitorService.ApplyAccountManualAndRollover(raw,null,n);
                    Assert(view.FiveHourPercent<0 && view.SevenDayPercent==20,"restored without confirmation");
                });

                Run("Q11_WeeklyLimitInCompactWidget",delegate {
                    var w=new AiQuotaWidgetWindow(null);
                    try {
                        DateTime n=DateTime.UtcNow;
                        w.SetSimulatedPreview(new List<AiProviderSnapshot>{ new AiProviderSnapshot{ProviderKey="gemini",AccountId="test",SourceKind="live_api",FiveHourPercent=0,SevenDayPercent=100,SevenDayResetUtc=n.AddHours(8)} },n);
                        w.SetCompactMode(true);
                        var label=(System.Windows.Controls.TextBlock)typeof(AiQuotaWidgetWindow).GetField("_compactSummaryTxt",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).GetValue(w);
                        Assert(label.Text.Contains("0%") && !label.Text.Contains("100%"),"compact view still reports full");
                    } finally { w.ForceClose(); }
                });
                Run("Q12_GeminiRebindDoesNotInheritOtherAccount",delegate {
                    var x=AiQuotaAccountConfig.CreateDefaultForProvider("gemini","A",true);
                    var y=AiQuotaAccountConfig.CreateIsolatedAccount("gemini","B",sandbox);
                    var accounts=new List<AiQuotaAccountConfig>{x,y};
                    var s=new AiProviderSnapshot {SourceKind="live_api",ProviderKey="gemini",FiveHourPercent=20,SevenDayPercent=84};
                    bool changed;
                    var n=DateTime.UtcNow;
                    AiQuotaMonitorService.ResolveGeminiAccountWithAntigravity(x,accounts,"a@example.test",s,false,n,out changed);
                    Assert(AiQuotaMonitorService.ResolveGeminiAccountWithAntigravity(x,accounts,"",s,false,n,out changed).SourceKind=="cached_snapshot" && !changed,"anonymous account overwrote owned slot");
                    AiQuotaMonitorService.ResolveGeminiAccountWithAntigravity(y,accounts,"a@example.test",s,true,n,out changed);
                    Assert(!x.HasCachedSnapshot && y.HasCachedSnapshot && x.BoundEmail=="","old owner retains transferred data");
                });
                Run("Q13_LogFallbackUsesNewestObservationNotFileOrder",delegate {
                    var x=AiQuotaAccountConfig.CreateIsolatedAccount("chatgpt","test",sandbox);
                    string dir=Path.Combine(x.ProfileDir,"sessions");
                    Directory.CreateDirectory(dir);
                    string file=Path.Combine(dir,"test.jsonl");
                    var n=DateTime.UtcNow;
                    File.WriteAllText(file,"{\"timestamp\":\""+n.AddMinutes(-1).ToString("o")+"\",\"rate_limits\":{\"primary\":{\"used_percent\":17,\"reset_after_seconds\":7200}}}\n"+
                        "{\"timestamp\":\""+n.AddHours(-7).ToString("o")+"\",\"rate_limits\":{\"primary\":{\"used_percent\":2,\"reset_after_seconds\":7200}}}");
                    var s=AiQuotaMonitorService.ProbeAccount(x);
                    Assert(s.SourceKind=="local_log" && s.FiveHourPercent==17,"outdated record chosen from a recently modified file");
                });
                Run("Q14_NoInventedLifetimeOrCrossGroupQuota", delegate {
                    var n=DateTime.UtcNow;
                    Assert(AiQuotaMonitorService.ParseAgyUsageJson("{\"groups\":[{\"name\":\"Other\",\"buckets\":[{\"remaining_fraction\":1}]}]}",n)==null,"borrowed other provider");
                    Assert(AiQuotaMonitorService.ParseFlexibleResetInput("999h",false,300,n)==null,"impossible timer was silently clamped");
                    Assert(AiQuotaMonitorService.ParseCodexSessionRateLimitJson("{\"rate_limits\":{\"primary\":{\"used_percent\":9,\"reset_after_seconds\":3600}}}",n).FiveHourResetUtc==null,"undated log restarted timer");
                });
                Run("Q15_WindowSwappedAndSubPercent",delegate {
                    var n=DateTime.UtcNow;
                    var s=AiQuotaMonitorService.ParseCodexSessionRateLimitJson("{\"rate_limits\":{\"limit_id\":\"codex\",\"primary\":{\"window_minutes\":10080,\"used_percent\":99.99},\"secondary\":{\"window_minutes\":300,\"used_percent\":34}}}",n);
                    Assert(s.SevenDayPercent==99.99 && s.FiveHourPercent==34 && AiQuotaMonitorService.ComputeRemainingPercent(s.SevenDayPercent)>0,"nonempty incorrectly blocked");
                });
                Run("P01_ClockSameSecondAfterSleep",delegate {
                    var w=new ClockWidgetWindow(null);
                    try {
                        var flags=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
                        var m=typeof(ClockWidgetWindow).GetMethod("UpdateClockTextForTime",flags);
                        DateTime n=new DateTime(2026,12,11,10,19,30);
                        m.Invoke(w,new object[]{n,true});
                        var text=(System.Windows.Controls.TextBlock)typeof(ClockWidgetWindow).GetField("_timeMainTxt",flags).GetValue(w);
                        string old=text.Text;
                        m.Invoke(w,new object[]{n.AddMinutes(1),false});
                        Assert(old!=text.Text,"same seconds masked a minute transition");
                    } finally { w.ForceClose(); }
                });
                Run("Q16_CodexExplicitBlockBeatsRoundedPercent",delegate {
                    var n=DateTime.UtcNow;
                    var raw=AiQuotaMonitorService.ParseChatGptUsageJson("{\"rate_limit\":{\"allowed\":false,\"limit_reached\":true,\"primary_window\":{\"used_percent\":0},\"secondary_window\":{\"used_percent\":99.9}}}",n);
                    Assert(AiQuotaMonitorService.ApplyAccountManualAndRollover(raw,null,n).FiveHourPercent==100,"server explicitly denied use");
                });
                Run("Q17_ExpiredInactiveCacheWithoutReset",delegate {
                    var x=AiQuotaAccountConfig.CreateDefaultForProvider("gemini","",true);
                    x.HasCachedSnapshot=true;
                    DateTime n=DateTime.UtcNow;
                    x.CachedSyncedIsoUtc=n.AddDays(-8).ToString("o");
                    var s=AiQuotaMonitorService.BuildCachedSnapshot(x,n);
                    Assert(s.FiveHourPercent<0 && s.SevenDayPercent<0,"indefinite cached full availability");
                });
                Run("Q18_SerialRefreshAccountRemoval",delegate {
                    var svc=new AiQuotaMonitorService();
                    var cfg=AiQuotaWidgetSettings.CreateDefault();
                    var x=AiQuotaAccountConfig.CreateIsolatedAccount("chatgpt","local",sandbox);
                    var y=AiQuotaAccountConfig.CreateIsolatedAccount("chatgpt","other",sandbox);
                    cfg.Accounts=new List<AiQuotaAccountConfig>{x,y};
                    int callbacks=0;
                    int ui=Thread.CurrentThread.ManagedThreadId;
                    int callbackThread=-1;
                    svc.RefreshSingleAccountAsync(x,cfg,false,delegate{callbacks++;},null);
                    svc.RefreshSingleAccountAsync(y,cfg,false,delegate{callbackThread=Thread.CurrentThread.ManagedThreadId;callbacks++;},null);
                    cfg.Accounts.Remove(x);
                    Await(delegate{return callbacks==2 && !svc.IsRefreshing;});
                    Assert(callbackThread==ui && svc.GetCachedSnapshot(x.Id)==null && svc.GetCachedSnapshot(y.Id)!=null,"late result or wrong dispatcher");
                });
                Run("Q19_AccurateMultiDayRemainder",delegate {
                    var n=DateTime.UtcNow;
                    string text=AiQuotaMonitorService.FormatResetSummary(n.AddHours(49).AddMinutes(52),n,true);
                    Assert(text.Contains("52分"),"nearly one hour missing from countdown");
                });
                Run("H2_AiQuotaParsersCountdownAndConfig", delegate
                {
                    DateTime nowUtc = new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);

                    // 1) Anthropic OAuth usage JSON parsing (fraction + ISO UTC resets_at)
                    string claudeJson = "{\"five_hour\":{\"utilization\":0.38,\"resets_at\":\"2026-12-11T15:25:00Z\"},\"seven_day\":{\"utilization\":0.64,\"resets_at\":\"2026-12-15T08:00:00Z\"}}";
                    AiProviderSnapshot cl = AiQuotaMonitorService.ParseAnthropicUsageJson(claudeJson, nowUtc);
                    Assert(cl != null && Math.Abs(cl.FiveHourPercent - 38.0) < 0.2 && Math.Abs(cl.SevenDayPercent - 64.0) < 0.2,
                        "Claude usage JSON parse failed");
                    Assert(cl.FiveHourResetUtc.HasValue && Math.Abs((cl.FiveHourResetUtc.Value - nowUtc).TotalMinutes - 205.0) < 1.0,
                        "Claude 5h reset time mismatch");

                    // 2) OpenAI ChatGPT / Codex WHAM JSON + local Codex session JSONL rate_limits
                    string cgJson = "{\"plan_type\":\"plus\",\"rate_limit\":{\"primary_window\":{\"limit_window_seconds\":18000,\"used_percent\":24,\"reset_after_seconds\":7200},\"secondary_window\":{\"limit_window_seconds\":604800,\"used_percent\":51,\"reset_after_seconds\":345600}}}";
                    AiProviderSnapshot cg = AiQuotaMonitorService.ParseChatGptUsageJson(cgJson, nowUtc);
                    Assert(cg != null && Math.Abs(cg.FiveHourPercent - 24.0) < 0.2 && Math.Abs(cg.SevenDayPercent - 51.0) < 0.2,
                        "ChatGPT WHAM JSON parse failed");
                    string codexLine = "{\"type\":\"event_msg\",\"payload\":{\"rate_limits\":{\"primary\":{\"used_percent\":42.5,\"reset_after_seconds\":5400},\"secondary\":{\"used_percent\":77.0,\"reset_after_seconds\":259200}}}}";
                    AiProviderSnapshot cgLog = AiQuotaMonitorService.ParseCodexSessionRateLimitJson(codexLine, nowUtc);
                    Assert(cgLog != null && cgLog.SourceKind == "local_log" && Math.Abs(cgLog.FiveHourPercent - 42.5) < 0.2 && Math.Abs(cgLog.SevenDayPercent - 77.0) < 0.2,
                        "Codex local JSONL rate_limits parse failed");

                    // 3) Gemini quota bucket JSON parsing (remainingFraction -> used %)
                    string gmJson = "{\"buckets\":[{\"modelId\":\"gemini-2.5-pro\",\"remainingFraction\":0.72,\"resetTime\":\"2026-12-11T16:30:00Z\"},{\"modelId\":\"gemini-weekly\",\"remainingFraction\":0.55,\"resetTime\":\"2026-12-16T12:00:00Z\"}]}";
                    AiProviderSnapshot gm = AiQuotaMonitorService.ParseGeminiQuotaJson(gmJson, nowUtc);
                    Assert(gm != null && Math.Abs(gm.FiveHourPercent - 28.0) < 0.2 && Math.Abs(gm.SevenDayPercent - 45.0) < 0.2,
                        "Gemini bucket JSON parse failed");

                    // 4) Manual calibration + expired rolling window auto-reset + countdown formatting
                    AiProviderCalibration cal = AiProviderCalibration.CreateDefault(AiQuotaMonitorService.KeyClaude);
                    cal.UseManualOverride = true;
                    cal.FiveHourPercent = 82.0;
                    cal.FiveHourResetIsoUtc = nowUtc.AddMinutes(-5).ToString("o"); // already expired!
                    cal.SevenDayPercent = 48.0;
                    cal.SevenDayResetIsoUtc = nowUtc.AddHours(50).ToString("o");
                    AiProviderSnapshot eff = AiQuotaMonitorService.ApplyManualAndRollover(null, cal, nowUtc);
                    Assert(eff.FiveHourPercent == 0.0 && !eff.FiveHourResetUtc.HasValue, "expired 5h window must auto-reset to 0%");
                    Assert(Math.Abs(eff.SevenDayPercent - 48.0) < 0.2 && eff.SevenDayResetUtc.HasValue, "active 7d window must remain active");

                    // 4a) Unchecked UseManualOverride must NEVER leak stale calibration timestamps onto unlinked providers!
                    AiProviderCalibration staleCal = AiProviderCalibration.CreateDefault(AiQuotaMonitorService.KeyGemini);
                    staleCal.UseManualOverride = false;
                    staleCal.FiveHourPercent = 5.0;
                    staleCal.FiveHourResetIsoUtc = nowUtc.AddHours(3).ToString("o");
                    AiProviderSnapshot unlinkedLive = new AiProviderSnapshot { ProviderKey = AiQuotaMonitorService.KeyGemini, DisplayName = "Gemini", FiveHourPercent = -1.0, SevenDayPercent = -1.0, SourceKind = "unlinked" };
                    AiProviderSnapshot strictEff = AiQuotaMonitorService.ApplyManualAndRollover(unlinkedLive, staleCal, nowUtc);
                    Assert(strictEff.SourceKind == "unlinked" && strictEff.FiveHourPercent < 0.0 && !strictEff.FiveHourResetUtc.HasValue,
                        "unchecked manual calibration must NEVER leak stale numbers onto unlinked provider");

                    string fmt5 = AiQuotaMonitorService.FormatResetSummary(nowUtc.AddMinutes(135), nowUtc, true);
                    Assert(fmt5.StartsWith("02:15:00"), "5h countdown format unexpected: " + fmt5);
                    string fmt7 = AiQuotaMonitorService.FormatResetSummary(nowUtc.AddHours(50), nowUtc, true);
                    Assert(fmt7.Contains("2天2时"), "7d countdown format unexpected: " + fmt7);

                    // 4b) Remaining-quota math (100 - used) & flexible reset input ("140" mins and "16:30" HH:mm)
                    Assert(Math.Abs(AiQuotaMonitorService.ComputeRemainingPercent(38.0) - 62.0) < 0.1, "remaining% mismatch");
                    Assert(Math.Abs(AiQuotaMonitorService.ComputeRemainingPercent(0.0) - 100.0) < 0.1, "0 used must equal 100% remaining");
                    Assert(AiQuotaMonitorService.ComputeRemainingPercent(-1.0) < 0.0, "unknown must stay < 0");
                    DateTime? fMin = AiQuotaMonitorService.ParseFlexibleResetInput("140", false, 300.0, nowUtc);
                    Assert(fMin.HasValue && Math.Abs((fMin.Value - nowUtc).TotalMinutes - 140.0) < 0.5, "flexible minutes parse mismatch");
                    DateTime? fClock = AiQuotaMonitorService.ParseFlexibleResetInput("16:30", false, 300.0, nowUtc);
                    Assert(fClock.HasValue && fClock.Value > nowUtc, "flexible HH:mm parse must resolve future UTC timestamp");

                    // 5) AiQuotaWidgetSettings round-trip save/load persistence
                    GlassDeskConfig acfg = GlassDeskConfig.CreateDefault();
                    acfg.AiQuotaWidget.Enabled = false;
                    acfg.AiQuotaWidget.CompactMode = true;
                    acfg.AiQuotaWidget.CornerRadius = 18.0;
                    acfg.AiQuotaWidget.RefreshIntervalMinutes = 5;
                    acfg.AiQuotaWidget.Calibrations.Add(cal);
                    string err;
                    Assert(AppDataStore.TrySave(acfg, out err), "AiQuota config save failed: " + err);
                    GlassDeskConfig aloaded = AppDataStore.Load();
                    Assert(aloaded.AiQuotaWidget != null && !aloaded.AiQuotaWidget.Enabled && aloaded.AiQuotaWidget.CompactMode && Math.Abs(aloaded.AiQuotaWidget.CornerRadius - 18.0) < 0.1 && aloaded.AiQuotaWidget.RefreshIntervalMinutes == 5,
                        "AiQuota config failed round-trip");
                    Assert(aloaded.AiQuotaWidget.FindCalibration(AiQuotaMonitorService.KeyClaude) != null, "AiQuota calibration missing after load");
                });

                Run("H3_ClaudeDesktopPlanUsageAndMiniCharmMode", delegate
                {
                    DateTime nowUtc = new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);

                    // 1) Empty Claude Desktop plan-usage-history samples cleanly return null
                    string emptyHist = "{\"version\":2,\"samples\":[{\"t\":1796916044776,\"org\":\"abc\",\"u\":{}}]}";
                    Assert(AiQuotaMonitorService.ParseClaudePlanUsageHistoryJson(emptyHist, nowUtc) == null,
                        "empty Claude Desktop plan-usage-history must return null");

                    // 2) Populated Claude Desktop plan-usage-history extracts latest 5h & 7d quotas
                    string liveHist = "{\"version\":2,\"samples\":[{\"t\":1796916000000,\"u\":{\"five_hour\":{\"utilization\":0.15,\"resets_at\":\"2026-12-11T15:00:00Z\"}}},{\"t\":1796916044776,\"u\":{\"five_hour\":{\"utilization\":0.28,\"resets_at\":\"2026-12-11T16:10:00Z\"},\"seven_day\":{\"utilization\":0.44,\"resets_at\":\"2026-12-16T00:00:00Z\"}}}]}";
                    AiProviderSnapshot cld = AiQuotaMonitorService.ParseClaudePlanUsageHistoryJson(liveHist, nowUtc);
                    Assert(cld != null && Math.Abs(cld.FiveHourPercent - 28.0) < 0.2 && Math.Abs(cld.SevenDayPercent - 44.0) < 0.2,
                        "populated Claude Desktop plan-usage-history failed parse");
                    Assert(Math.Abs(AiQuotaMonitorService.ComputeRemainingPercent(cld.FiveHourPercent) - 72.0) < 0.2,
                        "Claude Desktop remaining% mismatch");

                    // 3) All 11 themes render PanelMiniCharmElement cleanly with zero exceptions
                    string[] allThemes = new string[] { "btth", "starry", "christmas", "sakura", "spring_festival", "mid_autumn", "valentine", "new_year", "halloween", "minecraft", "naiwa" };
                    PanelMiniCharmElement charm = new PanelMiniCharmElement { Width = 420, Height = 260 };
                    for (int i = 0; i < allThemes.Length; i++)
                    {
                        charm.Configure(allThemes[i], 32, 32, 340, 180, 0.9, (i % 2 == 0), false);
                        charm.Step(0.05);
                        DrawingVisual dv = new DrawingVisual();
                        using (DrawingContext dc = dv.RenderOpen())
                        {
                            charm.Measure(new Size(420, 260));
                            charm.Arrange(new Rect(0, 0, 420, 260));
                            VisualBrush vb = new VisualBrush(charm);
                            dc.DrawRectangle(vb, null, new Rect(0, 0, 420, 260));
                        }
                    }
                });

                Run("H4_MultiAccountIsolationMigrationAndTabSwitching", delegate
                {
                    // 1) Legacy v2.2.x config without Accounts list auto-migrates 3 defaults + preserves enabled manual calibration ONLY
                    AiQuotaWidgetSettings legacy = AiQuotaWidgetSettings.CreateDefault();
                    legacy.Accounts = new List<AiQuotaAccountConfig>();
                    legacy.ShowGemini = false;
                    AiProviderCalibration calOn = AiProviderCalibration.CreateDefault("claude");
                    calOn.UseManualOverride = true; calOn.FiveHourPercent = 25.0;
                    AiProviderCalibration calOff = AiProviderCalibration.CreateDefault("gemini");
                    calOff.UseManualOverride = false; calOff.FiveHourPercent = 15.0;
                    legacy.Calibrations = new List<AiProviderCalibration> { calOn, calOff };
                    legacy.EnsureAccountsInitialized();
                    Assert(legacy.Accounts.Count == 3, "legacy migration must create 3 default accounts");
                    AiQuotaAccountConfig clDef = legacy.FindAccountById("default-claude");
                    AiQuotaAccountConfig gmDef = legacy.FindAccountById("default-gemini");
                    Assert(clDef != null && clDef.UseManualOverride && Math.Abs(clDef.FiveHourPercent - 25.0) < 0.1, "active legacy calibration must migrate");
                    Assert(gmDef != null && !gmDef.Visible && !gmDef.UseManualOverride, "disabled legacy calibration must stay off");

                    // 2) Isolated multi-account creation uses strictly separate profile dirs & correct official env var scripts
                    string isoRoot = Path.Combine(sandbox, "ai_profiles_test");
                    AiQuotaAccountConfig gpt2 = AiQuotaAccountConfig.CreateIsolatedAccount("chatgpt", "GPT 副号", isoRoot);
                    AiQuotaAccountConfig cl2 = AiQuotaAccountConfig.CreateIsolatedAccount("claude", "Claude 工作", isoRoot);
                    AiQuotaAccountConfig gm2 = AiQuotaAccountConfig.CreateIsolatedAccount("gemini", "Gemini 2", isoRoot);
                    Assert(!string.IsNullOrEmpty(gpt2.ProfileDir) && gpt2.ProfileDir != cl2.ProfileDir, "isolated accounts must have unique ProfileDir");

                    string psGpt = AiQuotaMonitorService.BuildIsolatedLoginPowerShellScript("chatgpt", gpt2.ProfileDir, gpt2.Label);
                    string psCl  = AiQuotaMonitorService.BuildIsolatedLoginPowerShellScript("claude", cl2.ProfileDir, cl2.Label);
                    string psGm  = AiQuotaMonitorService.BuildIsolatedLoginPowerShellScript("gemini", gm2.ProfileDir, gm2.Label);
                    Assert(psGpt.Contains("$env:CODEX_HOME") && psGpt.Contains("codex login"), "ChatGPT login script missing CODEX_HOME");
                    Assert(psCl.Contains("$env:CLAUDE_CONFIG_DIR") && psCl.Contains("@anthropic-ai/claude-code"), "Claude login script missing CLAUDE_CONFIG_DIR");
                    Assert(psGm.Contains("agyExe logout") && psGm.Contains("agyExe login"), "extra Gemini slot script must switch via official agy login");

                    // 3) Strict isolation check: empty isolated Codex profile must NEVER read default home credentials!
                    Directory.CreateDirectory(gpt2.ProfileDir);
                    Assert(!AiQuotaMonitorService.HasCredentialsForAccount(gpt2), "empty isolated account must report no credentials");

                    // 4) Persistence round-trip for DisplayMode="tabs", multi-accounts & per-provider selected account IDs
                    GlassDeskConfig mcfg = GlassDeskConfig.CreateDefault();
                    mcfg.AiQuotaWidget.DisplayMode = "tabs";
                    mcfg.AiQuotaWidget.Accounts.Add(gpt2);
                    mcfg.AiQuotaWidget.SetSelectedAccountId("chatgpt", gpt2.Id);
                    string err;
                    Assert(AppDataStore.TrySave(mcfg, out err), "multi-account config save failed: " + err);
                    GlassDeskConfig mloaded = AppDataStore.Load();
                    Assert(mloaded.AiQuotaWidget.DisplayMode == "tabs", "DisplayMode=tabs failed round-trip");
                    Assert(mloaded.AiQuotaWidget.FindAccountById(gpt2.Id) != null, "isolated account missing after load");
                    Assert(mloaded.AiQuotaWidget.GetSelectedAccountId("chatgpt") == gpt2.Id, "selected tab account ID failed round-trip");
                });

                Run("H5_AgyUsageJsonAndLoadCodeAssistParsing", delegate
                {
                    DateTime now = new DateTime(2026, 12, 11, 16, 0, 0, DateTimeKind.Utc);

                    // 1) Official `agy usage --json` envelope selects Gemini Models group & converts remaining_fraction -> used %
                    string agySample =
                        "{\"status\":\"SUCCESS\",\"command\":{\"name\":\"usage\",\"data\":{\"groups\":[" +
                        "{\"name\":\"Claude and GPT models\",\"buckets\":[{\"id\":\"3p-5h\",\"window\":\"5h\",\"remaining_fraction\":1,\"reset_time\":\"1970-01-01T00:00:00Z\"}]}," +
                        "{\"name\":\"Gemini Models\",\"buckets\":[" +
                        "{\"id\":\"gemini-weekly\",\"name\":\"Weekly Limit Remaining\",\"window\":\"weekly\",\"remaining_fraction\":0.10215,\"reset_time\":\"2026-12-15T13:18:00Z\"}," +
                        "{\"id\":\"gemini-5h\",\"name\":\"Five Hour Limit Remaining\",\"window\":\"5h\",\"remaining_fraction\":0.2611,\"reset_time\":\"2026-12-11T16:55:01Z\"}" +
                        "]}]}}}";
                    AiProviderSnapshot s = AiQuotaMonitorService.ParseAgyUsageJson(agySample, now);
                    Assert(s != null && s.SourceKind == "live_api" && s.PlanLabel == "Antigravity", "ParseAgyUsageJson failed to parse live envelope");
                    Assert(Math.Abs(AiQuotaMonitorService.ComputeRemainingPercent(s.FiveHourPercent) - 26.1) < 0.15, "5h remaining expected ~26.1%, got " + AiQuotaMonitorService.ComputeRemainingPercent(s.FiveHourPercent));
                    Assert(Math.Abs(AiQuotaMonitorService.ComputeRemainingPercent(s.SevenDayPercent) - 10.2) < 0.15, "7d remaining expected ~10.2%, got " + AiQuotaMonitorService.ComputeRemainingPercent(s.SevenDayPercent));
                    Assert(s.FiveHourResetUtc.HasValue && s.FiveHourResetUtc.Value.Hour == 16 && s.FiveHourResetUtc.Value.Minute == 55, "5h reset timestamp mismatch");
                    Assert(s.SevenDayResetUtc.HasValue && s.SevenDayResetUtc.Value.Day == 15, "7d reset timestamp mismatch");

                    // 2) Epoch sentinel 1970-01-01T00:00:00Z on untouched 100% bucket must normalize to null reset
                    string untouchedAgy = "{\"response\":{\"groups\":[{\"displayName\":\"Gemini Models\",\"buckets\":[{\"window\":\"5h\",\"remainingFraction\":1.0,\"resetTime\":\"1970-01-01T00:00:00Z\"}]}]}}";
                    AiProviderSnapshot su = AiQuotaMonitorService.ParseAgyUsageJson(untouchedAgy, now);
                    Assert(su != null && su.FiveHourPercent == 0.0 && !su.FiveHourResetUtc.HasValue, "untouched 1970 reset sentinel must map to null");

                    // 3) loadCodeAssist parser detects both UNSUPPORTED_CLIENT and valid cloudaicompanionProject
                    string p1, r1;
                    AiQuotaMonitorService.ParseGeminiLoadCodeAssistJson(
                        "{\"ineligibleTiers\":[{\"reasonCode\":\"UNSUPPORTED_CLIENT\",\"reasonMessage\":\"migrate to antigravity\"}]}", out p1, out r1);
                    Assert(string.IsNullOrEmpty(p1) && r1.Contains("UNSUPPORTED_CLIENT"), "expected UNSUPPORTED_CLIENT detection");
                    string p2, r2;
                    AiQuotaMonitorService.ParseGeminiLoadCodeAssistJson("{\"cloudaicompanionProject\":\"my-gcp-proj-123\"}", out p2, out r2);
                    Assert(p2 == "my-gcp-proj-123" && string.IsNullOrEmpty(r2), "expected cloudaicompanionProject extraction");

                    // 4) Default personal Gemini login script now uses official Antigravity CLI (`agy login`), not deprecated gemini-cli
                    string psGemDefault = AiQuotaMonitorService.BuildIsolatedLoginPowerShellScript("gemini", "", "主号");
                    Assert(psGemDefault.Contains("antigravity.google/cli/install.ps1") && psGemDefault.Contains("agyExe login"), "default Gemini script must use official agy login");
                });

                Run("H6_MultiAccountAgyEmailMatchingZeroPercentAndNaturalDates", delegate
                {
                    DateTime now = new DateTime(2026, 12, 11, 16, 0, 0, DateTimeKind.Utc);

                    // 1) Exhausted 0% weekly bucket where Go `omitempty` omits `remaining_fraction` MUST still parse as 0% remaining + exact reset time!
                    string exhaustedJson =
                        "{\"status\":\"SUCCESS\",\"response\":\"Gemini Models\\tWeekly Limit Remaining\\t0%\\t2026-12-16T08:00:00Z\\nGemini Models\\tFive Hour Limit Remaining\\t0%\\t2026-12-11T21:00:00Z\",\"command\":{\"name\":\"usage\",\"data\":{\"groups\":[" +
                        "{\"name\":\"Gemini Models\",\"buckets\":[" +
                        "{\"id\":\"gemini-weekly\",\"window\":\"weekly\",\"reset_time\":\"2026-12-16T08:00:00Z\"}," +
                        "{\"id\":\"gemini-5h\",\"window\":\"5h\",\"reset_time\":\"2026-12-11T21:00:00Z\"}" +
                        "]}]}}}";
                    AiProviderSnapshot exSnap = AiQuotaMonitorService.ParseAgyUsageJson(exhaustedJson, now);
                    Assert(exSnap != null && AiQuotaMonitorService.ComputeRemainingPercent(exSnap.SevenDayPercent) == 0.0, "0% exhausted weekly bucket must parse as 0% remaining");
                    Assert(exSnap.SevenDayResetUtc.HasValue && exSnap.SevenDayResetUtc.Value.Day == 16 && exSnap.SevenDayResetUtc.Value.Hour == 8, "0% exhausted weekly bucket must preserve exact reset time");
                    Assert(AiQuotaMonitorService.ComputeRemainingPercent(exSnap.FiveHourPercent) == 0.0 && exSnap.FiveHourResetUtc.HasValue, "0% exhausted 5h bucket must preserve exact reset time");

                    // 2) `agy login --status` email parser
                    Assert(AiQuotaMonitorService.ParseAgyLoginStatusEmail("Signed in as User.One@Gmail.com (Google OAuth).") == "user.one@gmail.com", "email status parser failed");

                    // 3) Multi-account email-matched binding & persistent countdown after switching accounts!
                    AiQuotaAccountConfig acc1 = AiQuotaAccountConfig.CreateDefaultForProvider("gemini", "主号", true);
                    AiQuotaAccountConfig acc2 = AiQuotaAccountConfig.CreateIsolatedAccount("gemini", "账号 2", Path.Combine(sandbox, "iso_agy"));
                    List<AiQuotaAccountConfig> list = new List<AiQuotaAccountConfig> { acc1, acc2 };

                    AiProviderSnapshot active1 = new AiProviderSnapshot
                    {
                        ProviderKey = "gemini", SourceKind = "live_api", PlanLabel = "Antigravity",
                        FiveHourPercent = 74.0, FiveHourResetUtc = now.AddHours(1),
                        SevenDayPercent = 90.0, SevenDayResetUtc = now.AddDays(3)
                    };
                    bool m1, m2;
                    AiProviderSnapshot r1 = AiQuotaMonitorService.ResolveGeminiAccountWithAntigravity(acc1, list, "main@gmail.com", active1, false, now, out m1);
                    AiProviderSnapshot r2 = AiQuotaMonitorService.ResolveGeminiAccountWithAntigravity(acc2, list, "main@gmail.com", active1, false, now, out m2);
                    Assert(r1 != null && r1.SourceKind == "live_api" && acc1.BoundEmail == "main@gmail.com" && m1, "acc1 must claim main@gmail.com");
                    Assert(r2 == null && string.IsNullOrEmpty(acc2.BoundEmail) && !m2, "acc2 must NOT steal main@gmail.com data");

                    // Switch Antigravity to exhausted 2nd account -> bind acc2 and cache 0% + reset time!
                    AiProviderSnapshot r2Synced = AiQuotaMonitorService.ResolveGeminiAccountWithAntigravity(acc2, list, "second@gmail.com", exSnap, true, now, out m2);
                    Assert(r2Synced != null && r2Synced.SourceKind == "live_api" && acc2.BoundEmail == "second@gmail.com" && acc2.HasCachedSnapshot, "acc2 must bind second@gmail.com and cache snapshot");

                    // Switch Antigravity BACK to main@gmail.com -> acc1 is live_api AND acc2 retains cached_snapshot with 0% + exact countdown!
                    AiProviderSnapshot r1Back = AiQuotaMonitorService.ResolveGeminiAccountWithAntigravity(acc1, list, "main@gmail.com", active1, false, now, out m1);
                    AiProviderSnapshot r2Cached = AiQuotaMonitorService.ResolveGeminiAccountWithAntigravity(acc2, list, "main@gmail.com", active1, false, now, out m2);
                    Assert(r1Back != null && r1Back.SourceKind == "live_api", "acc1 must resume live_api");
                    Assert(r2Cached != null && r2Cached.SourceKind == "cached_snapshot", "acc2 must retain cached_snapshot after switching back");
                    Assert(AiQuotaMonitorService.ComputeRemainingPercent(r2Cached.SevenDayPercent) == 0.0 && r2Cached.SevenDayResetUtc.HasValue && r2Cached.SevenDayResetUtc.Value.Day == 16, "acc2 cached 0% + reset countdown must persist");

                    // Once acc2's reset time passes, rollover automatically restores it to 100% remaining!
                    AiProviderSnapshot r2Restored = AiQuotaMonitorService.ApplyAccountManualAndRollover(r2Cached, acc2, new DateTime(2026, 12, 16, 8, 1, 0, DateTimeKind.Utc));
                    Assert(r2Restored.SevenDayPercent < 0.0 && !r2Restored.SevenDayResetUtc.HasValue, "expired automatic week must await a confirmed reading");

                    // 4) Natural manual duration & date inputs
                    DateTime? dZh = AiQuotaMonitorService.ParseFlexibleResetInput("3天21时", true, 168.0, now);
                    Assert(dZh.HasValue && Math.Abs((dZh.Value - now).TotalHours - 93.0) < 0.01, "expected 3天21时 == 93h");
                    DateTime? dEn = AiQuotaMonitorService.ParseFlexibleResetInput("2d 6h", true, 168.0, now);
                    Assert(dEn.HasValue && Math.Abs((dEn.Value - now).TotalHours - 54.0) < 0.01, "expected 2d 6h == 54h");
                    DateTime? dDt = AiQuotaMonitorService.ParseFlexibleResetInput("2026-12-15 05:18", true, 168.0, now);
                    Assert(dDt.HasValue && dDt.Value.ToLocalTime().Day == 15 && dDt.Value.ToLocalTime().Minute == 18, "expected yyyy-MM-dd HH:mm parse");
                });
                if (Application.Current == null) new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                Run("O1 Ocean theme, artwork and transitions", delegate { OceanTests.Run(); });
                Run("O2 Windows shell destinations", delegate { SystemItemTests.Run(); });
                Run("L4 Launch rejects missing target", DockLaunchTests.MissingTarget);
                Run("L5 Launch checks script dependency", DockLaunchTests.MissingScript);
                Run("L6 Launch checks working folder", DockLaunchTests.MissingWorkDir);
                Run("L7 Launch detects managed shortcut replacement", DockLaunchTests.StaleLegacyLink);
                Run("L8 Launch script exact window binding", DockLaunchTests.WindowBinding);
                Run("L9 Launch reports actual script exit and prevents duplicates", DockLaunchTests.ScriptExit);
                Run("L10 Launch repair is reversible and independent of desktop ownership", DockLaunchTests.Repair);
                Run("L11 Foreground handle and owner validation", WindowLaunchTests.Run);
                Run("L12 Launch detects a real window behind an argument-bearing link", DockLaunchTests.RealWindow);
                Run("O3 Desktop shortcut lifecycle and launch", delegate { ShortcutTests.Run(); });
                Run("O4 Ocean in dock, popup, file box, clock, music and quota", delegate
                {
                    var host = IsolatedHost(Path.Combine(sandbox, "OceanDesk"));
                    var cfg = host.Config;
                    var lang = L.CurrentLanguage;
                    L.CurrentLanguage = "zh-CN";
                    cfg.Festival.Enabled = true;
                    cfg.Festival.Mode = "ocean";
                    cfg.Festival.DecorScalePercent = 134;
                    cfg.GlobalTheme.FrostLevel = "custom";
                    cfg.GlobalTheme.CustomOpacity = 38;
                    cfg.GlobalTheme.SyncAll = true;
                    cfg.Dock.Width = 916;
                    cfg.Dock.ScalePercent = 90;
                    cfg.Dock.HideAppNames = true;
                    cfg.Dock.StaticPagedMode = true;
                    cfg.Dock.UseCustomStyle = false;
                    cfg.Dock.CornerRadius = 24;
                    SystemItems.Set(cfg.Dock,SystemItems.Computer,true);
                    SystemItems.Set(cfg.Dock,SystemItems.Bin,true);
                    foreach (string tool in new[] { "notepad.exe","calc.exe","charmap.exe","mstsc.exe","magnify.exe","mspaint.exe","snippingtool.exe","taskmgr.exe","cmd.exe" })
                    {
                        string file = Path.Combine(Environment.SystemDirectory,tool);
                        if (File.Exists(file)) cfg.Dock.Items.Add(new DockItemConfig { Path=file, Name=tool });
                    }
                    foreach(string folder in new[] { "潮汐","海图","航海日记","珊瑚礁","深海摄影","水下录音" })
                        Directory.CreateDirectory(Path.Combine(cfg.FileBox.StoragePath,folder));
                    cfg.ClockWidget.Style="neon";
                    cfg.ClockWidget.Enabled=false;
                    cfg.MusicWidget.Enabled=false;
                    cfg.AiQuotaWidget.Enabled=false;
                    cfg.AiQuotaWidget.AutoSyncLocalCli=false;
                    var dock=new ConveyorWindow(host,cfg.Dock);
                    host.DockWins.Add(dock);
                    var box=new FileBoxWindow(host);
                    var clock=new ClockWidgetWindow(host);
                    var music=new MusicWidgetWindow(host);
                    var ai=new AiQuotaWidgetWindow(host);
                    try {
                        ShowIsolated(dock);
                        ShowIsolated(box);
                        ShowIsolated(clock);
                        ShowIsolated(music);
                        ShowIsolated(ai);
                        var band=new float[64];
                        for(int i=0;i<64;i++) band[i]=(float)(.37+.28*Math.Sin(i*.66)+.23*Math.Abs(Math.Cos(i*2.58)));
                        music.SetSimulatedPreview(band,band,.37f,"潮汐  ·  Starbound","bars","auto");
                        var n=DateTime.UtcNow;
                        ai.SetSimulatedPreview(new List<AiProviderSnapshot> {
                            new AiProviderSnapshot { AccountId="demo1", ProviderKey="chatgpt", SourceKind="live_api", FiveHourPercent=22, SevenDayPercent=58, FiveHourResetUtc=n.AddMinutes(143), SevenDayResetUtc=n.AddDays(3) },
                            new AiProviderSnapshot { AccountId="demo2", ProviderKey="gemini", SourceKind="live_api", FiveHourPercent=0, SevenDayPercent=100, SevenDayResetUtc=n.AddHours(8) }
                        },n);
                        clock.SetPreviewTime(new DateTime(2026,12,12,20,36,25));
                        Pump(120);
                        foreach(Window win in new Window[] { dock,box,clock,music,ai })
                        {
                            var layer=win==dock || win==box ? Field<FestivalVisualLayer>(win,"_festivalLayer") : Field<GlassWidgetChrome>(win,"_chrome").FestivalLayer;
                            Assert(layer.BgCanvas.Children.Count==1 && layer.BgCanvas.Children[0] is OceanAmbient,win.GetType().Name+" theme missing");
                            OceanCapture(win);
                        }
                        ExportOceanForeground(dock,box,clock,music,ai);
                        var popup=new AllIconsPopupWindow(dock);
                        try {
                            typeof(AllIconsPopupWindow).GetMethod("RecalcGeometryAndPosition",System.Reflection.BindingFlags.NonPublic |
                                System.Reflection.BindingFlags.Instance).Invoke(popup,null);
                            typeof(AllIconsPopupWindow).GetMethod("RebuildGrid",System.Reflection.BindingFlags.NonPublic |
                                System.Reflection.BindingFlags.Instance).Invoke(popup,null);
                            ShowIsolated(popup);
                            popup.ApplyTheme(false);
                            Pump(75);
                            var layer=Field<FestivalVisualLayer>(popup,"_festivalLayer");
                            Assert(layer.BgCanvas.Children.Count==1 && layer.BgCanvas.Children[0] is OceanAmbient,"popup theme");
                            OceanCapture(popup);
                        } finally { popup.ForceClose(); }
                        var settings = new SettingsWindow(host,SettingsWindow.TabAppearance,cfg.Dock.Id);
                        try { ShowIsolated(settings); settings.SelectAppearanceSubTab(1); Pump(120); OceanCapture(settings); }
                        finally { settings.ForceCloseWithoutPrompt(); }
                        cfg.Festival.Mode="none";
                        dock.ApplyTheme();
                        Assert(Field<FestivalVisualLayer>(dock,"_festivalLayer").BgCanvas.Children.Count==0,"stale ocean after disable");
                    } finally {
                        L.CurrentLanguage=lang;
                        ai.ForceClose(); music.ForceClose(); clock.ForceClose(); box.ForceClose(); dock.ForceClose();
                    }
                });
                Run("O5 Ocean ship hit target and stage dismiss", delegate
                {
                    var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
                    var cfg = FestivalSettings.CreateDefault();
                    cfg.Enabled = true; cfg.Mode = "ocean"; cfg.EasterEggsEnabled = true;
                    var before = FestivalEngine.PreviewSettings;
                    FestivalEngine.PreviewSettings = cfg;
                    var decor = new FestivalFrameDecorWindow();
                    try
                    {
                        ShowIsolated(decor);
                        var method = decor.GetType().GetMethod("BuildDecorScene", flags);
                        var argsScene = new object[] { "ocean", 916.0, 70.0, 24.0, false };
                        method.Invoke(decor,argsScene);
                        var surface=Field<System.Windows.Controls.Canvas>(decor,"_canvas");
                        Assert(surface.Children.Count==2 && surface.Children[1] is System.Windows.Shapes.Ellipse,"ship hit area");
                        cfg.EasterEggsEnabled=false;
                        method.Invoke(decor,argsScene);
                        Assert(surface.Children.Count==1,"disabled ship blocks input");
                        for(int i=0;i<2;i++)
                        {
                            var stage=(OceanStageWindow)Activator.CreateInstance(typeof(OceanStageWindow),flags,
                                null,new object[]{ i==1, false },null);
                            try {
                                stage.Width=380; stage.Height=215;
                                ShowIsolated(stage);
                                var input=System.Windows.Input.Keyboard.PrimaryDevice;
                                var src=PresentationSource.FromVisual(stage);
                                var key=new System.Windows.Input.KeyEventArgs(input,src,0,System.Windows.Input.Key.Space)
                                    { RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent };
                                stage.RaiseEvent(key);
                                Assert(stage.IsVisible,"stage closed on unrelated key");
                                if(i==0)
                                    stage.RaiseEvent(new System.Windows.Input.KeyEventArgs(input,src,0,System.Windows.Input.Key.Escape)
                                        { RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent });
                                else
                                    stage.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Left)
                                        { RoutedEvent=System.Windows.Input.Mouse.PreviewMouseDownEvent });
                                Assert(!stage.IsVisible && Field<bool>(stage,"finished"),"stage failed to close");
                            } finally { if (stage.IsVisible) stage.Close(); }
                        }
                    } finally { decor.ForceClose(); FestivalEngine.PreviewSettings=before; }
                });
                Run("O6 Moving ship waves beacon and bubbles", OceanMotionTests.Skyline);
                Run("O7 Ship motion and two-sided lamp sweep", OceanMotionTests.Timeline);
                Run("O8 All ocean surfaces animate at normal and reduced intensity", OceanMotionTests.Widgets);
                Run("O9 Frame cap lock power and resume", OceanMotionTests.Pacing);
                Run("O10 Idle paged dock runs without hover and pauses when suppressed",delegate
                {
                    var host=IsolatedHost(Path.Combine(sandbox,"TidesDock"));
                    var cfg=host.Config;
                    cfg.Festival.Enabled=true; cfg.Festival.Mode="ocean";
                    cfg.Dock.UseCustomStyle=false; cfg.Dock.LoopScrolling=false;
                    cfg.Dock.StaticPagedMode=true; cfg.Dock.WaterReflection=false;
                    cfg.Dock.Paused=true; cfg.Dock.Items.Clear();
                    var dock=new ConveyorWindow(host,cfg.Dock);
                    host.DockWins.Add(dock);
                    try
                    {
                        ShowIsolated(dock);
                        var layer=Field<FestivalVisualLayer>(dock,"_festivalLayer");
                        var water=(OceanAmbient)layer.BgCanvas.Children[0];
                        Assert(!dock.IsMouseOver && Field<bool>(dock,"_renderingHooked"),"idle dock was not subscribed");
                        var clock=Field<OceanPacer>(water,"_pacer");
                        double start=clock.Seconds;
                        Pump(340);
                        Assert(clock.Seconds>start,"idle ocean time did not advance");
                        dock.SetFullscreenSuppressed(true);
                        double paused=clock.Seconds;
                        Pump(120);
                        Assert(paused==clock.Seconds,"background still moving during fullscreen");
                        dock.SetFullscreenSuppressed(false);
                        Pump(220);
                        Assert(clock.Seconds>paused,"did not resume after fullscreen");
                        dock.Hide();
                        Pump(60);
                        Assert(!Field<bool>(dock,"_renderingHooked"),"frame owner kept after hide");
                    }
                    finally {dock.ForceClose();}
                });
                Run("O11 Settings ocean preview releases the frame owner on close",delegate {
                    int before=FrameClock.ActiveCount;
                    var preview=new OceanBanner();
                    var win=new Window { Width=620,Height=132,Content=preview,WindowStyle=WindowStyle.None };
                    try {
                        ShowIsolated(win);
                        Assert(FrameClock.ActiveCount==before+1,"preview did not subscribe");
                        var clock=Field<OceanPacer>(preview,"_pacer");
                        double start=clock.Seconds;
                        Pump(180);
                        Assert(clock.Seconds>start,"frozen preview");
                        win.Hide();
                        Pump(80);
                        Assert(FrameClock.ActiveCount==before,"hidden preview kept animating");
                    } finally { win.Close(); }
                    Pump(40);
                    Assert(FrameClock.ActiveCount==before,"leaked preview");
                });
                Run("O12 Timed encounters and shuffle bag", OceanVoyageTests.Encounters);
                Run("O13 Encounter opt-out and settings compatibility", OceanVoyageTests.Settings);
                Run("O14 Ship projection and wind from five angles", OceanMotionTests.HeroProjection);
                Run("O15 Azure dragon timeline, projection, cuts and quiet mode", OceanVoyageTests.Timeline);
                Run("O16 Encounters respect active time and the live settings switch", OceanVoyageTests.ActiveTime);
                Run("S1 Settings routes, localization and preview isolation", delegate { SettingsRoutes(sandbox); });
                Run("S2 Cross-page draft, search, cancellation and closing", delegate { SettingsEditing(sandbox); });
                RunSystemMonitorTests(sandbox, Environment.GetEnvironmentVariable("GD_STRESS") == "1");
                Run("P02_LargeDockRealizesOnlyVisiblePage", delegate
                {
                    var host = IsolatedHost(Path.Combine(sandbox,"largeDock"));
                    var dock = host.Config.Dock;
                    dock.Items.Clear();
                    dock.LoopScrolling=false;
                    dock.StaticPagedMode=true;
                    for (int j=0;j<250;j++) dock.Items.Add(new DockItemConfig{Path=sandbox,Name="Alias "+j});
                    var win = new ConveyorWindow(host, dock);
                    try
                    {
                        ShowIsolated(win);
                        int size=Field<int>(win,"_itemsPerPage");
                        var slots = Field<System.Collections.IList>(win,"_slots");
                        Assert(slots.Count==size && size<250,"offscreen pages allocated");
                        win.GoToPrevPage();
                        int last=Field<int>(win,"_currentPage");
                        Assert(slots.Count==250-last*size && last>0,"last page realization");
                        Assert(((ConveyorSlot)slots[0]).Item==dock.Items[last*size],"wrong alias on last page");
                        win.GoToNextPage();
                        Assert(slots.Count==size && dock.Items.Count==250,"wrap modified collection");
                    }
                    finally { win.ForceClose(); }
                });
                Run("P03_ThumbnailBudget",delegate {
                    for (int i=0;i<4;i++)
                    {
                        var bmp=new WriteableBitmap(1024,1024,96,96,PixelFormats.Pbgra32,null);
                        bmp.Freeze();
                        AppWindowTracker.CacheWindowSnapshot(new IntPtr(200+i),bmp);
                    }
                    Assert(AppWindowTracker.TryGetCachedWindowSnapshot(new IntPtr(200))==null,"oldest oversized history not evicted");
                    Assert(AppWindowTracker.TryGetCachedWindowSnapshot(new IntPtr(203))!=null,"newest thumbnail missing");
                });
                Run("P04_FrameClockReentrancy",delegate {
                    object a=new object(),b=new object();
                    int hits=0;
                    FrameClock.Request(a,delegate {FrameClock.Release(a);FrameClock.Request(b,delegate{hits+=10;});hits++;});
                    var frame=typeof(FrameClock).GetMethod("OnCompositionRendering",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static);
                    try {
                        frame.Invoke(null,new object[]{null,EventArgs.Empty});
                        Assert(hits==1,"changed subscribers during dispatch");
                        frame.Invoke(null,new object[]{null,EventArgs.Empty});
                        Assert(hits==11,"new subscriber not active next frame");
                    } finally {FrameClock.Release(a);FrameClock.Release(b);}
                });
                Run("P05_IndexedWindowsMatchLinearReference",delegate {
                    var windows=new List<TrackedAppWindow>{
                        new TrackedAppWindow{ExePath=@"C:\Vendor\app\bin\Product.exe",ProcessName="Product",IsForeground=true},
                        new TrackedAppWindow{ExePath=@"C:\Other\Product.exe",ProcessName="Product"},
                        new TrackedAppWindow{ExePath=@"C:\Another\FooBeta.exe",ProcessName="FooBeta"},
                        new TrackedAppWindow{ExePath="",ProcessName="NoPath"},
                        new TrackedAppWindow{ExePath=@"C:\Windows\ApplicationFrameHost.exe",Title="Sample 2"}};
                    var index=new AppWindowTracker.IndicatorIndex(windows);
                    foreach(var path in new string[]{@"C:\Other\Product.exe",@"C:\Vendor\app\Update.exe",@"C:\Another\Foo.exe",@"C:\test\NoPath.exe",@"C:\test\Missing.exe",@"C:\test\Sample.txt"})
                    {
                        int state=0;
                        foreach (var win in AppWindowTracker.FindWindowsForShortcut(path,"Sample",windows))
                            state=Math.Max(state,win.IsForeground?2:1);
                        Assert(index.State(path,"Sample")==state,"mismatch "+path);
                    }
                });
                Run("P06_TenThousandEntryDeltaMatchesFullOrdering",delegate {
                    string root=Directory.CreateDirectory(Path.Combine(sandbox,"delta")).FullName;
                    var list=new List<StoredEntry>();
                    for (int i=0;i<10000;i++) {
                        string name=i.ToString("D5")+".txt";
                        list.Add(new StoredEntry{Name=name, FullPath=Path.Combine(root,name),FileSize=i});
                    }
                    string added=Path.Combine(root,"00020a.txt");
                    File.WriteAllText(added,"abc");
                    foreach (string mode in new[]{"size_desc","name","type","recent"}) {
                        list.Sort((x,y)=>BoxDirectory.Compare(x,y,mode));
                        var expect=new List<StoredEntry>(list);
                        string gone=expect[40].FullPath;
                        expect.RemoveAt(40);
                        expect.Add(BoxDirectory.Scan(root,mode,()=>false)[0]);
                        expect.Sort((x,y)=>BoxDirectory.Compare(x,y,mode));
                        var delta=BoxDirectory.Patch(root,mode,list,new[]{added,gone},()=>false);
                        Assert(delta.Count==10000,"delta count");
                        for (int j=0;j<delta.Count;j++) Assert(delta[j].FullPath==expect[j].FullPath,"ordering");
                    }
                });
                Run("N1_WpfDockPagingPopupSettings", delegate
                {
                    var host = IsolatedHost(Path.Combine(sandbox, "shell"));
                    var cfg = host.Config;
                    var dock = cfg.Dock;
                    SystemItems.Set(dock, SystemItems.Computer, true);
                    SystemItems.Set(dock, SystemItems.Bin, true);
                    for (int i = 0; i < 18; i++)
                        dock.Items.Add(new DockItemConfig { Path = sandbox, Name = "项目计划书最终版-" + i });
                    var win = new ConveyorWindow(host, dock);
                    host.DockWins.Add(win);
                    try
                    {
                        ShowIsolated(win);
                        win.ToggleItemPinned(dock.Items[0]);
                        win.SetScrollMode(false, true);
                        Assert(Field<int>(win, "_totalPages") > 1, "pagination");
                        win.GoToPrevPage();
                        Assert(Field<int>(win, "_currentPage") == Field<int>(win, "_totalPages") - 1, "last page");
                        win.GoToNextPage();
                        Assert(Field<int>(win, "_currentPage") == 0, "wrap");
                        win.SetScrollMode(true, false);
                        Assert(Field<System.Collections.IList>(win, "_pinnedSlots").Count == 1, "pinned zone");
                        Assert(Field<System.Collections.IList>(win, "_slots").Count >= 19, "loop slots");
                        Assert(win.UndoLastReorder(), "undo pin");
                        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                        var original = dock.Items[0];
                        var snapshot = typeof(ConveyorWindow).GetMethod("CaptureOrderSnapshot", flags).Invoke(win, null);
                        typeof(ConveyorWindow).GetField("_reorderPreDragSnapshot", flags).SetValue(win, snapshot);
                        dock.Items.Reverse();
                        typeof(ConveyorWindow).GetMethod("CancelReorder", flags).Invoke(win, null);
                        Assert(dock.Items[0] == original && Field<DockOrderIndex>(win, "_unpinnedOrder").Find(original) == 0, "drag cancel");
                        Capture(win, "dock");
                        var popup = new AllIconsPopupWindow(win);
                        try
                        {
                            popup.Width = 500;
                            popup.Height = 300;
                            typeof(AllIconsPopupWindow).GetMethod("RebuildGrid", System.Reflection.BindingFlags.Instance |
                                System.Reflection.BindingFlags.NonPublic).Invoke(popup, null);
                            Assert(Field<System.Collections.IList>(popup, "_tiles").Count == 20, "popup");
                        }
                        finally { popup.ForceClose(); }
                        var settings = new SettingsWindow(host, SettingsWindow.TabAppearance, dock.Id);
                        try
                        {
                            ShowIsolated(settings);
                            Capture(settings, "settings");
                            TextStyles.Activate(new TypographySettings { Body = new FontChoice { Family = "Segoe UI", Scale = 130, Weight = 500 } });
                            Capture(settings, "settings130");
                            TextStyles.Activate(null);
                            settings.SelectTab(SettingsWindow.TabSystem);
                            settings.SelectTab(SettingsWindow.TabAppearance);
                            var draft = Field<AppearanceDraftBasket>(settings, "_draft");
                            draft.Typography.Body.Scale = 125;
                            Assert(cfg.Typography.Body.Scale == 100, "preview");
                            settings.RevertAllChanges();
                            Assert(draft.Typography.Body.Scale == 100, "cancel");
                        }
                        finally { settings.ForceCloseWithoutPrompt(); }
                    }
                    finally { win.ForceClose(); }
                });
                Run("N2_WpfFileBox1000AndSearch", delegate
                {
                    var host = IsolatedHost(Path.Combine(sandbox, "box"));
                    string path = host.Config.FileBox.StoragePath;
                    for (int i = 0; i < 1000; i++) File.WriteAllText(Path.Combine(path, "entry" + i.ToString("D4") + ".txt"), "test");
                    var box = new FileBoxWindow(host);
                    try
                    {
                        ShowIsolated(box);
                        Await(delegate { return Field<List<StoredEntry>>(box, "_entries").Count == 1000; });
                        var grid = Field<System.Windows.Controls.Canvas>(box, "_gridPanel");
                        var search = Field<System.Windows.Controls.TextBox>(box, "_searchBox");
                        var scroll = Field<System.Windows.Controls.ScrollViewer>(box, "_scrollViewer");
                        Pump(120);
                        Assert(grid.ActualWidth > 0 && grid.Children.Count > 0 && grid.Children.Count < 100, "viewport");
                        Console.WriteLine("WPF box entries=1000 realized=" + grid.Children.Count);
                        Capture(box, "box");
                        Await(delegate { return Field<IconLru>(box, "_iconCache").Bytes > 0; });
                        var sw = System.Diagnostics.Stopwatch.StartNew();
                        search.Text = "entry0";
                        search.Text = "entry02";
                        Await(delegate { return Field<List<StoredEntry>>(box, "_filtered").Count == 100; });
                        Console.WriteLine("WPF filter 1000 to 100 elapsed_ms=" + sw.ElapsedMilliseconds);
                        if (Environment.GetEnvironmentVariable("GD_STRESS") == "1")
                        {
                            var samples = new List<long>();
                            ReportResources("Before filter");
                            for (int i = 0; i < 20; i++)
                            {
                                string term = "entry0" + (i % 10);
                                sw.Restart();
                                search.Text = term;
                                Await(delegate { return Field<string>(box, "_lastQuery") == term; });
                                box.UpdateLayout();
                                samples.Add(sw.ElapsedMilliseconds);
                            }
                            samples.Sort();
                            Console.WriteLine("WPF filter runs=20 P50_ms=" + samples[9] + " P95_ms=" + samples[18] + " max_ms=" + samples[19]);
                            search.Text = "entry02";
                            Await(delegate { return Field<string>(box, "_lastQuery") == "entry02"; });
                            for (int i = 0; i < 50; i++) { scroll.ScrollToVerticalOffset((i % 10) * 260); Pump(25); }
                            var cache = Field<IconLru>(box, "_iconCache");
                            Console.WriteLine("WPF scrolling hits=" + cache.Hits + " misses=" + cache.Misses + " bytes=" + cache.Bytes);
                            ReportResources("After scroll");
                        }
                        scroll.ScrollToVerticalOffset(850);
                        Pump(150);
                        double offset = scroll.VerticalOffset;
                        Assert(offset > 100, "scroll");
                        var selected = (System.Windows.Controls.Border)grid.Children[0];
                        var select = typeof(FileBoxWindow).GetMethod("SelectTile", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                        string selectedPath = null;
                        foreach (var pair in Field<Dictionary<string, System.Windows.Controls.Border>>(box, "_tiles"))
                            if (pair.Value == selected) selectedPath = pair.Key.Split('|')[0];
                        select.Invoke(box, new object[] { selected, selectedPath });
                        var anchor = Field<List<StoredEntry>>(box, "_entries")[0];
                        File.WriteAllText(Path.Combine(path, "entry02extra.txt"), "new");
                        Await(delegate { return Field<List<StoredEntry>>(box, "_filtered").Count == 101; });
                        Assert(Math.Abs(scroll.VerticalOffset - offset) < 1, "watcher reset position");
                        Assert(Field<System.Windows.Controls.Border>(box, "_selectedTileBorder") == selected, "selection lost");
                        search.Text = "";
                        Assert(Field<List<StoredEntry>>(box, "_filtered").Count == 1001, "clear");
                        Assert(Field<List<StoredEntry>>(box, "_entries").Contains(anchor), "unchanged entries rebuilt for a single create");
                        File.Move(Path.Combine(path,"entry02extra.txt"),Path.Combine(path,"updated.txt"));
                        Await(delegate {return Field<List<StoredEntry>>(box,"_entries").Exists(e=>e.Name=="updated.txt");});
                        File.Delete(Path.Combine(path,"updated.txt"));
                        Await(delegate {return Field<List<StoredEntry>>(box,"_entries").Count==1000;});
                        search.Text="entry0";
                        Await(delegate{return Field<string>(box,"_lastQuery")=="entry0";});
                        search.Text="entry02";
                        Await(delegate{return Field<List<StoredEntry>>(box,"_filtered").Count==100;});
                        search.Text="entry";
                        Await(delegate{return Field<List<StoredEntry>>(box,"_filtered").Count==1000;});
                        search.Text="";
                        var next = Directory.CreateDirectory(Path.Combine(sandbox, "box2")).FullName;
                        File.WriteAllText(Path.Combine(next, "only.txt"), "next");
                        box.ReloadItems();
                        host.Config.FileBox.StoragePath = next;
                        box.ReloadItems();
                        Await(delegate { return Field<List<StoredEntry>>(box, "_entries").Count == 1; });
                        Pump(120);
                        Assert(Field<List<StoredEntry>>(box, "_entries")[0].Name == "only.txt", "stale result");
                        Directory.Move(next, next + "-offline");
                        box.ReloadItems();
                        Await(delegate { return Field<string>(box, "_loadError") != null; });
                        Assert(Field<List<StoredEntry>>(box, "_entries").Count == 1, "cleared last good snapshot");
                        box.ReloadItems();
                    }
                    finally { box.ForceClose(); }
                    Pump(60);
                });
                if (Environment.GetEnvironmentVariable("GD_STRESS") == "1")
                Run("N3_WpfOpenClose50", delegate
                {
                    var host = IsolatedHost(Path.Combine(sandbox, "stress"));
                    int startCount = Application.Current.Windows.Count;
                    File.WriteAllText(Path.Combine(host.Config.FileBox.StoragePath, "sample.txt"), "test");
                    for (int n = 1; n <= 50; n++)
                    {
                        var box = new FileBoxWindow(host);
                        try
                        {
                            ShowIsolated(box);
                            Await(delegate { return Field<List<StoredEntry>>(box, "_entries").Count == 1; });
                        }
                        finally { box.ForceClose(); }
                        if (n % 10 == 0)
                        {
                            Pump(70);
                            GC.Collect();
                            GC.WaitForPendingFinalizers();
                            Pump(70);
                            ReportResources("FileBox cycles=" + n);
                        }
                    }
                    Assert(Application.Current.Windows.Count == startCount, "unclosed window");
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

        private static T Field<T>(object instance, string name)
        {
            return (T)instance.GetType().GetField(name, System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic).GetValue(instance);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern int GetGuiResources(IntPtr process, int kind);

        private static void ReportResources(string label)
        {
            using (var process = System.Diagnostics.Process.GetCurrentProcess())
                Console.WriteLine(label + " GDI=" + GetGuiResources(process.Handle, 0) + " USER=" +
                    GetGuiResources(process.Handle, 1) + " private_MiB=" + process.PrivateMemorySize64 / 1048576);
        }

        private static void ExportOceanForeground(ConveyorWindow dock,FileBoxWindow box,ClockWidgetWindow clock,MusicWidgetWindow music,AiQuotaWidgetWindow ai)
        {
            string folder=Environment.GetEnvironmentVariable("GD_TIDES_FOREGROUND");
            if (string.IsNullOrEmpty(folder)) return;
            Directory.CreateDirectory(folder);
            foreach (Window window in new Window[]{dock,box,clock,music,ai})
            {
                FrameworkElement content;
                if (window==dock) content=Field<FrameworkElement>(dock,"_mainGrid");
                else if (window==box) content=Field<FrameworkElement>(box,"_rootGrid");
                else
                {
                    var stack=(System.Windows.Controls.Grid)Field<GlassWidgetChrome>(window,"_chrome").OuterBorder.Child;
                    content=(FrameworkElement)stack.Children[stack.Children.Count-2];
                }
                string stem=Path.Combine(folder,window.GetType().Name);
                int w=(int)Math.Ceiling(window.ActualWidth), h=(int)Math.Ceiling(window.ActualHeight);
                OceanTests.Save(content,w,h,stem+".png");
                for(int frame=0;frame<(window==clock ? 16 : window==music ? 48 : 0);frame++)
                {
                    if(window==clock) clock.SetPreviewTime(new DateTime(2026,12,12,20,36,25+frame));
                    else {
                        var values=new float[64];
                        double phase=2*Math.PI*frame/48;
                        for(int j=0;j<values.Length;j++) values[j]=(float)(.45+.22*Math.Sin(j*.57-phase*3)+.15*Math.Cos(j*1.18+phase*5)+.10*Math.Sin(phase*7));
                        music.SetSimulatedPreview(values,values,.33f,"潮汐  ·  Starbound","bars","auto");
                    }
                    content.UpdateLayout();
                    OceanTests.Save(content,w,h,stem+frame+".png");
                }
            }
        }

        private static void OceanCapture(Window window)
        {
            string folder=Environment.GetEnvironmentVariable("GD_OCEAN_PREVIEW");
            if(string.IsNullOrEmpty(folder)) return;
            var root=(FrameworkElement)window.Content;
            OceanTests.Save(root,(int)Math.Ceiling(root.ActualWidth),(int)Math.Ceiling(root.ActualHeight),
                Path.Combine(folder,window.GetType().Name+".png"));
        }

        private static void Capture(Window window, string name)
        {
            string folder = Environment.GetEnvironmentVariable("GD_RENDER");
            if (string.IsNullOrEmpty(folder)) return;
            Pump(80);
            var root = (FrameworkElement)window.Content;
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth), (int)Math.Ceiling(root.ActualHeight),
                96, 96, PixelFormats.Pbgra32);
            bitmap.Render(root);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var output = File.Create(Path.Combine(folder, name + ".png"))) encoder.Save(output);
        }

        private static void Pump(int ms)
        {
            var frame = new System.Windows.Threading.DispatcherFrame();
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
            timer.Tick += delegate { timer.Stop(); frame.Continue = false; };
            timer.Start();
            System.Windows.Threading.Dispatcher.PushFrame(frame);
        }

        private static void Await(Func<bool> done)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (!done() && sw.ElapsedMilliseconds < 6000) Pump(15);
            Assert(done(), "timed out");
        }

        private static GlassDeskHost IsolatedHost(string path)
        {
            var host = new GlassDeskHost();
            var cfg = GlassDeskConfig.CreateDefault();
            cfg.FileBox.StoragePath = Directory.CreateDirectory(path).FullName;
            cfg.FileBox.SidebarMode = false;
            cfg.FileBox.PinToDesktop = false;
            cfg.Dock.PinToDesktop = false;
            cfg.Dock.DrawerMode = false;
            cfg.Dock.AutoCollectAndRestoreDesktop = false;
            cfg.Festival.Enabled = false;
            FestivalEngine.ActiveSettings = cfg.Festival;
            typeof(GlassDeskHost).GetProperty("Config").SetValue(host, cfg, null);
            return host;
        }

        private static void ShowIsolated(Window w)
        {
            w.ShowActivated = false;
            w.ShowInTaskbar = false;
            w.Topmost = false;
            w.WindowStartupLocation = WindowStartupLocation.Manual;
            w.Left = -28000;
            w.Top = -28000;
            w.Opacity = 0;
            w.Show();
            Pump(75);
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
                Console.WriteLine("[FAIL] " + name + " -> " + ex.ToString());
            }
        }

        private static void Assert(bool cond, string message)
        {
            if (!cond) throw new Exception(message);
        }
    }
}
