using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace GlassDesk
{
    [DataContract]
    internal class GitHubAssetDto
    {
        [DataMember(Name = "name")]
        public string Name { get; set; }

        [DataMember(Name = "browser_download_url")]
        public string BrowserDownloadUrl { get; set; }

        [DataMember(Name = "size")]
        public long Size { get; set; }
    }

    [DataContract]
    internal class GitHubReleaseDto
    {
        [DataMember(Name = "tag_name")]
        public string TagName { get; set; }

        [DataMember(Name = "name")]
        public string Name { get; set; }

        [DataMember(Name = "body")]
        public string Body { get; set; }

        [DataMember(Name = "draft")]
        public bool Draft { get; set; }

        [DataMember(Name = "prerelease")]
        public bool Prerelease { get; set; }

        [DataMember(Name = "assets")]
        public List<GitHubAssetDto> Assets { get; set; }
    }

    [DataContract]
    public class PendingUpdateHealthRecord
    {
        [DataMember(Name = "token")]
        public string Token { get; set; }

        [DataMember(Name = "targetExe")]
        public string TargetExe { get; set; }

        [DataMember(Name = "backupExe")]
        public string BackupExe { get; set; }

        [DataMember(Name = "fromVersion")]
        public string FromVersion { get; set; }

        [DataMember(Name = "toVersion")]
        public string ToVersion { get; set; }

        [DataMember(Name = "createdUtc")]
        public string CreatedUtc { get; set; }

        [DataMember(Name = "launchAttempts")]
        public int LaunchAttempts { get; set; }
    }

    internal class DiscoveredRelease
    {
        public string TagName;
        public Version ParsedVersion;
        public string DownloadUrl;
        public string AssetName;
        public bool IsZip;
        public string ExpectedSha256;
        public string ChecksumAssetUrl;
        public string ChecksumText;
        public string ReleaseBody;
        public bool MetadataFromDirectGitHub;
        public bool ChecksumFromDirectGitHub;
    }

    public class AutoUpdater
    {
        public const string UpdateMutexName = "Local\\GlassDesk_Update_Mutex_v1";
        private const int MaxTextDownloadBytes = 1024 * 1024; // 1 MB safety cap for API/SHA256SUMS text

        private static readonly string[] MirrorPrefixes = new string[]
        {
            "https://gh-proxy.com/",
            "https://ghfast.top/",
            "https://mirror.ghproxy.com/"
        };

        private static readonly string[] OfficialDownloadHosts = new string[]
        {
            "github.com",
            "objects.githubusercontent.com",
            "release-assets.githubusercontent.com",
            "raw.githubusercontent.com"
        };

        private readonly GlassDeskHost _host;
        private DispatcherTimer _startupDelayTimer;
        private DispatcherTimer _periodicTimer;
        private int _isBusyFlag = 0;
        private string _statusText = "";
        private DateTime _nextRetryBackoffUtc = DateTime.MinValue;
        private bool _notifiedNeedAdminThisSession = false;

        public event Action StatusChanged;

        public bool IsChecking
        {
            get { return Thread.VolatileRead(ref _isBusyFlag) != 0; }
        }

        public string StatusText
        {
            get { return _statusText ?? ""; }
        }

        public static string UpdateStagingDir
        {
            get
            {
                string dir = Path.Combine(AppDataStore.DataDir, "updates");
                AppDataStore.EnsureDirectory(dir);
                return dir;
            }
        }

        public static string PendingHealthPath
        {
            get { return Path.Combine(UpdateStagingDir, "pending_update.json"); }
        }

        public AutoUpdater(GlassDeskHost host)
        {
            _host = host;
            EnsureTls12();
        }

        private static void EnsureTls12()
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AutoUpdater"); }
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)12288; } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AutoUpdater"); }
        }

        // ==================== Group B1: Trust Chain, Asset Allowlist & Monotonic Version ====================

        public static bool IsAllowedOfficialReleaseUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return false;
            Uri uri;
            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out uri) || uri == null) return false;
            if (!string.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase)) return false;

            string host = (uri.Host ?? "").ToLowerInvariant();
            bool hostAllowed = false;
            for (int i = 0; i < OfficialDownloadHosts.Length; i++)
            {
                if (string.Equals(host, OfficialDownloadHosts[i], StringComparison.OrdinalIgnoreCase))
                {
                    hostAllowed = true;
                    break;
                }
            }
            if (!hostAllowed) return false;

            if (string.Equals(host, "github.com", StringComparison.OrdinalIgnoreCase))
            {
                string expectedPrefix = "/" + AppInfo.GitHubOwner + "/" + AppInfo.GitHubRepo + "/";
                if (!uri.AbsolutePath.StartsWith(expectedPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }
            return true;
        }

        public static bool IsTrustedIntegritySource(bool metadataFromDirectGitHub, bool checksumFromDirectGitHub)
        {
            // Defeats hijacked mirrors supplying BOTH fake version metadata AND fake SHA256SUMS + fake exe!
            // At least the release metadata OR the SHA-256 manifest must originate from direct HTTPS GitHub.
            return metadataFromDirectGitHub || checksumFromDirectGitHub;
        }

        public static bool IsOfficialReleaseAssetName(string assetName, out bool isZip)
        {
            isZip = false;
            if (string.IsNullOrWhiteSpace(assetName)) return false;
            string nm = assetName.Trim();
            if (string.Equals(nm, "GlassDesk.exe", StringComparison.OrdinalIgnoreCase))
            {
                isZip = false;
                return true;
            }
            if (Regex.IsMatch(nm, @"^GlassDesk[-_]v[0-9]+\.[0-9]+(\.[0-9]+)?([-_][A-Za-z0-9]+)*\.zip$", RegexOptions.IgnoreCase))
            {
                isZip = true;
                return true;
            }
            return false;
        }

        public static bool EvaluateVersionEligibility(
            Version candidateTagVer,
            Version currentAppVer,
            string highestInstalledVerStr,
            Version binaryFileVer,
            out string failReasonKey)
        {
            failReasonKey = "";
            if (candidateTagVer == null || currentAppVer == null)
            {
                failReasonKey = "upd_status_verify_err";
                return false;
            }

            Version floor = currentAppVer;
            Version highestParsed;
            if (TryParseVersion(highestInstalledVerStr, out highestParsed) && highestParsed > floor)
            {
                floor = highestParsed;
            }

            if (candidateTagVer <= floor)
            {
                failReasonKey = "upd_status_downgrade_blocked";
                return false;
            }

            // If binary carries a non-zero Win32 FileVersion, it MUST strictly match tag Major.Minor.Build and exceed floor!
            if (binaryFileVer != null && (binaryFileVer.Major > 0 || binaryFileVer.Minor > 0 || binaryFileVer.Build > 0))
            {
                if (binaryFileVer.Major != candidateTagVer.Major ||
                    binaryFileVer.Minor != candidateTagVer.Minor ||
                    binaryFileVer.Build != candidateTagVer.Build)
                {
                    failReasonKey = "upd_status_version_mismatch";
                    return false;
                }
                if (binaryFileVer <= floor)
                {
                    failReasonKey = "upd_status_downgrade_blocked";
                    return false;
                }
            }
            return true;
        }

        public static Version ReadBinaryFileVersion(string exePath)
        {
            try
            {
                if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) return null;
                FileVersionInfo fvi = FileVersionInfo.GetVersionInfo(exePath);
                if (fvi == null) return null;
                if (fvi.FileMajorPart == 0 && fvi.FileMinorPart == 0 && fvi.FileBuildPart == 0 && fvi.FilePrivatePart == 0)
                {
                    return null;
                }
                return new Version(
                    Math.Max(0, fvi.FileMajorPart),
                    Math.Max(0, fvi.FileMinorPart),
                    Math.Max(0, fvi.FileBuildPart),
                    Math.Max(0, fvi.FilePrivatePart));
            }
            catch
            {
                return null;
            }
        }

        // ==================== Group B2 & B3: Atomic Same-Dir Rename Swap & Deferred Health Cleanup ====================

        /// <summary>
        /// Atomic same-directory rename swap with mandatory backup verification and instant rollback on failure.
        /// Eliminates non-atomic `copy /Y` truncation completely!
        /// </summary>
        public static bool AtomicSwapExecutable(
            string stagedNewExePath,
            string targetExePath,
            string expectedNewExeSha256,
            out string error)
        {
            error = "";
            if (string.IsNullOrWhiteSpace(stagedNewExePath) || !File.Exists(stagedNewExePath))
            {
                error = "Staged update executable is missing";
                return false;
            }
            if (string.IsNullOrWhiteSpace(targetExePath))
            {
                error = "Target executable path is empty";
                return false;
            }

            // Re-verify SHA-256 on the executing side (defeats TOCTOU between download and elevated swap!)
            if (!string.IsNullOrWhiteSpace(expectedNewExeSha256))
            {
                string actualSha = ComputeFileSha256(stagedNewExePath);
                if (!string.Equals(actualSha, expectedNewExeSha256.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    error = "Staged executable SHA-256 mismatch at apply time";
                    return false;
                }
            }

            if (!ValidateX64PeExecutable(stagedNewExePath))
            {
                error = "Staged executable failed x64 PE validation";
                return false;
            }

            string fullTarget = Path.GetFullPath(targetExePath);
            string sameDirNew = fullTarget + ".new";
            string bakPath = fullTarget + ".bak";

            try
            {
                // Step 1: Copy staged exe into same volume as targetExe with Flush(true)
                SafeDelete(sameDirNew);
                byte[] buf = new byte[65536];
                using (FileStream inFs = new FileStream(stagedNewExePath, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (FileStream outFs = new FileStream(sameDirNew, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    int n;
                    while ((n = inFs.Read(buf, 0, buf.Length)) > 0)
                    {
                        outFs.Write(buf, 0, n);
                    }
                    outFs.Flush(true);
                }

                if (!string.IsNullOrWhiteSpace(expectedNewExeSha256))
                {
                    string copiedSha = ComputeFileSha256(sameDirNew);
                    if (!string.Equals(copiedSha, expectedNewExeSha256.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        SafeDelete(sameDirNew);
                        error = "Copied same-directory .new binary failed SHA-256 check";
                        return false;
                    }
                }

                // Step 2: Clear stale .bak first; if .bak is locked/cannot be replaced, abort BEFORE touching targetExe!
                if (File.Exists(bakPath))
                {
                    try
                    {
                        File.SetAttributes(bakPath, FileAttributes.Normal);
                        File.Delete(bakPath);
                    }
                    catch (Exception bakEx)
                    {
                        SafeDelete(sameDirNew);
                        error = "Could not clear previous backup before swap: " + bakEx.Message;
                        return false;
                    }
                }

                // Step 3: Atomic same-volume rename: targetExe -> .bak, then .new -> targetExe
                bool hadTarget = File.Exists(fullTarget);
                if (hadTarget)
                {
                    File.Move(fullTarget, bakPath);
                    if (!File.Exists(bakPath))
                    {
                        SafeDelete(sameDirNew);
                        error = "Mandatory backup rename failed";
                        return false;
                    }
                }

                try
                {
                    File.Move(sameDirNew, fullTarget);
                    if (!File.Exists(fullTarget))
                    {
                        throw new IOException("Target executable missing after rename");
                    }
                    return true;
                }
                catch (Exception swapEx)
                {
                    // Immediate atomic rollback!
                    SafeDelete(sameDirNew);
                    if (hadTarget && File.Exists(bakPath) && !File.Exists(fullTarget))
                    {
                        try { File.Move(bakPath, fullTarget); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AutoUpdater"); }
                    }
                    error = "Atomic swap failed and rolled back: " + swapEx.Message;
                    return false;
                }
            }
            catch (Exception ex)
            {
                SafeDelete(sameDirNew);
                error = ex.Message;
                return false;
            }
        }

        public static bool RollbackFromBackup(string targetExePath, out string error)
        {
            error = "";
            if (string.IsNullOrWhiteSpace(targetExePath))
            {
                error = "Empty target path";
                return false;
            }
            string fullTarget = Path.GetFullPath(targetExePath);
            string bakPath = fullTarget + ".bak";
            if (!File.Exists(bakPath))
            {
                error = "Backup file (.bak) not found";
                return false;
            }
            string badPath = fullTarget + ".broken_" + DateTime.Now.ToString("yyyyMMddHHmmss");
            try
            {
                if (File.Exists(fullTarget))
                {
                    File.Move(fullTarget, badPath);
                }
                File.Move(bakPath, fullTarget);
                SafeDelete(badPath);
                return File.Exists(fullTarget);
            }
            catch (Exception ex)
            {
                if (!File.Exists(fullTarget) && File.Exists(badPath))
                {
                    try { File.Move(badPath, fullTarget); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AutoUpdater"); }
                }
                error = ex.Message;
                return false;
            }
        }

        public static PendingUpdateHealthRecord ReadPendingHealthRecord()
        {
            try
            {
                string p = PendingHealthPath;
                if (!File.Exists(p)) return null;
                byte[] bytes = File.ReadAllBytes(p);
                if (bytes.Length == 0) return null;
                using (MemoryStream ms = new MemoryStream(bytes))
                {
                    DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(PendingUpdateHealthRecord));
                    return ser.ReadObject(ms) as PendingUpdateHealthRecord;
                }
            }
            catch
            {
                return null;
            }
        }

        public static void WritePendingHealthRecord(PendingUpdateHealthRecord rec)
        {
            if (rec == null) return;
            try
            {
                using (MemoryStream ms = new MemoryStream())
                {
                    DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(PendingUpdateHealthRecord));
                    ser.WriteObject(ms, rec);
                    string err;
                    AppDataStore.WriteFileAtomicWithReplace(PendingHealthPath, ms.ToArray(), null, out err);
                }
            }
            catch (Exception ex)
            {
                AppLog.Warn("Updater.Health", "Failed writing pending_update.json", ex);
            }
        }

        /// <summary>
        /// Called at the VERY START of Process startup: if a previous updated version crashed twice before
        /// marking healthy while .bak still exists, records the strike (and allows safe rollback recovery).
        /// </summary>
        public static bool RecordStartupAttemptAndCheckRollbackNeeded(string currentExePath, out PendingUpdateHealthRecord pending)
        {
            pending = ReadPendingHealthRecord();
            if (pending == null) return false;
            try
            {
                if (!string.IsNullOrEmpty(pending.TargetExe) && !string.IsNullOrEmpty(currentExePath) &&
                    !string.Equals(Path.GetFullPath(pending.TargetExe), Path.GetFullPath(currentExePath), StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
                pending.LaunchAttempts++;
                WritePendingHealthRecord(pending);
                return pending.LaunchAttempts >= 3 && File.Exists(pending.BackupExe);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Called ONLY AFTER GlassDeskHost completes full healthy initialization (config loaded, widgets shown, tray ready).
        /// Persists monotonic HighestInstalledVersion and removes .bak + pending_update.json safely.
        /// </summary>
        public static void MarkUpdateHealthyAndCleanupBackup(GlassDeskConfig cfg)
        {
            try
            {
                if (cfg != null)
                {
                    if (cfg.Update == null) cfg.Update = UpdateSettings.CreateDefault();
                    Version curV;
                    Version highV;
                    if (TryParseVersion(AppInfo.Version, out curV))
                    {
                        if (!TryParseVersion(cfg.Update.HighestInstalledVersion, out highV) || curV > highV)
                        {
                            cfg.Update.HighestInstalledVersion = AppInfo.Version;
                            AppDataStore.SaveDeferred(cfg, 400);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                AppLog.Warn("Updater.Health", "Failed updating HighestInstalledVersion", ex);
            }

            try
            {
                PendingUpdateHealthRecord rec = ReadPendingHealthRecord();
                if (rec != null)
                {
                    if (!string.IsNullOrEmpty(rec.BackupExe) && File.Exists(rec.BackupExe))
                    {
                        SafeDelete(rec.BackupExe);
                    }
                    SafeDelete(PendingHealthPath);
                }
            }
            catch (Exception ex)
            {
                AppLog.Warn("Updater.Health", "Failed clearing verified update backup", ex);
            }

            CleanupOldUpdateArtifacts();
        }

        /// <summary>
        /// Token-safe cleanup: ONLY removes orphaned staging files older than 24 hours,
        /// and NEVER deletes files referenced by an active pending_update.json!
        /// </summary>
        public static void CleanupOldUpdateArtifacts()
        {
            try
            {
                PendingUpdateHealthRecord activeRec = ReadPendingHealthRecord();
                string activeToken = (activeRec != null) ? (activeRec.Token ?? "") : "";

                // Only remove target .bak when no pending_update.json is awaiting healthy verification
                if (activeRec == null)
                {
                    try
                    {
                        string exePath = Process.GetCurrentProcess().MainModule.FileName;
                        string bakPath = exePath + ".bak";
                        if (File.Exists(bakPath))
                        {
                            FileInfo bfi = new FileInfo(bakPath);
                            if ((DateTime.UtcNow - bfi.LastWriteTimeUtc).TotalHours >= 24.0)
                            {
                                SafeDelete(bakPath);
                            }
                        }
                    }
                    catch (Exception _swEx) { AppLog.Swallow(_swEx, "AutoUpdater"); }
                }

                string dir = Path.Combine(AppDataStore.DataDir, "updates");
                if (!Directory.Exists(dir)) return;
                string[] files = Directory.GetFiles(dir);
                for (int i = 0; i < files.Length; i++)
                {
                    string f = files[i];
                    string name = Path.GetFileName(f);
                    if (string.Equals(name, "pending_update.json", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!string.IsNullOrEmpty(activeToken) && name.IndexOf(activeToken, StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    try
                    {
                        FileInfo fi = new FileInfo(f);
                        if ((DateTime.UtcNow - fi.LastWriteTimeUtc).TotalHours >= 24.0)
                        {
                            fi.Delete();
                        }
                    }
                    catch (Exception _swEx) { AppLog.Swallow(_swEx, "AutoUpdater"); }
                }
            }
            catch (Exception ex)
            {
                AppLog.Warn("Updater.Cleanup", "CleanupOldUpdateArtifacts encountered an error", ex);
            }
        }

        /// <summary>
        /// Self-executable update helper (`--apply-update`) replacing fragile `.cmd` batch scripts.
        /// Runs from staged `GlassDesk_new_<token>.exe`, re-verifies its own SHA-256, waits cleanly for old PID,
        /// executes atomic same-dir rename swap, writes pending health record, and launches target exe!
        /// </summary>
        public static int RunSelfApplyUpdateHelper(string[] args)
        {
            int oldPid = 0;
            string targetExe = "";
            string expectedSha = "";
            string oldVer = "0.0.0";
            string newVer = AppInfo.Version;
            string token = "";

            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string a = args[i] ?? "";
                    if (string.Equals(a, "--pid", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) int.TryParse(args[++i], out oldPid);
                    else if (string.Equals(a, "--target", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) targetExe = args[++i];
                    else if (string.Equals(a, "--sha256", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) expectedSha = args[++i];
                    else if (string.Equals(a, "--from", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) oldVer = args[++i];
                    else if (string.Equals(a, "--to", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) newVer = args[++i];
                    else if (string.Equals(a, "--token", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) token = args[++i];
                }
            }

            string myExe = "";
            try { myExe = Process.GetCurrentProcess().MainModule.FileName; } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AutoUpdater"); }
            if (string.IsNullOrEmpty(myExe) || string.IsNullOrEmpty(targetExe)) return 2;

            Mutex updMutex = null;
            bool acquired = false;
            try
            {
                updMutex = new Mutex(false, UpdateMutexName);
                try { acquired = updMutex.WaitOne(10000); }
                catch (AbandonedMutexException) { acquired = true; }
                if (!acquired)
                {
                    AppLog.Warn("Updater.Helper", "Update mutex busy; aborting duplicate apply helper.", null);
                    return 3;
                }

                // Wait cleanly for old process to exit (up to 15s); abort cleanly if still stuck instead of forcing partial overwrite!
                if (oldPid > 0)
                {
                    bool exited = false;
                    try
                    {
                        Process oldProc = Process.GetProcessById(oldPid);
                        try { exited = oldProc.WaitForExit(15000); }
                        finally { oldProc.Dispose(); }
                    }
                    catch (ArgumentException)
                    {
                        exited = true; // already exited
                    }
                    catch
                    {
                        exited = true;
                    }
                    if (!exited)
                    {
                        AppLog.Error("Updater.Helper", "Old GlassDesk process did not exit within 15s; aborting update safely.", null);
                        return 4;
                    }
                    Thread.Sleep(250);
                }

                string swapErr;
                if (!AtomicSwapExecutable(myExe, targetExe, expectedSha, out swapErr))
                {
                    AppLog.Error("Updater.Helper", "AtomicSwapExecutable failed: " + swapErr, null);
                    TryLaunchNormalProcess(targetExe, "--update-failed");
                    return 5;
                }

                PendingUpdateHealthRecord rec = new PendingUpdateHealthRecord();
                rec.Token = token;
                rec.TargetExe = Path.GetFullPath(targetExe);
                rec.BackupExe = Path.GetFullPath(targetExe) + ".bak";
                rec.FromVersion = SanitizeArg(oldVer);
                rec.ToVersion = SanitizeArg(newVer);
                rec.CreatedUtc = DateTime.UtcNow.ToString("o");
                rec.LaunchAttempts = 0;
                WritePendingHealthRecord(rec);

                string launchArgs = "--updated-from " + SanitizeArg(oldVer) + " --updated-to " + SanitizeArg(newVer);
                if (!TryLaunchNormalProcess(targetExe, launchArgs))
                {
                    AppLog.Error("Updater.Helper", "Failed to start updated executable; rolling back .bak.", null);
                    string rbErr;
                    RollbackFromBackup(targetExe, out rbErr);
                    SafeDelete(PendingHealthPath);
                    TryLaunchNormalProcess(targetExe, "--update-failed");
                    return 6;
                }
                return 0;
            }
            catch (Exception ex)
            {
                AppLog.Error("Updater.Helper", "Unexpected error in --apply-update helper", ex);
                return 7;
            }
            finally
            {
                if (updMutex != null)
                {
                    if (acquired) { try { updMutex.ReleaseMutex(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AutoUpdater"); } }
                    updMutex.Dispose();
                }
            }
        }

        private static bool TryLaunchNormalProcess(string exePath, string arguments)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = exePath;
                psi.Arguments = arguments ?? "";
                psi.WorkingDirectory = Path.GetDirectoryName(exePath) ?? "";
                psi.UseShellExecute = true;
                Process.Start(psi);
                return true;
            }
            catch
            {
                return false;
            }
        }

        // ==================== Scheduler & Update Flow ====================

        public void StartScheduler()
        {
            StopScheduler();

            _startupDelayTimer = new DispatcherTimer(DispatcherPriority.Background);
            _startupDelayTimer.Interval = TimeSpan.FromSeconds(25);
            _startupDelayTimer.Tick += delegate
            {
                if (_startupDelayTimer != null) _startupDelayTimer.Stop();
                EvaluateScheduledCheck();
            };
            _startupDelayTimer.Start();

            _periodicTimer = new DispatcherTimer(DispatcherPriority.Background);
            _periodicTimer.Interval = TimeSpan.FromMinutes(60);
            _periodicTimer.Tick += delegate
            {
                EvaluateScheduledCheck();
            };
            _periodicTimer.Start();
        }

        public void StopScheduler()
        {
            if (_startupDelayTimer != null)
            {
                _startupDelayTimer.Stop();
                _startupDelayTimer = null;
            }
            if (_periodicTimer != null)
            {
                _periodicTimer.Stop();
                _periodicTimer = null;
            }
        }

        public void EvaluateScheduledCheck()
        {
            if (_host == null || _host.Config == null || _host.Config.Update == null) return;
            UpdateSettings u = _host.Config.Update;
            if (!u.AutoUpdateEnabled) return;

            if (DateTime.UtcNow < _nextRetryBackoffUtc) return;

            DateTime lastUtc;
            if (TryParseUtc(u.LastCheckUtc, out lastUtc))
            {
                int intervalHrs = Math.Max(1, u.CheckIntervalHours);
                if ((DateTime.UtcNow - lastUtc).TotalHours < intervalHrs)
                {
                    return;
                }
            }

            CheckNowAsync(false);
        }

        public void CheckNowAsync(bool isManual)
        {
            if (Interlocked.CompareExchange(ref _isBusyFlag, 1, 0) != 0)
            {
                return;
            }

            SetStatus(L.T("upd_status_checking"));
            bool allowMirror = (_host != null && _host.Config != null && _host.Config.Update != null)
                ? _host.Config.Update.UseMirrorFallback
                : true;

            ThreadPool.QueueUserWorkItem(delegate
            {
                Mutex updMutex = null;
                bool acquired = false;
                try
                {
                    updMutex = new Mutex(false, UpdateMutexName);
                    try { acquired = updMutex.WaitOne(0); }
                    catch (AbandonedMutexException) { acquired = true; }
                    if (!acquired)
                    {
                        SetStatus(L.T("upd_status_busy_other"));
                        return;
                    }
                    RunUpdateFlow(isManual, allowMirror);
                }
                catch (Exception ex)
                {
                    AppLog.Error("Updater.Flow", "Update flow threw exception", ex);
                    SetStatus(L.F("upd_status_failed", ex.Message));
                    ScheduleFailureBackoff();
                }
                finally
                {
                    if (updMutex != null)
                    {
                        if (acquired) { try { updMutex.ReleaseMutex(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AutoUpdater"); } }
                        updMutex.Dispose();
                    }
                    Interlocked.Exchange(ref _isBusyFlag, 0);
                    NotifyStatusChangedOnUI();
                }
            });
        }

        private void ScheduleFailureBackoff()
        {
            _nextRetryBackoffUtc = DateTime.UtcNow.AddMinutes(30);
        }

        private void RecordSuccessfulCheckTimestamp(string latestVerStr)
        {
            string nowIso = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
            InvokeOnUI(delegate
            {
                if (_host != null && _host.Config != null && _host.Config.Update != null)
                {
                    _host.Config.Update.LastCheckUtc = nowIso;
                    if (!string.IsNullOrEmpty(latestVerStr)) _host.Config.Update.LastKnownVersion = latestVerStr;
                    AppDataStore.SaveDeferred(_host.Config, 500);
                }
            });
        }

        private void RunUpdateFlow(bool isManual, bool allowMirror)
        {
            Version currentVer;
            if (!TryParseVersion(AppInfo.Version, out currentVer))
            {
                currentVer = new Version(2, 0, 0, 0);
            }

            string highestInstalled = (_host != null && _host.Config != null && _host.Config.Update != null)
                ? _host.Config.Update.HighestInstalledVersion
                : AppInfo.Version;

            DiscoveredRelease latest = FetchLatestRelease(allowMirror);
            if (latest == null || latest.ParsedVersion == null)
            {
                SetStatus(L.T("upd_status_net_err"));
                ScheduleFailureBackoff();
                return;
            }

            string latestVerStr = FormatVersion(latest.ParsedVersion);

            string eligErrKey;
            if (!EvaluateVersionEligibility(latest.ParsedVersion, currentVer, highestInstalled, null, out eligErrKey))
            {
                if (latest.ParsedVersion <= currentVer)
                {
                    RecordSuccessfulCheckTimestamp(latestVerStr);
                    SetStatus(L.F("upd_status_latest", AppInfo.Version));
                    if (isManual)
                    {
                        InvokeOnUI(delegate
                        {
                            _host.ShowTrayBalloon(L.T("upd_balloon_title"), L.F("upd_status_latest", AppInfo.Version));
                        });
                    }
                }
                else
                {
                    SetStatus(L.T(eligErrKey));
                }
                return;
            }

            if (!IsAllowedOfficialReleaseUrl(latest.DownloadUrl))
            {
                AppLog.Warn("Updater.Trust", "Blocked untrusted download URL: " + latest.DownloadUrl, null);
                SetStatus(L.T("upd_status_untrusted_mirror"));
                return;
            }

            // On manual check, show concise plain-language highlights before downloading the new version!
            if (isManual)
            {
                bool proceed = true;
                using (ManualResetEventSlim waitDlg = new ManualResetEventSlim(false))
                {
                    InvokeOnUI(delegate
                    {
                        try { proceed = WhatsNewWindow.ShowRemoteUpdatePreview(latestVerStr, latest.ReleaseBody); }
                        catch (Exception _swEx) { AppLog.Swallow(_swEx, "AutoUpdater"); proceed = true; }
                        finally { waitDlg.Set(); }
                    });
                    waitDlg.Wait(TimeSpan.FromMinutes(10));
                }
                if (!proceed)
                {
                    RecordSuccessfulCheckTimestamp(latestVerStr);
                    SetStatus(L.F("upd_status_available", latestVerStr));
                    return;
                }
            }

            bool stillAutoEnabled = true;
            if (!isManual)
            {
                if (_host != null && _host.Config != null && _host.Config.Update != null)
                {
                    stillAutoEnabled = _host.Config.Update.AutoUpdateEnabled;
                }
                if (!stillAutoEnabled)
                {
                    RecordSuccessfulCheckTimestamp(latestVerStr);
                    SetStatus(L.F("upd_status_available", latestVerStr));
                    return;
                }
            }

            string currentExe = Process.GetCurrentProcess().MainModule.FileName;
            string currentDir = Path.GetDirectoryName(currentExe);
            bool needElevation = !CanWriteDirectory(currentDir);
            if (needElevation && !isManual)
            {
                SetStatus(L.F("upd_status_need_admin", latestVerStr));
                if (!_notifiedNeedAdminThisSession)
                {
                    _notifiedNeedAdminThisSession = true;
                    InvokeOnUI(delegate
                    {
                        _host.ShowTrayBalloon(L.T("upd_balloon_title"), L.F("upd_balloon_need_admin", latestVerStr));
                    });
                }
                return;
            }

            // Fetch official checksum asset — prefer DIRECT GitHub first so mirror cannot supply BOTH hash and binary!
            if (!string.IsNullOrEmpty(latest.ChecksumAssetUrl) && IsAllowedOfficialReleaseUrl(latest.ChecksumAssetUrl))
            {
                string directChecksum = TryHttpGetStringWithProxyFallback(latest.ChecksumAssetUrl, 10000, "text/plain");
                if (!string.IsNullOrEmpty(directChecksum))
                {
                    latest.ChecksumText = directChecksum;
                    latest.ChecksumFromDirectGitHub = true;
                }
                else if (allowMirror && latest.MetadataFromDirectGitHub)
                {
                    // Allow mirror checksum fetch ONLY when release metadata itself came from direct GitHub
                    latest.ChecksumText = TryDownloadTextViaMirrors(latest.ChecksumAssetUrl, 10000);
                }
            }

            // Strict Trust Gate (B1 P0): Never allow an untrusted mirror to supply BOTH metadata and checksum!
            if (!IsTrustedIntegritySource(latest.MetadataFromDirectGitHub, latest.ChecksumFromDirectGitHub))
            {
                AppLog.Warn("Updater.Trust", "Refused update because neither metadata nor checksum came from direct GitHub.", null);
                SetStatus(L.T("upd_status_untrusted_mirror"));
                ScheduleFailureBackoff();
                return;
            }

            string preResolvedHash = ResolveExpectedSha256(latest, latest.AssetName);
            if (!string.IsNullOrEmpty(preResolvedHash))
            {
                latest.ExpectedSha256 = preResolvedHash;
            }

            SetStatus(L.F("upd_status_downloading", latestVerStr));

            string stagingDir = UpdateStagingDir;
            string token = Guid.NewGuid().ToString("N").Substring(0, 8);
            string dlPath = Path.Combine(stagingDir, "dl_" + token + (latest.IsZip ? ".zip" : ".exe"));
            string newExePath = Path.Combine(stagingDir, "GlassDesk_new_" + token + ".exe");

            try
            {
                bool timedOut;
                bool downloaded = DownloadReleaseAsset(latest, dlPath, allowMirror, out timedOut);
                if (!downloaded || !File.Exists(dlPath))
                {
                    SetStatus(L.T(timedOut ? "upd_status_timeout" : "upd_status_dl_err"));
                    SafeDelete(dlPath);
                    ScheduleFailureBackoff();
                    if (isManual)
                    {
                        InvokeOnUI(delegate
                        {
                            _host.ShowTrayBalloon(L.T("upd_balloon_title"), L.T(timedOut ? "upd_status_timeout" : "upd_status_dl_err"));
                        });
                    }
                    return;
                }

                string expectedHash = ResolveExpectedSha256(latest, latest.AssetName);
                if (string.IsNullOrEmpty(expectedHash))
                {
                    SetStatus(L.T("upd_status_hash_missing"));
                    SafeDelete(dlPath);
                    ScheduleFailureBackoff();
                    return;
                }

                string actualHash = ComputeFileSha256(dlPath);
                if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
                {
                    SetStatus(L.T("upd_status_hash_err"));
                    SafeDelete(dlPath);
                    ScheduleFailureBackoff();
                    if (isManual)
                    {
                        InvokeOnUI(delegate { _host.ShowTrayBalloon(L.T("upd_balloon_title"), L.T("upd_status_hash_err")); });
                    }
                    return;
                }

                if (latest.IsZip)
                {
                    if (!ExtractExeFromZip(dlPath, newExePath))
                    {
                        SetStatus(L.T("upd_status_verify_err"));
                        SafeDelete(dlPath);
                        SafeDelete(newExePath);
                        ScheduleFailureBackoff();
                        return;
                    }
                    SafeDelete(dlPath);
                }
                else
                {
                    File.Move(dlPath, newExePath);
                }

                if (!ValidateX64PeExecutable(newExePath))
                {
                    SetStatus(L.T("upd_status_verify_err"));
                    SafeDelete(newExePath);
                    ScheduleFailureBackoff();
                    return;
                }

                // B1: Verify embedded Win32 FileVersion of extracted exe against tag & monotonic floor!
                Version extractedFileVer = ReadBinaryFileVersion(newExePath);
                string verErrKey;
                if (!EvaluateVersionEligibility(latest.ParsedVersion, currentVer, highestInstalled, extractedFileVer, out verErrKey))
                {
                    AppLog.Warn("Updater.Version", "Extracted exe failed version check: " + verErrKey, null);
                    SetStatus(L.T(verErrKey));
                    SafeDelete(newExePath);
                    ScheduleFailureBackoff();
                    return;
                }

                string newExeSha256 = ComputeFileSha256(newExePath);
                SetStatus(L.F("upd_status_applying", latestVerStr));
                RecordSuccessfulCheckTimestamp(latestVerStr);

                int pid = Process.GetCurrentProcess().Id;
                string helperArgs = string.Format(
                    "--apply-update --pid {0} --target \"{1}\" --sha256 {2} --from {3} --to {4} --token {5}",
                    pid,
                    currentExe.Replace("\"", ""),
                    newExeSha256,
                    SanitizeArg(AppInfo.Version),
                    SanitizeArg(latestVerStr),
                    token);

                InvokeOnUI(delegate
                {
                    try
                    {
                        AppDataStore.FlushSave();
                        AppDataStore.Save(_host.Config);

                        ProcessStartInfo psi = new ProcessStartInfo();
                        psi.FileName = newExePath;
                        psi.Arguments = helperArgs;
                        psi.WorkingDirectory = stagingDir;
                        psi.UseShellExecute = needElevation;
                        if (needElevation) psi.Verb = "runas";

                        Process helperProc = Process.Start(psi);
                        if (helperProc == null)
                        {
                            throw new InvalidOperationException("Failed to launch update helper process.");
                        }

                        // B3: Signal clean exit to watchdog ONLY AFTER helper process successfully starts (cancelling UAC never disarms watchdog!)
                        DesktopWatchdog.SignalCleanExit();
                        _host.ExitForSeamlessUpdate();
                    }
                    catch (Exception ex)
                    {
                        AppLog.Warn("Updater.LaunchHelper", "Update helper start cancelled or failed", ex);
                        SetStatus(L.F("upd_status_failed", ex.Message));
                        SafeDelete(newExePath);
                    }
                });
            }
            catch (Exception ex)
            {
                SafeDelete(dlPath);
                SafeDelete(newExePath);
                AppLog.Error("Updater.Flow", "Exception during download/verify", ex);
                SetStatus(L.F("upd_status_failed", ex.Message));
                ScheduleFailureBackoff();
            }
        }

        private DiscoveredRelease FetchLatestRelease(bool allowMirror)
        {
            string apiUrl = string.Format(
                "https://api.github.com/repos/{0}/{1}/releases/latest",
                AppInfo.GitHubOwner,
                AppInfo.GitHubRepo);

            string json = TryHttpGetStringWithProxyFallback(apiUrl, 12000, "application/vnd.github+json");
            if (!string.IsNullOrEmpty(json))
            {
                DiscoveredRelease rel = ParseReleaseApiJson(json, true);
                if (rel != null) return rel;
            }

            string webLatestUrl = string.Format(
                "https://github.com/{0}/{1}/releases/latest",
                AppInfo.GitHubOwner,
                AppInfo.GitHubRepo);
            DiscoveredRelease webRel = TryDiscoverViaRedirect(webLatestUrl, true);
            if (webRel != null) return webRel;

            if (allowMirror)
            {
                for (int i = 0; i < MirrorPrefixes.Length; i++)
                {
                    string mJson = TryHttpGetStringWithProxyFallback(MirrorPrefixes[i] + apiUrl, 12000, "application/vnd.github+json");
                    if (!string.IsNullOrEmpty(mJson))
                    {
                        DiscoveredRelease rel = ParseReleaseApiJson(mJson, false);
                        if (rel != null) return rel;
                    }
                }
                for (int i = 0; i < MirrorPrefixes.Length; i++)
                {
                    DiscoveredRelease rel = TryDiscoverViaRedirect(MirrorPrefixes[i] + webLatestUrl, false);
                    if (rel != null) return rel;
                }
            }
            return null;
        }

        internal static DiscoveredRelease ParseReleaseApiJson(string json, bool fromDirect)
        {
            try
            {
                byte[] bytes = Encoding.UTF8.GetBytes(json);
                using (MemoryStream ms = new MemoryStream(bytes))
                {
                    DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(GitHubReleaseDto));
                    GitHubReleaseDto dto = ser.ReadObject(ms) as GitHubReleaseDto;
                    if (dto == null || dto.Draft || dto.Prerelease || string.IsNullOrEmpty(dto.TagName))
                    {
                        return null;
                    }

                    Version parsed;
                    if (!TryParseVersion(dto.TagName, out parsed)) return null;

                    GitHubAssetDto exeAsset = null;
                    GitHubAssetDto zipAsset = null;
                    GitHubAssetDto exactShaSums = null;
                    GitHubAssetDto fallbackSha = null;

                    if (dto.Assets != null)
                    {
                        for (int i = 0; i < dto.Assets.Count; i++)
                        {
                            GitHubAssetDto a = dto.Assets[i];
                            if (a == null || string.IsNullOrEmpty(a.Name) || string.IsNullOrEmpty(a.BrowserDownloadUrl)) continue;
                            if (!IsAllowedOfficialReleaseUrl(a.BrowserDownloadUrl)) continue;

                            string nm = a.Name.Trim();
                            bool isZip;
                            if (IsOfficialReleaseAssetName(nm, out isZip))
                            {
                                if (!isZip) exeAsset = a;
                                else if (zipAsset == null) zipAsset = a;
                            }
                            else if (string.Equals(nm, "SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
                            {
                                exactShaSums = a;
                            }
                            else if (nm.EndsWith(".sha256", StringComparison.OrdinalIgnoreCase) && fallbackSha == null)
                            {
                                fallbackSha = a;
                            }
                        }
                    }

                    GitHubAssetDto chosen = (exeAsset != null) ? exeAsset : zipAsset;
                    if (chosen == null) return null;

                    GitHubAssetDto shaAsset = (exactShaSums != null) ? exactShaSums : fallbackSha;
                    DiscoveredRelease rel = new DiscoveredRelease();
                    rel.TagName = dto.TagName.Trim();
                    rel.ParsedVersion = parsed;
                    rel.DownloadUrl = chosen.BrowserDownloadUrl;
                    rel.AssetName = chosen.Name;
                    rel.IsZip = chosen.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
                    rel.ChecksumAssetUrl = (shaAsset != null) ? shaAsset.BrowserDownloadUrl : null;
                    rel.ReleaseBody = dto.Body;
                    rel.ExpectedSha256 = ExtractSha256ForFile(dto.Body, chosen.Name);
                    rel.MetadataFromDirectGitHub = fromDirect;
                    rel.ChecksumFromDirectGitHub = fromDirect && !string.IsNullOrEmpty(rel.ExpectedSha256);
                    return rel;
                }
            }
            catch
            {
                return null;
            }
        }

        private static DiscoveredRelease TryDiscoverViaRedirect(string url, bool fromDirect)
        {
            for (int proxyPass = 0; proxyPass < 2; proxyPass++)
            {
                try
                {
                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                    req.Method = "GET";
                    req.UserAgent = AppInfo.UserAgent;
                    req.Timeout = 10000;
                    req.ReadWriteTimeout = 10000;
                    req.AllowAutoRedirect = false;
                    if (proxyPass == 1) req.Proxy = null;

                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    {
                        string loc = resp.Headers["Location"];
                        if (string.IsNullOrEmpty(loc)) return null;
                        Match m = Regex.Match(loc, @"/releases/tag/([^/?#]+)", RegexOptions.IgnoreCase);
                        if (!m.Success) return null;
                        string tag = m.Groups[1].Value.Trim();
                        Version parsed;
                        if (!TryParseVersion(tag, out parsed)) return null;

                        string cleanTag = tag.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? tag : ("v" + FormatVersion(parsed));
                        string zipName = string.Format("GlassDesk-{0}-win64.zip", cleanTag);
                        string baseDl = string.Format(
                            "https://github.com/{0}/{1}/releases/download/{2}/",
                            AppInfo.GitHubOwner, AppInfo.GitHubRepo, tag);

                        DiscoveredRelease rel = new DiscoveredRelease();
                        rel.TagName = tag;
                        rel.ParsedVersion = parsed;
                        rel.DownloadUrl = baseDl + zipName;
                        rel.AssetName = zipName;
                        rel.IsZip = true;
                        rel.ChecksumAssetUrl = baseDl + "SHA256SUMS.txt";
                        rel.MetadataFromDirectGitHub = fromDirect;
                        return rel;
                    }
                }
                catch (WebException wex)
                {
                    try
                    {
                        HttpWebResponse r = wex.Response as HttpWebResponse;
                        if (r != null) r.Close();
                    }
                    catch (Exception _swEx) { AppLog.Swallow(_swEx, "AutoUpdater"); }
                    if (proxyPass == 0 && IsLikelyProxyFailure(wex)) continue;
                    return null;
                }
                catch
                {
                    return null;
                }
            }
            return null;
        }

        private static bool DownloadReleaseAsset(DiscoveredRelease rel, string destPath, bool allowMirror, out bool timedOut)
        {
            timedOut = false;
            List<string> candidates = new List<string>();
            candidates.Add(rel.DownloadUrl);

            if (allowMirror)
            {
                for (int i = 0; i < MirrorPrefixes.Length; i++)
                {
                    candidates.Add(MirrorPrefixes[i] + rel.DownloadUrl);
                }
            }

            if (rel.IsZip && !string.IsNullOrEmpty(rel.TagName))
            {
                string altExe = string.Format(
                    "https://github.com/{0}/{1}/releases/download/{2}/GlassDesk.exe",
                    AppInfo.GitHubOwner, AppInfo.GitHubRepo, rel.TagName);
                if (!string.Equals(altExe, rel.DownloadUrl, StringComparison.OrdinalIgnoreCase))
                {
                    candidates.Add(altExe);
                    if (allowMirror)
                    {
                        for (int i = 0; i < MirrorPrefixes.Length; i++)
                        {
                            candidates.Add(MirrorPrefixes[i] + altExe);
                        }
                    }
                }
            }

            for (int i = 0; i < candidates.Count; i++)
            {
                string u = candidates[i];
                SafeDelete(destPath);
                bool hitTimeout;
                if (TryDownloadFileWithProxyFallback(u, destPath, 20000, 90000, out hitTimeout))
                {
                    if (u.EndsWith("/GlassDesk.exe", StringComparison.OrdinalIgnoreCase))
                    {
                        rel.IsZip = false;
                        rel.AssetName = "GlassDesk.exe";
                    }
                    return true;
                }
                if (hitTimeout) timedOut = true;
            }
            return false;
        }

        private static string TryDownloadTextViaMirrors(string rawUrl, int timeoutMs)
        {
            for (int i = 0; i < MirrorPrefixes.Length; i++)
            {
                string body = TryHttpGetStringWithProxyFallback(MirrorPrefixes[i] + rawUrl, timeoutMs, "text/plain");
                if (!string.IsNullOrEmpty(body)) return body;
            }
            return null;
        }

        private static bool IsLikelyProxyFailure(WebException wex)
        {
            if (wex == null) return false;
            return wex.Status == WebExceptionStatus.ProxyNameResolutionFailure
                || wex.Status == WebExceptionStatus.ConnectFailure
                || wex.Status == WebExceptionStatus.ConnectionClosed
                || wex.Status == WebExceptionStatus.Timeout;
        }

        private static string TryHttpGetStringWithProxyFallback(string url, int timeoutMs, string accept)
        {
            bool proxyFailed;
            string s = TryHttpGetStringOnce(url, timeoutMs, accept, false, out proxyFailed);
            if (!string.IsNullOrEmpty(s)) return s;
            if (proxyFailed)
            {
                // B4: Dead local proxy (e.g. closed 127.0.0.1:7890) -> retry bypassing system proxy!
                s = TryHttpGetStringOnce(url, timeoutMs, accept, true, out proxyFailed);
                if (!string.IsNullOrEmpty(s)) return s;
            }
            return null;
        }

        private static string TryHttpGetStringOnce(string url, int timeoutMs, string accept, bool bypassProxy, out bool proxyFailed)
        {
            proxyFailed = false;
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "GET";
                req.UserAgent = AppInfo.UserAgent;
                if (!string.IsNullOrEmpty(accept)) req.Accept = accept;
                req.Timeout = timeoutMs;
                req.ReadWriteTimeout = timeoutMs;
                req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                if (bypassProxy) req.Proxy = null;

                Stopwatch sw = Stopwatch.StartNew();
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    if (resp.StatusCode != HttpStatusCode.OK) return null;
                    using (Stream st = resp.GetResponseStream())
                    {
                        if (st == null) return null;
                        using (MemoryStream ms = new MemoryStream())
                        {
                            byte[] buf = new byte[16384];
                            int read;
                            while ((read = st.Read(buf, 0, buf.Length)) > 0)
                            {
                                if (sw.ElapsedMilliseconds > timeoutMs * 2) return null;
                                if (ms.Length + read > MaxTextDownloadBytes) return null; // 1 MB cap
                                ms.Write(buf, 0, read);
                            }
                            return Encoding.UTF8.GetString(ms.ToArray());
                        }
                    }
                }
            }
            catch (WebException wex)
            {
                proxyFailed = IsLikelyProxyFailure(wex);
                return null;
            }
            catch
            {
                return null;
            }
        }

        private static bool TryDownloadFileWithProxyFallback(string url, string destPath, int ioTimeoutMs, int totalDeadlineMs, out bool timedOut)
        {
            timedOut = false;
            bool proxyFailed;
            if (TryDownloadFileOnce(url, destPath, ioTimeoutMs, totalDeadlineMs, false, out proxyFailed, out timedOut))
            {
                return true;
            }
            if (proxyFailed && !timedOut)
            {
                SafeDelete(destPath);
                if (TryDownloadFileOnce(url, destPath, ioTimeoutMs, totalDeadlineMs, true, out proxyFailed, out timedOut))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool TryDownloadFileOnce(string url, string destPath, int ioTimeoutMs, int totalDeadlineMs, bool bypassProxy, out bool proxyFailed, out bool timedOut)
        {
            proxyFailed = false;
            timedOut = false;
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "GET";
                req.UserAgent = AppInfo.UserAgent;
                req.Timeout = ioTimeoutMs;
                req.ReadWriteTimeout = ioTimeoutMs;
                req.AllowAutoRedirect = true;
                if (bypassProxy) req.Proxy = null;

                Stopwatch sw = Stopwatch.StartNew();
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    if (resp.StatusCode != HttpStatusCode.OK) return false;
                    using (Stream st = resp.GetResponseStream())
                    {
                        if (st == null) return false;
                        using (FileStream fs = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            byte[] buf = new byte[32768];
                            long total = 0;
                            int read;
                            while ((read = st.Read(buf, 0, buf.Length)) > 0)
                            {
                                if (sw.ElapsedMilliseconds > totalDeadlineMs)
                                {
                                    timedOut = true;
                                    return false;
                                }
                                total += read;
                                if (total > 150L * 1024L * 1024L) return false;
                                fs.Write(buf, 0, read);
                            }
                            fs.Flush(true);
                            return total >= 100L * 1024L;
                        }
                    }
                }
            }
            catch (WebException wex)
            {
                proxyFailed = IsLikelyProxyFailure(wex);
                if (wex.Status == WebExceptionStatus.Timeout) timedOut = true;
                return false;
            }
            catch
            {
                return false;
            }
        }

        private static bool ExtractExeFromZip(string zipPath, string destExePath)
        {
            try
            {
                using (ZipArchive arc = ZipFile.OpenRead(zipPath))
                {
                    ZipArchiveEntry target = null;
                    for (int i = 0; i < arc.Entries.Count; i++)
                    {
                        ZipArchiveEntry e = arc.Entries[i];
                        if (string.Equals(e.Name, "GlassDesk.exe", StringComparison.OrdinalIgnoreCase))
                        {
                            target = e;
                            break;
                        }
                    }
                    if (target == null) return false;
                    using (Stream src = target.Open())
                    using (FileStream dst = new FileStream(destExePath, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        byte[] buf = new byte[32768];
                        int read;
                        long total = 0;
                        while ((read = src.Read(buf, 0, buf.Length)) > 0)
                        {
                            total += read;
                            if (total > 150L * 1024L * 1024L) return false;
                            dst.Write(buf, 0, read);
                        }
                        dst.Flush(true);
                        return total >= 200L * 1024L;
                    }
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool ValidateX64PeExecutable(string exePath)
        {
            try
            {
                FileInfo fi = new FileInfo(exePath);
                if (!fi.Exists || fi.Length < 200L * 1024L || fi.Length > 150L * 1024L * 1024L)
                {
                    return false;
                }
                using (FileStream fs = new FileStream(exePath, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    byte[] dos = new byte[64];
                    if (fs.Read(dos, 0, 64) != 64) return false;
                    if (dos[0] != 0x4D || dos[1] != 0x5A) return false; // 'M','Z'

                    int peOffset = BitConverter.ToInt32(dos, 60);
                    if (peOffset < 64 || peOffset + 26 > fi.Length) return false;

                    fs.Seek(peOffset, SeekOrigin.Begin);
                    byte[] pe = new byte[26];
                    if (fs.Read(pe, 0, 26) != 26) return false;
                    if (pe[0] != 0x50 || pe[1] != 0x45 || pe[2] != 0x00 || pe[3] != 0x00) return false; // 'P','E',0,0

                    ushort machine = BitConverter.ToUInt16(pe, 4);
                    if (machine != 0x8664) return false; // AMD64 x64

                    ushort optMagic = BitConverter.ToUInt16(pe, 24);
                    if (optMagic != 0x020B) return false; // PE32+
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        public static string ComputeFileSha256(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                byte[] hash = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder(64);
                for (int i = 0; i < hash.Length; i++)
                {
                    sb.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                }
                return sb.ToString();
            }
        }

        private static string ResolveExpectedSha256(DiscoveredRelease rel, string assetName)
        {
            if (rel == null || string.IsNullOrEmpty(assetName)) return null;
            if (!string.IsNullOrEmpty(rel.ChecksumText))
            {
                string h = ExtractSha256ForFile(rel.ChecksumText, assetName);
                if (!string.IsNullOrEmpty(h)) return h;
            }
            if (!string.IsNullOrEmpty(rel.ReleaseBody))
            {
                string h = ExtractSha256ForFile(rel.ReleaseBody, assetName);
                if (!string.IsNullOrEmpty(h)) return h;
            }
            return null;
        }

        public static string ExtractSha256ForFile(string text, string fileName)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(fileName)) return null;
            string target = fileName.Trim();
            string[] lines = text.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim().TrimStart('\uFEFF');
                if (line.Length < 64) continue;

                Match mA = Regex.Match(line, @"^`?([A-Fa-f0-9]{64})`?\s+\*?`?(?:[^`\s]*[/\\])?([^`\s/\\]+)`?(?:\s|$)");
                if (mA.Success && string.Equals(mA.Groups[2].Value, target, StringComparison.OrdinalIgnoreCase))
                {
                    return mA.Groups[1].Value.ToLowerInvariant();
                }

                Match mB = Regex.Match(line, @"(?:^|[\s|`*:/\\])" + Regex.Escape(target) + @"(?:[`*]*)\s*[:=\-|\s]+\s*`?([A-Fa-f0-9]{64})`?(?:[\s|`*]|$)", RegexOptions.IgnoreCase);
                if (mB.Success)
                {
                    return mB.Groups[1].Value.ToLowerInvariant();
                }
            }
            return null;
        }

        private static bool CanWriteDirectory(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return false;
            string probe = Path.Combine(dir, ".gd_write_test_" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                return true;
            }
            catch
            {
                SafeDelete(probe);
                return false;
            }
        }

        private static string SanitizeArg(string s)
        {
            if (string.IsNullOrEmpty(s)) return "0.0.0";
            return Regex.Replace(s, @"[^0-9A-Za-z.\-_]", "");
        }

        private static void SafeDelete(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path);
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "AutoUpdater"); }
        }

        public static bool TryParseVersion(string raw, out Version version)
        {
            version = null;
            if (string.IsNullOrEmpty(raw)) return false;
            string s = raw.Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s.Substring(1);
            int dash = s.IndexOf('-');
            if (dash >= 0) s = s.Substring(0, dash);
            int plus = s.IndexOf('+');
            if (plus >= 0) s = s.Substring(0, plus);
            string[] parts = s.Split('.');
            if (parts.Length < 2 || parts.Length > 4) return false;
            int[] nums = new int[4];
            for (int i = 0; i < parts.Length; i++)
            {
                int v;
                if (!int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out v) || v < 0)
                {
                    return false;
                }
                nums[i] = v;
            }
            version = new Version(nums[0], nums[1], nums[2], nums[3]);
            return true;
        }

        public static string FormatVersion(Version v)
        {
            if (v == null) return "0.0.0";
            if (v.Revision > 0) return string.Format("{0}.{1}.{2}.{3}", v.Major, v.Minor, v.Build, v.Revision);
            return string.Format("{0}.{1}.{2}", v.Major, v.Minor, v.Build);
        }

        public static bool TryParseUtc(string iso, out DateTime utc)
        {
            utc = DateTime.MinValue;
            if (string.IsNullOrEmpty(iso)) return false;
            return DateTime.TryParse(
                iso,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                out utc);
        }

        public static string FormatLastCheckLocal(string iso)
        {
            DateTime utc;
            if (!TryParseUtc(iso, out utc)) return L.T("upd_never_checked");
            return utc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
        }

        private void SetStatus(string text)
        {
            _statusText = text ?? "";
            NotifyStatusChangedOnUI();
        }

        private void NotifyStatusChangedOnUI()
        {
            InvokeOnUI(delegate
            {
                Action h = StatusChanged;
                if (h != null)
                {
                    try { h(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AutoUpdater"); }
                }
            });
        }

        private static void InvokeOnUI(Action action)
        {
            if (action == null) return;
            try
            {
                if (Application.Current != null && Application.Current.Dispatcher != null)
                {
                    if (Application.Current.Dispatcher.CheckAccess()) action();
                    else Application.Current.Dispatcher.BeginInvoke(action);
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "AutoUpdater"); }
        }
    }
}
