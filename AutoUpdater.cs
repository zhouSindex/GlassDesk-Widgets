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
    }

    public class AutoUpdater
    {
        private static readonly string[] MirrorPrefixes = new string[]
        {
            "https://gh-proxy.com/",
            "https://ghfast.top/",
            "https://mirror.ghproxy.com/"
        };

        private readonly GlassDeskHost _host;
        private DispatcherTimer _startupDelayTimer;
        private DispatcherTimer _periodicTimer;
        private int _isBusyFlag = 0;
        private string _statusText = "";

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

        public AutoUpdater(GlassDeskHost host)
        {
            _host = host;
            EnsureTls12();
        }

        private static void EnsureTls12()
        {
            try
            {
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
            }
            catch
            {
            }
            try
            {
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)12288; // TLS 1.3 (if OS supports)
            }
            catch
            {
            }
        }

        public static void CleanupOldUpdateArtifacts()
        {
            try
            {
                string exePath = Process.GetCurrentProcess().MainModule.FileName;
                string bakPath = exePath + ".bak";
                if (File.Exists(bakPath))
                {
                    try { File.Delete(bakPath); } catch { }
                }
            }
            catch
            {
            }

            try
            {
                string dir = Path.Combine(AppDataStore.DataDir, "updates");
                if (!Directory.Exists(dir)) return;
                string[] files = Directory.GetFiles(dir);
                for (int i = 0; i < files.Length; i++)
                {
                    try
                    {
                        FileInfo fi = new FileInfo(files[i]);
                        if ((DateTime.UtcNow - fi.LastWriteTimeUtc).TotalSeconds > 20)
                        {
                            fi.Delete();
                        }
                    }
                    catch
                    {
                    }
                }
            }
            catch
            {
            }
        }

        public void StartScheduler()
        {
            StopScheduler();

            // Delayed silent check after startup so app launch remains instantaneous
            _startupDelayTimer = new DispatcherTimer(DispatcherPriority.Background);
            _startupDelayTimer.Interval = TimeSpan.FromSeconds(25);
            _startupDelayTimer.Tick += delegate
            {
                if (_startupDelayTimer != null) _startupDelayTimer.Stop();
                EvaluateScheduledCheck();
            };
            _startupDelayTimer.Start();

            // Lightweight hourly wakeup to check whether the configured interval (24h / 48h / 168h) has elapsed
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
                try
                {
                    RunUpdateFlow(isManual, allowMirror);
                }
                catch (Exception ex)
                {
                    SetStatus(L.F("upd_status_failed", ex.Message));
                }
                finally
                {
                    Interlocked.Exchange(ref _isBusyFlag, 0);
                    NotifyStatusChangedOnUI();
                }
            });
        }

        private void RunUpdateFlow(bool isManual, bool allowMirror)
        {
            Version currentVer;
            if (!TryParseVersion(AppInfo.Version, out currentVer))
            {
                currentVer = new Version(1, 5, 0, 0);
            }

            DiscoveredRelease latest = FetchLatestRelease(allowMirror);
            if (latest == null || latest.ParsedVersion == null)
            {
                SetStatus(L.T("upd_status_net_err"));
                return;
            }

            // Record successful check timestamp immediately
            string nowIso = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
            string latestVerStr = FormatVersion(latest.ParsedVersion);
            InvokeOnUI(delegate
            {
                if (_host != null && _host.Config != null && _host.Config.Update != null)
                {
                    _host.Config.Update.LastCheckUtc = nowIso;
                    _host.Config.Update.LastKnownVersion = latestVerStr;
                    AppDataStore.SaveDeferred(_host.Config, 500);
                }
            });

            if (latest.ParsedVersion <= currentVer)
            {
                SetStatus(L.F("upd_status_latest", AppInfo.Version));
                if (isManual)
                {
                    InvokeOnUI(delegate
                    {
                        _host.ShowTrayBalloon(L.T("upd_balloon_title"), L.F("upd_status_latest", AppInfo.Version));
                    });
                }
                return;
            }

            // If a scheduled check started but user toggled AutoUpdate off while checking, abort before downloading
            bool stillAutoEnabled = true;
            if (!isManual)
            {
                if (_host != null && _host.Config != null && _host.Config.Update != null)
                {
                    stillAutoEnabled = _host.Config.Update.AutoUpdateEnabled;
                }
                if (!stillAutoEnabled)
                {
                    SetStatus(L.F("upd_status_available", latestVerStr));
                    return;
                }
            }

            string currentExe = Process.GetCurrentProcess().MainModule.FileName;
            string currentDir = Path.GetDirectoryName(currentExe);
            bool needElevation = !CanWriteDirectory(currentDir);
            if (needElevation && !isManual)
            {
                // Avoid unexpected background UAC popups; surface cleanly in status
                SetStatus(L.F("upd_status_need_admin", latestVerStr));
                return;
            }

            // Fetch official checksum asset (prefer direct GitHub first for integrity)
            if (!string.IsNullOrEmpty(latest.ChecksumAssetUrl))
            {
                latest.ChecksumText = TryDownloadTextWithFallback(latest.ChecksumAssetUrl, allowMirror, 10000);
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
                bool downloaded = DownloadReleaseAsset(latest, dlPath, allowMirror);
                if (!downloaded || !File.Exists(dlPath))
                {
                    SetStatus(L.T("upd_status_dl_err"));
                    SafeDelete(dlPath);
                    return;
                }

                // Re-resolve exact SHA-256 for the ACTUAL downloaded asset (handles .zip -> GlassDesk.exe fallback!)
                string expectedHash = ResolveExpectedSha256(latest, latest.AssetName);
                if (string.IsNullOrEmpty(expectedHash))
                {
                    // Strict integrity gate: NEVER install silently when official SHA-256 is absent or mismatched!
                    SetStatus(L.T("upd_status_hash_missing"));
                    SafeDelete(dlPath);
                    return;
                }

                string actualHash = ComputeFileSha256(dlPath);
                if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
                {
                    SetStatus(L.T("upd_status_hash_err"));
                    SafeDelete(dlPath);
                    return;
                }

                if (latest.IsZip)
                {
                    if (!ExtractExeFromZip(dlPath, newExePath))
                    {
                        SetStatus(L.T("upd_status_verify_err"));
                        SafeDelete(dlPath);
                        SafeDelete(newExePath);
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
                    return;
                }

                SetStatus(L.F("upd_status_applying", latestVerStr));

                string scriptPath = Path.Combine(stagingDir, "apply_update_" + token + ".cmd");
                int pid = Process.GetCurrentProcess().Id;
                WriteApplyScript(scriptPath, pid, currentExe, newExePath, AppInfo.Version, latestVerStr);

                // Flush config & launch detached updater right before cleanly shutting down
                InvokeOnUI(delegate
                {
                    try
                    {
                        DesktopWatchdog.SignalCleanExit();
                        AppDataStore.FlushSave();
                        AppDataStore.Save(_host.Config);

                        ProcessStartInfo psi = new ProcessStartInfo();
                        psi.FileName = "cmd.exe";
                        psi.Arguments = "/c \"" + scriptPath + "\"";
                        psi.WindowStyle = ProcessWindowStyle.Hidden;
                        psi.CreateNoWindow = true;
                        psi.UseShellExecute = needElevation;
                        if (needElevation) psi.Verb = "runas";

                        Process.Start(psi);
                        _host.ExitForSeamlessUpdate();
                    }
                    catch (Exception ex)
                    {
                        SetStatus(L.F("upd_status_failed", ex.Message));
                        SafeDelete(newExePath);
                        SafeDelete(scriptPath);
                    }
                });
            }
            catch (Exception ex)
            {
                SafeDelete(dlPath);
                SafeDelete(newExePath);
                SetStatus(L.F("upd_status_failed", ex.Message));
            }
        }

        private DiscoveredRelease FetchLatestRelease(bool allowMirror)
        {
            string apiUrl = string.Format(
                "https://api.github.com/repos/{0}/{1}/releases/latest",
                AppInfo.GitHubOwner,
                AppInfo.GitHubRepo);

            // 1. Direct official GitHub Releases REST API
            string json = TryHttpGetString(apiUrl, 12000, "application/vnd.github+json");
            if (!string.IsNullOrEmpty(json))
            {
                DiscoveredRelease rel = ParseReleaseApiJson(json, true);
                if (rel != null) return rel;
            }

            // 2. Direct GitHub web /releases/latest redirect (bypasses REST API 60/hr rate limit!)
            string webLatestUrl = string.Format(
                "https://github.com/{0}/{1}/releases/latest",
                AppInfo.GitHubOwner,
                AppInfo.GitHubRepo);
            DiscoveredRelease webRel = TryDiscoverViaRedirect(webLatestUrl, true);
            if (webRel != null) return webRel;

            // 3. Mirror fallback when direct GitHub is unreachable
            if (allowMirror)
            {
                for (int i = 0; i < MirrorPrefixes.Length; i++)
                {
                    string mirroredApi = MirrorPrefixes[i] + apiUrl;
                    string mJson = TryHttpGetString(mirroredApi, 12000, "application/vnd.github+json");
                    if (!string.IsNullOrEmpty(mJson))
                    {
                        DiscoveredRelease rel = ParseReleaseApiJson(mJson, false);
                        if (rel != null) return rel;
                    }
                }
                for (int i = 0; i < MirrorPrefixes.Length; i++)
                {
                    string mirroredWeb = MirrorPrefixes[i] + webLatestUrl;
                    DiscoveredRelease rel = TryDiscoverViaRedirect(mirroredWeb, false);
                    if (rel != null) return rel;
                }
            }

            return null;
        }

        private static DiscoveredRelease ParseReleaseApiJson(string json, bool fromDirect)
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
                    GitHubAssetDto shaAsset = null;

                    if (dto.Assets != null)
                    {
                        for (int i = 0; i < dto.Assets.Count; i++)
                        {
                            GitHubAssetDto a = dto.Assets[i];
                            if (a == null || string.IsNullOrEmpty(a.Name) || string.IsNullOrEmpty(a.BrowserDownloadUrl)) continue;
                            string nm = a.Name;
                            if (string.Equals(nm, "GlassDesk.exe", StringComparison.OrdinalIgnoreCase))
                            {
                                exeAsset = a;
                            }
                            else if (nm.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && exeAsset == null)
                            {
                                exeAsset = a;
                            }
                            else if (nm.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) &&
                                     nm.IndexOf("GlassDesk", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                zipAsset = a;
                            }
                            else if (nm.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && zipAsset == null)
                            {
                                zipAsset = a;
                            }
                            else if (nm.EndsWith(".sha256", StringComparison.OrdinalIgnoreCase) ||
                                     nm.IndexOf("SHA256", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                shaAsset = a;
                            }
                        }
                    }

                    GitHubAssetDto chosen = (exeAsset != null) ? exeAsset : zipAsset;
                    if (chosen == null) return null;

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
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "GET";
                req.UserAgent = AppInfo.UserAgent;
                req.Timeout = 10000;
                req.ReadWriteTimeout = 10000;
                req.AllowAutoRedirect = false;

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
                catch { }
                return null;
            }
            catch
            {
                return null;
            }
        }

        private static bool DownloadReleaseAsset(DiscoveredRelease rel, string destPath, bool allowMirror)
        {
            List<string> candidates = new List<string>();
            candidates.Add(rel.DownloadUrl);

            if (allowMirror)
            {
                for (int i = 0; i < MirrorPrefixes.Length; i++)
                {
                    candidates.Add(MirrorPrefixes[i] + rel.DownloadUrl);
                }
            }

            // If fallback redirect guessed .zip, also allow direct GlassDesk.exe asset if zip 404s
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
                if (TryDownloadFile(u, destPath, 45000))
                {
                    // If we fell back to the bare .exe URL, update BOTH IsZip and AssetName so SHA-256 matches GlassDesk.exe!
                    if (u.EndsWith("/GlassDesk.exe", StringComparison.OrdinalIgnoreCase))
                    {
                        rel.IsZip = false;
                        rel.AssetName = "GlassDesk.exe";
                    }
                    return true;
                }
            }
            return false;
        }

        private static string TryDownloadTextWithFallback(string rawUrl, bool allowMirror, int timeoutMs)
        {
            string body = TryHttpGetString(rawUrl, timeoutMs, "text/plain");
            if (!string.IsNullOrEmpty(body)) return body;
            if (allowMirror)
            {
                for (int i = 0; i < MirrorPrefixes.Length; i++)
                {
                    body = TryHttpGetString(MirrorPrefixes[i] + rawUrl, timeoutMs, "text/plain");
                    if (!string.IsNullOrEmpty(body)) return body;
                }
            }
            return null;
        }

        private static string TryHttpGetString(string url, int timeoutMs, string accept)
        {
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "GET";
                req.UserAgent = AppInfo.UserAgent;
                if (!string.IsNullOrEmpty(accept)) req.Accept = accept;
                req.Timeout = timeoutMs;
                req.ReadWriteTimeout = timeoutMs;
                req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;

                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    if (resp.StatusCode != HttpStatusCode.OK) return null;
                    using (Stream st = resp.GetResponseStream())
                    {
                        if (st == null) return null;
                        using (StreamReader sr = new StreamReader(st, Encoding.UTF8))
                        {
                            return sr.ReadToEnd();
                        }
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        private static bool TryDownloadFile(string url, string destPath, int timeoutMs)
        {
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "GET";
                req.UserAgent = AppInfo.UserAgent;
                req.Timeout = timeoutMs;
                req.ReadWriteTimeout = timeoutMs;
                req.AllowAutoRedirect = true;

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
                                total += read;
                                if (total > 150L * 1024L * 1024L) return false; // 150 MB guard
                                fs.Write(buf, 0, read);
                            }
                            return total >= 100L * 1024L;
                        }
                    }
                }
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
                        return total >= 200L * 1024L;
                    }
                }
            }
            catch
            {
                return false;
            }
        }

        private static bool ValidateX64PeExecutable(string exePath)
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

        private static string ComputeFileSha256(string path)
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
            // Prefer dedicated SHA256SUMS.txt asset first; then release notes body (exact filename match ONLY!)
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

        private static string ExtractSha256ForFile(string text, string fileName)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(fileName)) return null;
            string target = fileName.Trim();
            string[] lines = text.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim().TrimStart('\uFEFF');
                if (line.Length < 64) continue;

                // Format A (GNU sha256sum / GitHub standard): "<64-hex>  [*][./path/]<exact-filename>"
                Match mA = Regex.Match(line, @"^`?([A-Fa-f0-9]{64})`?\s+\*?`?(?:[^`\s]*[/\\])?([^`\s/\\]+)`?(?:\s|$)");
                if (mA.Success && string.Equals(mA.Groups[2].Value, target, StringComparison.OrdinalIgnoreCase))
                {
                    return mA.Groups[1].Value.ToLowerInvariant();
                }

                // Format B (Labelled markdown line): "[`]<exact-filename>[`][: |=]+[`]<64-hex>[`]"
                Match mB = Regex.Match(line, @"(?:^|[\s|`*:/\\])" + Regex.Escape(target) + @"(?:[`*]*)\s*[:=\-|\s]+\s*`?([A-Fa-f0-9]{64})`?(?:[\s|`*]|$)", RegexOptions.IgnoreCase);
                if (mB.Success)
                {
                    return mB.Groups[1].Value.ToLowerInvariant();
                }
            }
            // NEVER fall back to an arbitrary unmatched 64-hex string!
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

        private static void WriteApplyScript(
            string scriptPath,
            int oldPid,
            string targetExe,
            string newExe,
            string oldVer,
            string newVer)
        {
            string bakExe = targetExe + ".bak";
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("@echo off");
            sb.AppendLine("chcp 65001 >nul");
            sb.AppendLine("set \"TARGET=" + EscapeBatchValue(targetExe) + "\"");
            sb.AppendLine("set \"NEWEXE=" + EscapeBatchValue(newExe) + "\"");
            sb.AppendLine("set \"BAKEXE=" + EscapeBatchValue(bakExe) + "\"");
            sb.AppendLine("set /a WAIT=0");
            sb.AppendLine(":waitloop");
            sb.AppendLine("tasklist /FI \"PID eq " + oldPid + "\" 2>nul | find \"" + oldPid + "\" >nul");
            sb.AppendLine("if errorlevel 1 goto apply");
            sb.AppendLine("set /a WAIT+=1");
            sb.AppendLine("if %WAIT% GEQ 30 goto apply");
            sb.AppendLine("ping -n 2 127.0.0.1 >nul");
            sb.AppendLine("goto waitloop");
            sb.AppendLine(":apply");
            sb.AppendLine("ping -n 2 127.0.0.1 >nul");
            sb.AppendLine("if exist \"%TARGET%\" copy /Y \"%TARGET%\" \"%BAKEXE%\" >nul 2>&1");
            sb.AppendLine("set /a TRY=0");
            sb.AppendLine(":copyloop");
            sb.AppendLine("copy /Y \"%NEWEXE%\" \"%TARGET%\" >nul 2>&1");
            sb.AppendLine("if not errorlevel 1 goto relaunch");
            sb.AppendLine("set /a TRY+=1");
            sb.AppendLine("if %TRY% GEQ 12 goto rollback");
            sb.AppendLine("ping -n 2 127.0.0.1 >nul");
            sb.AppendLine("goto copyloop");
            sb.AppendLine(":relaunch");
            sb.AppendLine("del /F /Q \"%NEWEXE%\" >nul 2>&1");
            sb.AppendLine("start \"\" \"%TARGET%\" --updated-from " + SanitizeArg(oldVer) + " --updated-to " + SanitizeArg(newVer));
            sb.AppendLine("if errorlevel 1 goto rollback");
            sb.AppendLine("goto cleanup");
            sb.AppendLine(":rollback");
            sb.AppendLine("if exist \"%BAKEXE%\" copy /Y \"%BAKEXE%\" \"%TARGET%\" >nul 2>&1");
            sb.AppendLine("del /F /Q \"%NEWEXE%\" >nul 2>&1");
            sb.AppendLine("start \"\" \"%TARGET%\" --update-failed");
            sb.AppendLine(":cleanup");
            sb.AppendLine("del /F /Q \"%~f0\" >nul 2>&1");
            File.WriteAllText(scriptPath, sb.ToString(), new UTF8Encoding(false));
        }

        private static string EscapeBatchValue(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\"", "").Replace("%", "%%");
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
            catch
            {
            }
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
                    try { h(); } catch { }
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
            catch
            {
            }
        }
    }
}
