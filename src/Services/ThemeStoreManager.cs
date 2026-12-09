using System;
using System.Collections.Generic;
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
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using MediaFontFamily = System.Windows.Media.FontFamily;

namespace GlassDesk
{
    #region Official Theme Store Data Contracts

    [DataContract]
    public class ThemePackManifest
    {
        [DataMember(Name = "id")]
        public string Id { get; set; }

        [DataMember(Name = "name_zh")]
        public string NameZh { get; set; }

        [DataMember(Name = "name_tw")]
        public string NameTw { get; set; }

        [DataMember(Name = "name_en")]
        public string NameEn { get; set; }

        [DataMember(Name = "desc_zh")]
        public string DescZh { get; set; }

        [DataMember(Name = "desc_tw")]
        public string DescTw { get; set; }

        [DataMember(Name = "desc_en")]
        public string DescEn { get; set; }

        [DataMember(Name = "author")]
        public string Author { get; set; }

        [DataMember(Name = "version")]
        public string Version { get; set; }

        [DataMember(Name = "min_app_version")]
        public string MinAppVersion { get; set; }

        [DataMember(Name = "size_bytes")]
        public long SizeBytes { get; set; }

        [DataMember(Name = "sha256")]
        public string Sha256 { get; set; }

        [DataMember(Name = "download_url")]
        public string DownloadUrl { get; set; }

        [DataMember(Name = "preview_accent_hex")]
        public string PreviewAccentHex { get; set; }

        [DataMember(Name = "animation_load")]
        public string AnimationLoad { get; set; } // "low" | "medium" | "high"

        [DataMember(Name = "changes")]
        public List<string> Changes { get; set; } // "color","material","border","decor","animation","audio"

        // Pure declarative parameters (executable animation logic stays strictly in GlassDesk.exe!)
        [DataMember(Name = "color_preset")]
        public string ColorPreset { get; set; }

        [DataMember(Name = "custom_hex")]
        public string CustomHex { get; set; }

        [DataMember(Name = "glass_material")]
        public string GlassMaterial { get; set; }

        [DataMember(Name = "custom_opacity")]
        public int CustomOpacity { get; set; }

        [DataMember(Name = "border_mode")]
        public string BorderMode { get; set; }

        [DataMember(Name = "border_lace_style")]
        public string BorderLaceStyle { get; set; }

        [DataMember(Name = "border_custom_hex")]
        public string BorderCustomHex { get; set; }

        [DataMember(Name = "feather_blend")]
        public int FeatherBlend { get; set; }

        [DataMember(Name = "follow_system_theme")]
        public bool FollowSystemTheme { get; set; }

        [DataMember(Name = "festival_mode")]
        public string FestivalMode { get; set; } // "" | "starry" | "sakura" | ...

        [DataMember(Name = "starry_phase_override")]
        public string StarryPhaseOverride { get; set; }

        [DataMember(Name = "decor_scale_percent")]
        public int DecorScalePercent { get; set; }

        public string GetLocalizedName()
        {
            string lang = L.CurrentLanguage ?? "zh-CN";
            if (lang.StartsWith("zh-TW", StringComparison.OrdinalIgnoreCase) || lang.StartsWith("zh-HK", StringComparison.OrdinalIgnoreCase))
            {
                if (!string.IsNullOrEmpty(NameTw)) return NameTw;
            }
            if (lang.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
            {
                if (!string.IsNullOrEmpty(NameZh)) return NameZh;
            }
            if (!string.IsNullOrEmpty(NameEn)) return NameEn;
            return NameZh ?? Id ?? "Theme";
        }

        public string GetLocalizedDesc()
        {
            string lang = L.CurrentLanguage ?? "zh-CN";
            if (lang.StartsWith("zh-TW", StringComparison.OrdinalIgnoreCase) || lang.StartsWith("zh-HK", StringComparison.OrdinalIgnoreCase))
            {
                if (!string.IsNullOrEmpty(DescTw)) return DescTw;
            }
            if (lang.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
            {
                if (!string.IsNullOrEmpty(DescZh)) return DescZh;
            }
            if (!string.IsNullOrEmpty(DescEn)) return DescEn;
            return DescZh ?? "";
        }
    }

    [DataContract]
    public class ThemeCatalogDto
    {
        [DataMember(Name = "schema_version")]
        public int SchemaVersion { get; set; }

        [DataMember(Name = "updated_utc")]
        public string UpdatedUtc { get; set; }

        [DataMember(Name = "packs")]
        public List<ThemePackManifest> Packs { get; set; }
    }

    #endregion

    #region Security Validator (Origin, Zip-Slip, Extension Allowlist, Size & Image Dimensions)

    public static class ThemePackSecurityValidator
    {
        public const int MaxZipEntries = 64;
        public const long MaxSingleEntryBytes = 4L * 1024L * 1024L;      // 4 MB
        public const long MaxTotalUncompressedBytes = 24L * 1024L * 1024L; // 24 MB
        public const int MaxImageDimensionPx = 2048;

        private static readonly Regex SafePackIdRegex = new Regex("^[a-z0-9_-]{2,48}$", RegexOptions.Compiled);

        private static readonly string[] AllowedHosts = new string[]
        {
            "github.com",
            "raw.githubusercontent.com",
            "objects.githubusercontent.com",
            "release-assets.githubusercontent.com",
            "gh-proxy.com",
            "ghfast.top",
            "mirror.ghproxy.com"
        };

        private static readonly string[] AllowedAssetExtensions = new string[]
        {
            ".json", ".png", ".jpg", ".jpeg", ".webp", ".wav", ".mp3"
        };

        private static readonly string[] ImageExtensions = new string[]
        {
            ".png", ".jpg", ".jpeg", ".webp"
        };

        public static bool IsValidPackId(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            return SafePackIdRegex.IsMatch(id);
        }

        public static bool IsAllowedOriginUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return false;
            Uri uri;
            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out uri) || uri == null) return false;
            if (!string.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase)) return false;
            string host = (uri.Host ?? "").ToLowerInvariant();
            for (int i = 0; i < AllowedHosts.Length; i++)
            {
                if (string.Equals(host, AllowedHosts[i], StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        public static bool IsAllowedAssetExtension(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName)) return false;
            string ext = Path.GetExtension(fileName);
            if (string.IsNullOrEmpty(ext)) return false;
            for (int i = 0; i < AllowedAssetExtensions.Length; i++)
            {
                if (string.Equals(ext, AllowedAssetExtensions[i], StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static bool IsImageExtension(string fileName)
        {
            string ext = Path.GetExtension(fileName ?? "");
            for (int i = 0; i < ImageExtensions.Length; i++)
            {
                if (string.Equals(ext, ImageExtensions[i], StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        public static bool IsVersionCompatible(string minAppVersion, string currentAppVersion)
        {
            if (string.IsNullOrWhiteSpace(minAppVersion)) return true;
            Version minV;
            Version curV;
            if (!TryParseSemVer(minAppVersion, out minV)) return false;
            if (!TryParseSemVer(currentAppVersion, out curV)) return true;
            return curV >= minV;
        }

        public static bool TryParseSemVer(string text, out Version parsed)
        {
            parsed = null;
            if (string.IsNullOrWhiteSpace(text)) return false;
            string s = text.Trim().TrimStart('v', 'V');
            int dash = s.IndexOf('-');
            if (dash > 0) s = s.Substring(0, dash);
            string[] parts = s.Split('.');
            if (parts.Length < 2 || parts.Length > 4) return false;
            int major, minor, build = 0, rev = 0;
            if (!int.TryParse(parts[0], out major) || major < 0) return false;
            if (!int.TryParse(parts[1], out minor) || minor < 0) return false;
            if (parts.Length >= 3 && (!int.TryParse(parts[2], out build) || build < 0)) return false;
            if (parts.Length >= 4 && (!int.TryParse(parts[3], out rev) || rev < 0)) return false;
            parsed = new Version(major, minor, build, rev);
            return true;
        }

        public static bool ValidateManifestFields(ThemePackManifest m, out string error)
        {
            error = "";
            if (m == null)
            {
                error = L.T("store_err_manifest_invalid");
                return false;
            }
            if (!IsValidPackId(m.Id))
            {
                error = L.T("store_err_pack_id_invalid");
                return false;
            }
            if (string.IsNullOrWhiteSpace(m.NameZh) && string.IsNullOrWhiteSpace(m.NameEn))
            {
                error = L.T("store_err_manifest_invalid");
                return false;
            }
            if (!string.IsNullOrWhiteSpace(m.DownloadUrl) && !IsAllowedOriginUrl(m.DownloadUrl))
            {
                error = L.T("store_err_origin_blocked");
                return false;
            }
            if (!string.IsNullOrWhiteSpace(m.MinAppVersion))
            {
                Version dummy;
                if (!TryParseSemVer(m.MinAppVersion, out dummy))
                {
                    error = L.T("store_err_manifest_invalid");
                    return false;
                }
            }
            return true;
        }

        /// <summary>
        /// Strictly validates and atomically extracts an official theme pack .zip archive.
        /// Enforces SHA-256, entry count limit, per-file/total uncompressed limits, Zip-Slip rejection,
        /// strict extension allowlist (zero executables/scripts), image dimension cap (<= 2048px),
        /// and valid manifest.json before touching targetPackDir.
        /// </summary>
        public static bool ValidateAndExtractZipSafely(
            string zipPath,
            string targetPackDir,
            string expectedSha256,
            out ThemePackManifest manifest,
            out string error)
        {
            manifest = null;
            error = "";

            if (string.IsNullOrWhiteSpace(zipPath) || !File.Exists(zipPath))
            {
                error = L.T("store_err_zip_missing");
                return false;
            }
            if (string.IsNullOrWhiteSpace(targetPackDir))
            {
                error = L.T("store_err_path_escape");
                return false;
            }

            if (!string.IsNullOrWhiteSpace(expectedSha256))
            {
                string actual = AppDataStore.ComputeFileSha256(zipPath);
                if (!string.Equals(actual, expectedSha256.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    error = L.T("store_err_hash_mismatch");
                    return false;
                }
            }

            string fullTarget = Path.GetFullPath(targetPackDir);
            string stagingDir = fullTarget + ".staging_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            string bakDir = fullTarget + ".bak_" + Guid.NewGuid().ToString("N").Substring(0, 8);

            try
            {
                Directory.CreateDirectory(stagingDir);
                string stagingNorm = DataSafetyManager.NormalizeDirWithSlash(stagingDir);

                using (ZipArchive arc = ZipFile.OpenRead(zipPath))
                {
                    if (arc.Entries.Count == 0 || arc.Entries.Count > MaxZipEntries)
                    {
                        error = L.T("store_err_zip_limit");
                        return false;
                    }

                    long totalUncompressed = 0;
                    for (int i = 0; i < arc.Entries.Count; i++)
                    {
                        ZipArchiveEntry entry = arc.Entries[i];
                        string rawName = entry.FullName ?? "";
                        if (string.IsNullOrEmpty(rawName)) continue;

                        // Reject directory traversal, absolute paths, drive prefixes, UNC paths
                        if (rawName.StartsWith("/") || rawName.StartsWith("\\") || rawName.IndexOf(':') >= 0)
                        {
                            error = L.T("store_err_path_escape");
                            return false;
                        }
                        string[] segs = rawName.Split(new char[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);
                        for (int s = 0; s < segs.Length; s++)
                        {
                            if (segs[s] == "..")
                            {
                                error = L.T("store_err_path_escape");
                                return false;
                            }
                        }

                        // Directory entry
                        if (rawName.EndsWith("/") || rawName.EndsWith("\\")) continue;

                        if (!IsAllowedAssetExtension(entry.Name))
                        {
                            error = L.F("store_err_ext_blocked", entry.Name);
                            return false;
                        }

                        if (entry.Length > MaxSingleEntryBytes)
                        {
                            error = L.F("store_err_size_exceeded", entry.Name);
                            return false;
                        }
                        totalUncompressed += entry.Length;
                        if (totalUncompressed > MaxTotalUncompressedBytes)
                        {
                            error = L.T("store_err_total_size_exceeded");
                            return false;
                        }

                        string destPath = Path.GetFullPath(Path.Combine(stagingDir, rawName.Replace('/', Path.DirectorySeparatorChar)));
                        if (!destPath.StartsWith(stagingNorm, StringComparison.OrdinalIgnoreCase))
                        {
                            error = L.T("store_err_path_escape");
                            return false;
                        }

                        string destParent = Path.GetDirectoryName(destPath);
                        if (!string.IsNullOrEmpty(destParent) && !Directory.Exists(destParent))
                        {
                            Directory.CreateDirectory(destParent);
                        }

                        // Stream-copy enforcing exact byte ceiling even if Zip header lied about entry.Length!
                        long actualWritten = 0;
                        byte[] buf = new byte[32768];
                        using (Stream zs = entry.Open())
                        using (FileStream fs = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            int n;
                            while ((n = zs.Read(buf, 0, buf.Length)) > 0)
                            {
                                actualWritten += n;
                                if (actualWritten > MaxSingleEntryBytes)
                                {
                                    error = L.F("store_err_size_exceeded", entry.Name);
                                    return false;
                                }
                                fs.Write(buf, 0, n);
                            }
                        }

                        if (IsImageExtension(destPath))
                        {
                            string dimErr;
                            if (!ValidateImageDimensions(destPath, out dimErr))
                            {
                                error = dimErr;
                                return false;
                            }
                        }
                    }
                }

                string manifestPath = Path.Combine(stagingDir, "manifest.json");
                if (!File.Exists(manifestPath))
                {
                    error = L.T("store_err_manifest_missing");
                    return false;
                }

                ThemePackManifest parsed = ThemeStoreManager.DeserializeManifestFile(manifestPath);
                string mfErr;
                if (!ValidateManifestFields(parsed, out mfErr))
                {
                    error = mfErr;
                    return false;
                }

                // Atomic swap staging -> targetPackDir (preserving backup on failure)
                string targetParent = Path.GetDirectoryName(fullTarget);
                if (!string.IsNullOrEmpty(targetParent) && !Directory.Exists(targetParent))
                {
                    Directory.CreateDirectory(targetParent);
                }

                bool hadOld = Directory.Exists(fullTarget);
                if (hadOld)
                {
                    Directory.Move(fullTarget, bakDir);
                }
                try
                {
                    Directory.Move(stagingDir, fullTarget);
                    if (hadOld && Directory.Exists(bakDir))
                    {
                        try { Directory.Delete(bakDir, true); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "ThemeStoreManager"); }
                    }
                }
                catch (Exception swapEx)
                {
                    if (hadOld && Directory.Exists(bakDir) && !Directory.Exists(fullTarget))
                    {
                        try { Directory.Move(bakDir, fullTarget); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "ThemeStoreManager"); }
                    }
                    error = swapEx.Message;
                    return false;
                }

                manifest = parsed;
                return true;
            }
            catch (InvalidDataException)
            {
                error = L.T("store_err_zip_corrupt");
                return false;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
            finally
            {
                if (Directory.Exists(stagingDir))
                {
                    try { Directory.Delete(stagingDir, true); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "ThemeStoreManager"); }
                }
            }
        }

        public static bool ValidateImageDimensions(string imagePath, out string error)
        {
            error = "";
            try
            {
                using (FileStream fs = new FileStream(imagePath, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    BitmapDecoder dec = BitmapDecoder.Create(fs, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                    if (dec == null || dec.Frames == null || dec.Frames.Count == 0)
                    {
                        error = L.F("store_err_img_invalid", Path.GetFileName(imagePath));
                        return false;
                    }
                    BitmapFrame frame = dec.Frames[0];
                    if (frame.PixelWidth <= 0 || frame.PixelHeight <= 0 ||
                        frame.PixelWidth > MaxImageDimensionPx || frame.PixelHeight > MaxImageDimensionPx)
                    {
                        error = L.F("store_err_img_too_large", Path.GetFileName(imagePath), MaxImageDimensionPx);
                        return false;
                    }
                    return true;
                }
            }
            catch
            {
                error = L.F("store_err_img_invalid", Path.GetFileName(imagePath));
                return false;
            }
        }
    }

    #endregion

    #region Official Theme Store Manager

    public static class ThemeStoreManager
    {
        public const string OfficialCatalogUrl =
            "https://raw.githubusercontent.com/" + AppInfo.GitHubOwner + "/" + AppInfo.GitHubRepo + "/main/theme-store/catalog.json";

        private static readonly string[] MirrorPrefixes = new string[]
        {
            "https://gh-proxy.com/",
            "https://ghfast.top/",
            "https://mirror.ghproxy.com/"
        };

        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

        private static void EnsureTls()
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch (Exception _swEx) { AppLog.Swallow(_swEx, "ThemeStoreManager"); }
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)12288; } catch (Exception _swEx) { AppLog.Swallow(_swEx, "ThemeStoreManager"); }
        }

        public static string GetPackDir(string packId)
        {
            if (!ThemePackSecurityValidator.IsValidPackId(packId)) return "";
            return Path.Combine(AppDataStore.ThemesDir, packId);
        }

        public static bool IsPackDownloaded(string packId)
        {
            string dir = GetPackDir(packId);
            if (string.IsNullOrEmpty(dir)) return false;
            return File.Exists(Path.Combine(dir, "manifest.json"));
        }

        public static ThemePackManifest DeserializeManifestFile(string manifestPath)
        {
            try
            {
                if (!File.Exists(manifestPath)) return null;
                byte[] bytes = File.ReadAllBytes(manifestPath);
                if (bytes.Length == 0) return null;
                int off = (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) ? 3 : 0;
                using (MemoryStream ms = new MemoryStream(bytes, off, bytes.Length - off))
                {
                    DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(ThemePackManifest));
                    return ser.ReadObject(ms) as ThemePackManifest;
                }
            }
            catch
            {
                return null;
            }
        }

        public static ThemeCatalogDto DeserializeCatalogBytes(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) return null;
            try
            {
                int off = (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) ? 3 : 0;
                using (MemoryStream ms = new MemoryStream(bytes, off, bytes.Length - off))
                {
                    DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(ThemeCatalogDto));
                    return ser.ReadObject(ms) as ThemeCatalogDto;
                }
            }
            catch
            {
                return null;
            }
        }

        public static string SerializeManifest(ThemePackManifest manifest)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(ThemePackManifest));
                ser.WriteObject(ms, manifest);
                return Utf8NoBom.GetString(ms.ToArray());
            }
        }

        public static List<ThemePackManifest> ListDownloadedPacks()
        {
            return ListDownloadedPacksFromDir(AppDataStore.ThemesDir);
        }

        public static List<ThemePackManifest> ListDownloadedPacksFromDir(string themesRootDir)
        {
            List<ThemePackManifest> list = new List<ThemePackManifest>();
            if (string.IsNullOrWhiteSpace(themesRootDir) || !Directory.Exists(themesRootDir)) return list;
            try
            {
                string[] subDirs = Directory.GetDirectories(themesRootDir);
                Array.Sort(subDirs, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < subDirs.Length; i++)
                {
                    string mfPath = Path.Combine(subDirs[i], "manifest.json");
                    if (!File.Exists(mfPath)) continue;
                    ThemePackManifest m = DeserializeManifestFile(mfPath);
                    string err;
                    if (m != null && ThemePackSecurityValidator.ValidateManifestFields(m, out err))
                    {
                        list.Add(m);
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "ThemeStoreManager"); }
            return list;
        }

        public static long GetDirectorySizeBytes(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return 0;
            long sum = 0;
            try
            {
                string[] files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories);
                for (int i = 0; i < files.Length; i++)
                {
                    try { sum += new FileInfo(files[i]).Length; } catch (Exception _swEx) { AppLog.Swallow(_swEx, "ThemeStoreManager"); }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "ThemeStoreManager"); }
            return sum;
        }

        public static long GetDownloadedThemesDiskBytes()
        {
            return GetDirectorySizeBytes(AppDataStore.ThemesDir);
        }

        public static long GetPreviewCacheDiskBytes()
        {
            return GetDirectorySizeBytes(AppDataStore.StorePreviewCacheDir);
        }

        /// <summary>
        /// Removes ONLY re-downloadable store preview cache files and in-memory brush/sprite caches.
        /// NEVER touches downloaded theme packs in AppDataStore.ThemesDir!
        /// </summary>
        public static long ClearPreviewCacheOnly()
        {
            return ClearPreviewCacheInDir(AppDataStore.StorePreviewCacheDir, true);
        }

        public static long ClearPreviewCacheInDir(string previewCacheDir, bool clearInMemoryCaches)
        {
            long freed = GetDirectorySizeBytes(previewCacheDir);
            try
            {
                if (!string.IsNullOrWhiteSpace(previewCacheDir) && Directory.Exists(previewCacheDir))
                {
                    string[] files = Directory.GetFiles(previewCacheDir);
                    for (int i = 0; i < files.Length; i++)
                    {
                        try { File.Delete(files[i]); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "ThemeStoreManager"); }
                    }
                    string[] dirs = Directory.GetDirectories(previewCacheDir);
                    for (int i = 0; i < dirs.Length; i++)
                    {
                        try { Directory.Delete(dirs[i], true); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "ThemeStoreManager"); }
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "ThemeStoreManager"); }
            if (clearInMemoryCaches)
            {
                ThemeEngine.ClearAllBrushCaches();
                NaiwaAudioPlayer.ClearSpriteCache();
            }
            return freed;
        }

        public static List<ThemePackManifest> GetFallbackOfficialCatalog()
        {
            List<ThemePackManifest> list = new List<ThemePackManifest>();

            list.Add(new ThemePackManifest
            {
                Id = "aurora_ice_liquid",
                NameZh = "极光冰川液态",
                NameTw = "極光冰川液態",
                NameEn = "Aurora Ice Liquid",
                DescZh = "清透海盐冰蓝液态玻璃，通透低遮挡，适合浅色与渐变极光壁纸。",
                DescTw = "清透海鹽冰藍液態玻璃，通透低遮擋，適合淺色與漸層極光桌布。",
                DescEn = "Crystal ice-blue liquid glass tuned for bright and aurora wallpapers.",
                Author = "GlassDesk Official",
                Version = "1.0.0",
                MinAppVersion = "1.7.0",
                SizeBytes = 2048,
                PreviewAccentHex = "#6EC2F7",
                AnimationLoad = "low",
                Changes = new List<string> { "color", "material", "border" },
                ColorPreset = "ice_blue",
                CustomHex = "#6EC2F7",
                GlassMaterial = "liquid",
                CustomOpacity = 24,
                BorderMode = "normal",
                BorderLaceStyle = "starlight",
                BorderCustomHex = "#E4F4FF",
                FeatherBlend = 9,
                FollowSystemTheme = false,
                FestivalMode = "",
                StarryPhaseOverride = "auto",
                DecorScalePercent = 60
            });

            list.Add(new ThemePackManifest
            {
                Id = "btth_flame_lotus",
                NameZh = "斗破苍穹 · 异火莲",
                NameTw = "鬥破蒼穹 · 異火蓮",
                NameEn = "Battle Through the Heavens · Flame Lotus",
                DescZh = "单击悬浮火莲，化阵落在传送带中央。长按常驻火莲可重播彩蛋。",
                DescTw = "點按懸浮火蓮，化陣落在傳送帶中央。長按常駐火蓮可重播彩蛋。",
                DescEn = "Click to turn the floating lotus into a sigil and bring it to the center of the dock. Hold the docked lotus to replay.",
                Author = "GlassDesk Official",
                Version = "1.0.0",
                MinAppVersion = "2.0.0",
                SizeBytes = 4096,
                PreviewAccentHex = "#FF9952",
                AnimationLoad = "high",
                Changes = new List<string> { "color", "material", "border", "decor", "animation" },
                ColorPreset = "custom",
                CustomHex = "#1B2839",
                GlassMaterial = "frosted",
                CustomOpacity = 38,
                BorderMode = "normal",
                BorderLaceStyle = "none",
                BorderCustomHex = "#728DA2",
                FeatherBlend = 8,
                FollowSystemTheme = false,
                FestivalMode = "btth",
                StarryPhaseOverride = "auto",
                DecorScalePercent = 100
            });

            list.Add(new ThemePackManifest
            {
                Id = "starry_daynight_official",
                NameZh = "星空昼夜 · 官方星盘",
                NameTw = "星空晝夜 · 官方星盤",
                NameEn = "Starry Day & Night Official",
                DescZh = "内置双时段星盘切角与深空流星渲染（需 v1.7.0 及以上主程序引擎）。",
                DescTw = "內建雙時段星盤切角與深空流星渲染（需 v1.7.0 及以上主程式引擎）。",
                DescEn = "Dual-phase astrolabe day chamfer & deep-space meteor night engine (requires v1.7.0+).",
                Author = "GlassDesk Official",
                Version = "1.1.0",
                MinAppVersion = "1.7.0",
                SizeBytes = 3072,
                PreviewAccentHex = "#5A7CFF",
                AnimationLoad = "high",
                Changes = new List<string> { "color", "material", "border", "decor", "animation" },
                ColorPreset = "lavender",
                CustomHex = "#5A7CFF",
                GlassMaterial = "liquid",
                CustomOpacity = 30,
                BorderMode = "normal",
                BorderLaceStyle = "starlight",
                BorderCustomHex = "#D6E2FF",
                FeatherBlend = 9,
                FollowSystemTheme = false,
                FestivalMode = "starry",
                StarryPhaseOverride = "auto",
                DecorScalePercent = 60
            });

            list.Add(new ThemePackManifest
            {
                Id = "sakura_petal_lace",
                NameZh = "落樱花瓣蕾丝",
                NameTw = "落櫻花瓣蕾絲",
                NameEn = "Sakura Petal Lace",
                DescZh = "柔和樱花粉桃磨砂玻璃搭配花瓣边框与轻盈樱花氛围。",
                DescTw = "柔和櫻花粉桃磨砂玻璃搭配花瓣邊框與輕盈櫻花氛圍。",
                DescEn = "Soft sakura frosted glass paired with petal lace trim and gentle blossom ambiance.",
                Author = "GlassDesk Official",
                Version = "1.0.0",
                MinAppVersion = "1.7.0",
                SizeBytes = 2560,
                PreviewAccentHex = "#F4A8C8",
                AnimationLoad = "medium",
                Changes = new List<string> { "color", "material", "border", "decor", "animation" },
                ColorPreset = "sakura_pink",
                CustomHex = "#F4A8C8",
                GlassMaterial = "frosted",
                CustomOpacity = 34,
                BorderMode = "lace",
                BorderLaceStyle = "petal",
                BorderCustomHex = "#FFEAF2",
                FeatherBlend = 12,
                FollowSystemTheme = false,
                FestivalMode = "sakura",
                StarryPhaseOverride = "auto",
                DecorScalePercent = 60
            });

            list.Add(new ThemePackManifest
            {
                Id = "cyber_obsidian_edge",
                NameZh = "曜石霓虹赛博",
                NameTw = "曜石霓虹賽博",
                NameEn = "Cyber Obsidian Edge",
                DescZh = "深邃曜石烟黑玻璃叠加赛博切线描边，深色壁纸下图标对比度极佳。",
                DescTw = "深邃曜石煙黑玻璃疊加賽博切線描邊，深色桌布下圖示對比度極佳。",
                DescEn = "Deep obsidian glass with cyber edge linework for high contrast on dark desktops.",
                Author = "GlassDesk Official",
                Version = "1.0.0",
                MinAppVersion = "1.7.0",
                SizeBytes = 2048,
                PreviewAccentHex = "#7E66FF",
                AnimationLoad = "low",
                Changes = new List<string> { "color", "material", "border" },
                ColorPreset = "obsidian_dark",
                CustomHex = "#282A36",
                GlassMaterial = "liquid",
                CustomOpacity = 46,
                BorderMode = "lace",
                BorderLaceStyle = "cyber",
                BorderCustomHex = "#7CE8FF",
                FeatherBlend = 8,
                FollowSystemTheme = false,
                FestivalMode = "",
                StarryPhaseOverride = "auto",
                DecorScalePercent = 60
            });

            list.Add(new ThemePackManifest
            {
                Id = "cream_cloud_minimal",
                NameZh = "奶油云朵极简",
                NameTw = "奶油雲朵極簡",
                NameEn = "Cream Cloud Minimal",
                DescZh = "温暖奶油米白与祥云花边，零常驻粒子，适合轻办公低功耗使用。",
                DescTw = "溫暖奶油米白與祥雲花邊，零常駐粒子，適合輕辦公低功耗使用。",
                DescEn = "Warm cream frosted finish with cloud lace trim and zero ambient particle overhead.",
                Author = "GlassDesk Official",
                Version = "1.0.0",
                MinAppVersion = "1.7.0",
                SizeBytes = 2048,
                PreviewAccentHex = "#E6CE9E",
                AnimationLoad = "low",
                Changes = new List<string> { "color", "material", "border" },
                ColorPreset = "cream_white",
                CustomHex = "#F5EEDB",
                GlassMaterial = "frosted",
                CustomOpacity = 38,
                BorderMode = "lace",
                BorderLaceStyle = "cloud",
                BorderCustomHex = "#FFF7E6",
                FeatherBlend = 10,
                FollowSystemTheme = false,
                FestivalMode = "",
                StarryPhaseOverride = "auto",
                DecorScalePercent = 60
            });

            list.Add(new ThemePackManifest
            {
                Id = "mint_forest_feather",
                NameZh = "薄荷森屿羽化",
                NameTw = "薄荷森嶼羽化",
                NameEn = "Mint Forest Feather",
                DescZh = "薄荷抹茶半透无边羽化玻璃，柔和融于自然风景与护眼壁纸。",
                DescTw = "薄荷抹茶半透無邊羽化玻璃，柔和融於自然風景與護眼桌布。",
                DescEn = "Mint-tea feathered glass that blends smoothly into nature wallpapers.",
                Author = "GlassDesk Official",
                Version = "1.0.0",
                MinAppVersion = "1.7.0",
                SizeBytes = 2048,
                PreviewAccentHex = "#62C9A4",
                AnimationLoad = "low",
                Changes = new List<string> { "color", "material", "border" },
                ColorPreset = "mint_green",
                CustomHex = "#92DFC4",
                GlassMaterial = "frosted",
                CustomOpacity = 30,
                BorderMode = "feather",
                BorderLaceStyle = "vine",
                BorderCustomHex = "#FFFFFF",
                FeatherBlend = 45,
                FollowSystemTheme = false,
                FestivalMode = "",
                StarryPhaseOverride = "auto",
                DecorScalePercent = 60
            });

            return list;
        }

        /// <summary>
        /// Fetches official catalog from GitHub (with mirror fallback), caches in StorePreviewCacheDir,
        /// and falls back cleanly to local cached catalog or built-in official catalog when offline.
        /// </summary>
        public static void FetchCatalogAsync(bool useMirrorFallback, Action<List<ThemePackManifest>, bool, string> onCompleted)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                EnsureTls();
                List<string> urls = new List<string>();
                urls.Add(OfficialCatalogUrl);
                if (useMirrorFallback)
                {
                    for (int i = 0; i < MirrorPrefixes.Length; i++)
                    {
                        urls.Add(MirrorPrefixes[i] + OfficialCatalogUrl);
                    }
                }

                byte[] fetched = null;
                for (int i = 0; i < urls.Count; i++)
                {
                    if (!ThemePackSecurityValidator.IsAllowedOriginUrl(urls[i])) continue;
                    fetched = TryHttpGetBytes(urls[i], 7000, null, null);
                    if (fetched != null && fetched.Length > 10)
                    {
                        ThemeCatalogDto dto = DeserializeCatalogBytes(fetched);
                        if (dto != null && dto.Packs != null && dto.Packs.Count > 0)
                        {
                            List<ThemePackManifest> valid = MergeMissingBuiltInOfficialPacks(FilterValidPacks(dto.Packs));
                            if (valid.Count > 0)
                            {
                                try
                                {
                                    string cachePath = Path.Combine(AppDataStore.StorePreviewCacheDir, "catalog.cache.json");
                                    File.WriteAllBytes(cachePath, fetched);
                                }
                                catch (Exception _swEx) { AppLog.Swallow(_swEx, "ThemeStoreManager"); }
                                if (onCompleted != null) onCompleted(valid, true, "");
                                return;
                            }
                        }
                    }
                }

                // Offline fallback 1: previously cached catalog in StorePreviewCacheDir
                try
                {
                    string cachePath = Path.Combine(AppDataStore.StorePreviewCacheDir, "catalog.cache.json");
                    if (File.Exists(cachePath))
                    {
                        ThemeCatalogDto cached = DeserializeCatalogBytes(File.ReadAllBytes(cachePath));
                        if (cached != null && cached.Packs != null)
                        {
                            List<ThemePackManifest> validCached = MergeMissingBuiltInOfficialPacks(FilterValidPacks(cached.Packs));
                            if (validCached.Count > 0)
                            {
                                if (onCompleted != null) onCompleted(validCached, false, L.T("store_offline_cached_hint"));
                                return;
                            }
                        }
                    }
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "ThemeStoreManager"); }

                // Offline fallback 2: embedded curated official pack catalog
                if (onCompleted != null) onCompleted(GetFallbackOfficialCatalog(), false, L.T("store_offline_builtin_hint"));
            });
        }

        private static List<ThemePackManifest> MergeMissingBuiltInOfficialPacks(List<ThemePackManifest> fetched)
        {
            List<ThemePackManifest> result = (fetched != null) ? new List<ThemePackManifest>(fetched) : new List<ThemePackManifest>();
            HashSet<string> existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < result.Count; i++)
            {
                if (result[i] != null && !string.IsNullOrEmpty(result[i].Id)) existing.Add(result[i].Id);
            }
            List<ThemePackManifest> builtIns = GetFallbackOfficialCatalog();
            int insertIdx = 0;
            for (int i = 0; i < builtIns.Count; i++)
            {
                ThemePackManifest bi = builtIns[i];
                if (bi == null || string.IsNullOrEmpty(bi.Id)) continue;
                if (!existing.Contains(bi.Id))
                {
                    result.Insert(insertIdx++, bi);
                    existing.Add(bi.Id);
                }
            }
            return result;
        }

        private static List<ThemePackManifest> FilterValidPacks(List<ThemePackManifest> raw)
        {
            List<ThemePackManifest> valid = new List<ThemePackManifest>();
            if (raw == null) return valid;
            for (int i = 0; i < raw.Count; i++)
            {
                string err;
                if (ThemePackSecurityValidator.ValidateManifestFields(raw[i], out err))
                {
                    valid.Add(raw[i]);
                }
            }
            return valid;
        }

        private static byte[] TryHttpGetBytes(string url, int timeoutMs, Func<bool> isCancelled, Action<int> onProgress)
        {
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "GET";
                req.UserAgent = AppInfo.UserAgent;
                req.Timeout = timeoutMs;
                req.ReadWriteTimeout = timeoutMs;
                req.AllowAutoRedirect = true;
                req.MaximumAutomaticRedirections = 4;

                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    if (resp.StatusCode != HttpStatusCode.OK) return null;
                    long total = resp.ContentLength;
                    using (Stream rs = resp.GetResponseStream())
                    using (MemoryStream ms = new MemoryStream())
                    {
                        byte[] buf = new byte[32768];
                        int n;
                        long readTotal = 0;
                        while ((n = rs.Read(buf, 0, buf.Length)) > 0)
                        {
                            if (isCancelled != null && isCancelled()) return null;
                            readTotal += n;
                            if (readTotal > ThemePackSecurityValidator.MaxTotalUncompressedBytes) return null;
                            ms.Write(buf, 0, n);
                            if (onProgress != null && total > 0)
                            {
                                onProgress(Math.Min(95, (int)(90.0 * readTotal / total)));
                            }
                        }
                        return ms.ToArray();
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Downloads and verifies an official theme pack into AppDataStore.ThemesDir\<id>\.
        /// Strictly separated from Apply: never modifies the currently active theme!
        /// On cancel, offline failure, or integrity failure, cleans up temp files and keeps active theme untouched.
        /// </summary>
        public static void DownloadPackAsync(
            ThemePackManifest pack,
            bool useMirrorFallback,
            Func<bool> isCancelled,
            Action<int> onProgress,
            Action<bool, string> onCompleted)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err;
                if (!ThemePackSecurityValidator.ValidateManifestFields(pack, out err))
                {
                    if (onCompleted != null) onCompleted(false, err);
                    return;
                }
                if (!ThemePackSecurityValidator.IsVersionCompatible(pack.MinAppVersion, AppInfo.Version))
                {
                    if (onCompleted != null) onCompleted(false, L.F("store_err_incompatible", pack.MinAppVersion, AppInfo.Version));
                    return;
                }

                string targetDir = GetPackDir(pack.Id);
                if (string.IsNullOrEmpty(targetDir))
                {
                    if (onCompleted != null) onCompleted(false, L.T("store_err_pack_id_invalid"));
                    return;
                }

                if (isCancelled != null && isCancelled())
                {
                    if (onCompleted != null) onCompleted(false, L.T("store_err_cancelled"));
                    return;
                }

                // Case A: Official zip archive hosted on GitHub Releases / raw repo
                if (!string.IsNullOrWhiteSpace(pack.DownloadUrl))
                {
                    EnsureTls();
                    List<string> urls = new List<string>();
                    urls.Add(pack.DownloadUrl.Trim());
                    if (useMirrorFallback)
                    {
                        for (int i = 0; i < MirrorPrefixes.Length; i++)
                        {
                            urls.Add(MirrorPrefixes[i] + pack.DownloadUrl.Trim());
                        }
                    }

                    string tempZip = Path.Combine(AppDataStore.StorePreviewCacheDir, pack.Id + "_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".part");
                    try
                    {
                        byte[] data = null;
                        for (int i = 0; i < urls.Count; i++)
                        {
                            if (!ThemePackSecurityValidator.IsAllowedOriginUrl(urls[i])) continue;
                            if (isCancelled != null && isCancelled())
                            {
                                if (onCompleted != null) onCompleted(false, L.T("store_err_cancelled"));
                                return;
                            }
                            data = TryHttpGetBytes(urls[i], 15000, isCancelled, onProgress);
                            if (data != null && data.Length > 0) break;
                        }
                        if (isCancelled != null && isCancelled())
                        {
                            if (onCompleted != null) onCompleted(false, L.T("store_err_cancelled"));
                            return;
                        }
                        if (data == null || data.Length == 0)
                        {
                            if (onCompleted != null) onCompleted(false, L.T("store_err_network"));
                            return;
                        }
                        File.WriteAllBytes(tempZip, data);
                        ThemePackManifest verified;
                        string vErr;
                        if (!ThemePackSecurityValidator.ValidateAndExtractZipSafely(tempZip, targetDir, pack.Sha256, out verified, out vErr))
                        {
                            if (onCompleted != null) onCompleted(false, vErr);
                            return;
                        }
                        if (onProgress != null) onProgress(100);
                        if (onCompleted != null) onCompleted(true, "");
                    }
                    finally
                    {
                        try { if (File.Exists(tempZip)) File.Delete(tempZip); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "ThemeStoreManager"); }
                    }
                    return;
                }

                // Case B: Declarative parameter-only official theme pack (zero binary bloat, atomic manifest write!)
                string stageDir = targetDir + ".staging_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                try
                {
                    if (onProgress != null) onProgress(35);
                    if (isCancelled != null && isCancelled())
                    {
                        if (onCompleted != null) onCompleted(false, L.T("store_err_cancelled"));
                        return;
                    }
                    Directory.CreateDirectory(stageDir);
                    string json = SerializeManifest(pack);
                    File.WriteAllText(Path.Combine(stageDir, "manifest.json"), json, Utf8NoBom);
                    if (onProgress != null) onProgress(80);
                    if (isCancelled != null && isCancelled())
                    {
                        if (onCompleted != null) onCompleted(false, L.T("store_err_cancelled"));
                        return;
                    }

                    string bakDir = targetDir + ".bak_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                    bool hadOld = Directory.Exists(targetDir);
                    if (hadOld) Directory.Move(targetDir, bakDir);
                    try
                    {
                        Directory.Move(stageDir, targetDir);
                        if (hadOld && Directory.Exists(bakDir))
                        {
                            try { Directory.Delete(bakDir, true); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "ThemeStoreManager"); }
                        }
                    }
                    catch (Exception swapEx)
                    {
                        if (hadOld && Directory.Exists(bakDir) && !Directory.Exists(targetDir))
                        {
                            try { Directory.Move(bakDir, targetDir); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "ThemeStoreManager"); }
                        }
                        if (onCompleted != null) onCompleted(false, swapEx.Message);
                        return;
                    }

                    if (onProgress != null) onProgress(100);
                    if (onCompleted != null) onCompleted(true, "");
                }
                catch (Exception ex)
                {
                    if (onCompleted != null) onCompleted(false, ex.Message);
                }
                finally
                {
                    if (Directory.Exists(stageDir))
                    {
                        try { Directory.Delete(stageDir, true); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "ThemeStoreManager"); }
                    }
                }
            });
        }

        public static ThemeSettings BuildThemeSettingsFromPack(ThemePackManifest pack, ThemeSettings baseTheme)
        {
            ThemeSettings t = (baseTheme != null) ? baseTheme.Clone() : ThemeSettings.CreateDefault();
            if (pack == null) return t;

            t.ActiveStorePackId = pack.Id ?? "";
            t.FollowSystemTheme = pack.FollowSystemTheme;
            if (!string.IsNullOrWhiteSpace(pack.ColorPreset)) t.ColorPreset = pack.ColorPreset;
            if (!string.IsNullOrWhiteSpace(pack.CustomHex)) t.CustomHex = pack.CustomHex;
            if (!string.IsNullOrWhiteSpace(pack.GlassMaterial)) t.GlassMaterial = pack.GlassMaterial;
            if (pack.CustomOpacity >= 0 && pack.CustomOpacity <= 100)
            {
                t.FrostLevel = "custom";
                t.CustomOpacity = pack.CustomOpacity;
            }
            if (!string.IsNullOrWhiteSpace(pack.BorderMode)) t.BorderMode = pack.BorderMode;
            if (!string.IsNullOrWhiteSpace(pack.BorderLaceStyle)) t.BorderLaceStyle = pack.BorderLaceStyle;
            if (!string.IsNullOrWhiteSpace(pack.BorderCustomHex)) t.BorderCustomHex = pack.BorderCustomHex;
            if (pack.FeatherBlend >= 0 && pack.FeatherBlend <= 100) t.FeatherBlend = pack.FeatherBlend;
            return t;
        }

        public static FestivalSettings BuildFestivalSettingsFromPack(ThemePackManifest pack, FestivalSettings baseFest)
        {
            FestivalSettings f = (baseFest != null) ? baseFest.Clone() : FestivalSettings.CreateDefault();
            if (pack == null) return f;

            if (!string.IsNullOrWhiteSpace(pack.FestivalMode))
            {
                f.Enabled = true;
                f.Mode = pack.FestivalMode;
                if (!string.IsNullOrWhiteSpace(pack.StarryPhaseOverride))
                {
                    f.StarryPhaseOverride = StarryThemeRenderer.NormalizePhaseOverride(pack.StarryPhaseOverride);
                }
                if (pack.DecorScalePercent >= 60 && pack.DecorScalePercent <= 150)
                {
                    f.DecorScalePercent = FestivalEngine.NormalizeDecorScalePercent(pack.DecorScalePercent);
                }
            }
            else
            {
                f.Enabled = false;
            }
            return f;
        }

        /// <summary>
        /// Lists every widget/scope currently using the specified downloaded store theme pack.
        /// </summary>
        public static List<string> FindAffectedWidgetsForPack(GlassDeskConfig cfg, string packId)
        {
            List<string> affected = new List<string>();
            if (cfg == null || string.IsNullOrWhiteSpace(packId)) return affected;

            bool globalUses = (cfg.GlobalTheme != null) &&
                string.Equals(cfg.GlobalTheme.ActiveStorePackId ?? "", packId, StringComparison.OrdinalIgnoreCase);
            if (globalUses)
            {
                affected.Add(L.T("set_app_target_global"));
            }

            if (cfg.Docks != null)
            {
                for (int i = 0; i < cfg.Docks.Count; i++)
                {
                    DockSettings d = cfg.Docks[i];
                    if (d == null) continue;
                    bool dockUses = d.UseCustomStyle
                        ? (d.LocalTheme != null && string.Equals(d.LocalTheme.ActiveStorePackId ?? "", packId, StringComparison.OrdinalIgnoreCase))
                        : globalUses;
                    if (dockUses)
                    {
                        affected.Add(string.IsNullOrEmpty(d.Name) ? L.F("set_dock_fallback_name", i + 1) : d.Name);
                    }
                }
            }

            bool boxUses = (cfg.GlobalTheme != null && cfg.GlobalTheme.SyncAll)
                ? globalUses
                : (cfg.FileBox != null && cfg.FileBox.LocalTheme != null &&
                   string.Equals(cfg.FileBox.LocalTheme.ActiveStorePackId ?? "", packId, StringComparison.OrdinalIgnoreCase));
            if (boxUses)
            {
                affected.Add(L.T("set_grp_box_title"));
            }

            return affected;
        }

        /// <summary>
        /// Safely deletes a downloaded theme pack.
        /// Per PRD §05: switches every affected widget back to Default FIRST, confirms the switch succeeds,
        /// and ONLY THEN deletes the pack directory from disk!
        /// </summary>
        public static bool SwitchAffectedWidgetsToDefaultAndDelete(
            GlassDeskConfig cfg,
            string packId,
            string themesRootDir,
            Action onSwitchCommitted,
            out string error)
        {
            error = "";
            if (!ThemePackSecurityValidator.IsValidPackId(packId))
            {
                error = L.T("store_err_pack_id_invalid");
                return false;
            }

            // Step 1: Switch all affected widgets back to default theme cleanly FIRST
            try
            {
                if (cfg != null)
                {
                    ThemeSettings def = ThemeSettings.CreateDefault();
                    bool globalWas = (cfg.GlobalTheme != null) &&
                        string.Equals(cfg.GlobalTheme.ActiveStorePackId ?? "", packId, StringComparison.OrdinalIgnoreCase);

                    if (globalWas)
                    {
                        bool keepSyncAll = cfg.GlobalTheme.SyncAll;
                        bool keepSyncTb = cfg.GlobalTheme.SyncTaskbar;
                        cfg.GlobalTheme = def.Clone();
                        cfg.GlobalTheme.SyncAll = keepSyncAll;
                        cfg.GlobalTheme.SyncTaskbar = keepSyncTb;
                        if (cfg.Festival != null) cfg.Festival.Enabled = false;
                    }

                    if (cfg.Docks != null)
                    {
                        for (int i = 0; i < cfg.Docks.Count; i++)
                        {
                            DockSettings d = cfg.Docks[i];
                            if (d == null) continue;
                            bool customUses = d.UseCustomStyle && d.LocalTheme != null &&
                                string.Equals(d.LocalTheme.ActiveStorePackId ?? "", packId, StringComparison.OrdinalIgnoreCase);
                            if (customUses || (!d.UseCustomStyle && globalWas))
                            {
                                d.LocalTheme = def.Clone();
                            }
                        }
                    }

                    if (cfg.FileBox != null)
                    {
                        bool boxCustomUses = (cfg.GlobalTheme == null || !cfg.GlobalTheme.SyncAll) &&
                            cfg.FileBox.LocalTheme != null &&
                            string.Equals(cfg.FileBox.LocalTheme.ActiveStorePackId ?? "", packId, StringComparison.OrdinalIgnoreCase);
                        if (boxCustomUses || ((cfg.GlobalTheme == null || cfg.GlobalTheme.SyncAll) && globalWas))
                        {
                            cfg.FileBox.LocalTheme = def.Clone();
                        }
                    }
                }

                if (onSwitchCommitted != null)
                {
                    onSwitchCommitted();
                }
            }
            catch (Exception ex)
            {
                // Switch failed -> DO NOT delete the theme pack!
                error = ex.Message;
                return false;
            }

            // Step 2: Switch succeeded -> now remove pack directory safely
            try
            {
                string root = string.IsNullOrWhiteSpace(themesRootDir) ? AppDataStore.ThemesDir : themesRootDir;
                string packDir = Path.Combine(root, packId);
                string rootNorm = DataSafetyManager.NormalizeDirWithSlash(root);
                string fullPack = Path.GetFullPath(packDir);
                if (!fullPack.StartsWith(rootNorm, StringComparison.OrdinalIgnoreCase))
                {
                    error = L.T("store_err_path_escape");
                    return false;
                }
                if (Directory.Exists(fullPack))
                {
                    Directory.Delete(fullPack, true);
                }
                return !Directory.Exists(fullPack);
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static bool ConfirmAndDeletePackInteractive(Window owner, GlassDeskHost host, ThemePackManifest pack, out string statusMsg)
        {
            statusMsg = "";
            if (pack == null || host == null || host.Config == null) return false;

            List<string> affected = FindAffectedWidgetsForPack(host.Config, pack.Id);
            string msg = (affected.Count > 0)
                ? L.F("store_del_in_use_msg", pack.GetLocalizedName(), string.Join("、", affected.ToArray()))
                : L.F("store_del_confirm_msg", pack.GetLocalizedName());

            MessageBoxResult res = (owner != null)
                ? MessageBox.Show(owner, msg, L.T("store_del_confirm_title"), MessageBoxButton.YesNo,
                    affected.Count > 0 ? MessageBoxImage.Warning : MessageBoxImage.Question)
                : MessageBox.Show(msg, L.T("store_del_confirm_title"), MessageBoxButton.YesNo,
                    affected.Count > 0 ? MessageBoxImage.Warning : MessageBoxImage.Question);

            if (res != MessageBoxResult.Yes) return false;

            string err;
            bool ok = SwitchAffectedWidgetsToDefaultAndDelete(
                host.Config,
                pack.Id,
                AppDataStore.ThemesDir,
                delegate
                {
                    FestivalEngine.ActiveSettings = host.Config.Festival;
                    AppDataStore.Save(host.Config);
                    host.RefreshAllWidgetsFromConfig();
                },
                out err);

            statusMsg = ok ? L.F("store_del_done_msg", pack.GetLocalizedName()) : err;
            return ok;
        }
    }

    #endregion

    #region Theme Pack Detail & Light/Dark Preview Dialog (PRD §05)

    public class ThemePackDetailDialog : Window
    {
        private static readonly MediaFontFamily UiFont = new MediaFontFamily("Microsoft YaHei UI");
        private static readonly MediaBrush BgWin = FreezeBrush(255, 247, 247, 252);
        private static readonly MediaBrush BgCard = FreezeBrush(255, 255, 255, 255);
        private static readonly MediaBrush BorderSoft = FreezeBrush(255, 224, 222, 238);
        private static readonly MediaBrush Accent = FreezeBrush(255, 118, 80, 216);
        private static readonly MediaBrush AccentSoft = FreezeBrush(255, 240, 234, 255);
        private static readonly MediaBrush TextMain = FreezeBrush(255, 34, 26, 58);
        private static readonly MediaBrush TextSub = FreezeBrush(255, 102, 96, 128);
        private static readonly MediaBrush OkBg = FreezeBrush(255, 236, 250, 242);
        private static readonly MediaBrush OkFg = FreezeBrush(255, 26, 128, 74);
        private static readonly MediaBrush ErrBg = FreezeBrush(255, 254, 240, 242);
        private static readonly MediaBrush ErrFg = FreezeBrush(255, 188, 42, 62);

        private readonly GlassDeskHost _host;
        private readonly ThemePackManifest _pack;
        private readonly Action<ThemePackManifest> _onPreviewInSettings;
        private readonly Action<ThemePackManifest> _onApplyPack;
        private readonly Action _onStoreChanged;

        private bool _darkWall = true;
        private bool _useMyLayout = false;
        private bool _isDownloading = false;
        private volatile bool _cancelFlag = false;

        private Border _previewStage;
        private ProgressBar _progBar;
        private TextBlock _statusText;
        private Button _downloadBtn;
        private Button _applyBtn;
        private Button _deleteBtn;
        private Button _previewBtn;
        private Button _lightWallBtn;
        private Button _darkWallBtn;

        public ThemePackDetailDialog(
            GlassDeskHost host,
            ThemePackManifest pack,
            Action<ThemePackManifest> onPreviewInSettings,
            Action<ThemePackManifest> onApplyPack,
            Action onStoreChanged)
        {
            _host = host;
            _pack = pack;
            _onPreviewInSettings = onPreviewInSettings;
            _onApplyPack = onApplyPack;
            _onStoreChanged = onStoreChanged;

            Title = pack != null ? pack.GetLocalizedName() : L.T("set_grp_theme_store");
            Width = 580;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.NoResize;
            Background = BgWin;

            BuildUI();
            RefreshPreviewStage();
            RefreshActionButtons();

            Closing += delegate
            {
                _cancelFlag = true;
                // Release preview visuals cleanly upon closing dialog
                if (_previewStage != null) _previewStage.Child = null;
            };
        }

        private static MediaBrush FreezeBrush(byte a, byte r, byte g, byte b)
        {
            SolidColorBrush br = new SolidColorBrush(MediaColor.FromArgb(a, r, g, b));
            br.Freeze();
            return br;
        }

        private void BuildUI()
        {
            StackPanel root = new StackPanel { Margin = new Thickness(20, 18, 20, 18) };

            // Header row: Name + Version + Compatibility badge
            Grid head = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel titleSp = new StackPanel();
            titleSp.Children.Add(new TextBlock
            {
                Text = _pack.GetLocalizedName(),
                FontSize = 16.5, FontWeight = FontWeights.Bold, FontFamily = UiFont, Foreground = TextMain
            });
            titleSp.Children.Add(new TextBlock
            {
                Text = _pack.GetLocalizedDesc(),
                FontSize = 11.8, FontFamily = UiFont, Foreground = TextSub,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 12, 0)
            });
            Grid.SetColumn(titleSp, 0);
            head.Children.Add(titleSp);

            bool compat = ThemePackSecurityValidator.IsVersionCompatible(_pack.MinAppVersion, AppInfo.Version);
            Border compatBadge = new Border
            {
                Background = compat ? OkBg : ErrBg,
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 5, 10, 5),
                VerticalAlignment = VerticalAlignment.Top
            };
            compatBadge.Child = new TextBlock
            {
                Text = compat
                    ? L.F("store_compat_ok", _pack.MinAppVersion ?? "1.7.0")
                    : L.F("store_compat_fail", _pack.MinAppVersion ?? "?"),
                FontSize = 10.8, FontWeight = FontWeights.SemiBold, FontFamily = UiFont,
                Foreground = compat ? OkFg : ErrFg
            };
            Grid.SetColumn(compatBadge, 1);
            head.Children.Add(compatBadge);
            root.Children.Add(head);

            // Preview card with Light / Dark wallpaper toggle + "Use My Layout" checkbox
            Border prevCard = new Border
            {
                Background = BgCard, BorderBrush = BorderSoft, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11), Padding = new Thickness(13, 11, 13, 12),
                Margin = new Thickness(0, 0, 0, 12)
            };
            StackPanel prevSp = new StackPanel();

            Grid prevBar = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            prevBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            prevBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            CheckBox myLayCb = new CheckBox
            {
                IsChecked = _useMyLayout,
                Content = new TextBlock { Text = L.T("set_theme_my_layout_chk"), FontSize = 11.4, FontFamily = UiFont, Foreground = TextMain },
                VerticalAlignment = VerticalAlignment.Center
            };
            myLayCb.Checked += delegate { _useMyLayout = true; RefreshPreviewStage(); };
            myLayCb.Unchecked += delegate { _useMyLayout = false; RefreshPreviewStage(); };
            Grid.SetColumn(myLayCb, 0);
            prevBar.Children.Add(myLayCb);

            StackPanel wallBtns = new StackPanel { Orientation = Orientation.Horizontal };
            _lightWallBtn = CreateBtn(L.T("set_wall_light"), false);
            _lightWallBtn.Padding = new Thickness(9, 3.5, 9, 3.5);
            _lightWallBtn.Margin = new Thickness(0, 0, 6, 0);
            _lightWallBtn.Click += delegate { _darkWall = false; RefreshPreviewStage(); };
            _darkWallBtn = CreateBtn(L.T("set_wall_dark"), true);
            _darkWallBtn.Padding = new Thickness(9, 3.5, 9, 3.5);
            _darkWallBtn.Click += delegate { _darkWall = true; RefreshPreviewStage(); };
            wallBtns.Children.Add(_lightWallBtn);
            wallBtns.Children.Add(_darkWallBtn);
            Grid.SetColumn(wallBtns, 1);
            prevBar.Children.Add(wallBtns);
            prevSp.Children.Add(prevBar);

            _previewStage = new Border
            {
                Height = 96,
                CornerRadius = new CornerRadius(10),
                BorderBrush = BorderSoft,
                BorderThickness = new Thickness(1),
                ClipToBounds = true
            };
            prevSp.Children.Add(_previewStage);

            prevSp.Children.Add(new TextBlock
            {
                Text = L.T("store_local_preview_note"),
                FontSize = 10.4, FontFamily = UiFont, Foreground = TextSub, Margin = new Thickness(0, 6, 0, 0)
            });
            prevCard.Child = prevSp;
            root.Children.Add(prevCard);

            // Metadata & Scope Card
            Border metaCard = new Border
            {
                Background = BgCard, BorderBrush = BorderSoft, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11), Padding = new Thickness(13, 10, 13, 10),
                Margin = new Thickness(0, 0, 0, 12)
            };
            StackPanel metaSp = new StackPanel();
            string loadKey = string.IsNullOrEmpty(_pack.AnimationLoad) ? "low" : _pack.AnimationLoad.ToLowerInvariant();
            string loadLblKey = (loadKey == "high") ? "set_theme_load_high" : ((loadKey == "medium" || loadKey == "med") ? "set_theme_load_med" : "set_theme_load_low");
            metaSp.Children.Add(new TextBlock
            {
                Text = L.F("store_detail_meta_line",
                    _pack.Version ?? "1.0.0",
                    SetupInstallerEngine.FormatBytes(Math.Max(1024, _pack.SizeBytes)),
                    L.T(loadLblKey),
                    _pack.Author ?? "GlassDesk Official"),
                FontSize = 11.4, FontFamily = UiFont, Foreground = TextMain
            });

            // Explicit scope chips (what the theme modifies: color / material / border / decor / animation / audio)
            WrapPanel scopeWrap = new WrapPanel { Margin = new Thickness(0, 7, 0, 0) };
            scopeWrap.Children.Add(new TextBlock
            {
                Text = L.T("store_detail_changes_lbl"),
                FontSize = 11.0, FontFamily = UiFont, Foreground = TextSub,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 3)
            });
            List<string> changes = (_pack.Changes != null && _pack.Changes.Count > 0) ? _pack.Changes : new List<string> { "color", "material" };
            for (int i = 0; i < changes.Count; i++)
            {
                Border chip = new Border
                {
                    Background = AccentSoft, CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(7, 2, 7, 2), Margin = new Thickness(0, 0, 5, 3)
                };
                chip.Child = new TextBlock
                {
                    Text = L.T("store_scope_" + changes[i].ToLowerInvariant()),
                    FontSize = 10.6, FontFamily = UiFont, Foreground = Accent
                };
                scopeWrap.Children.Add(chip);
            }
            metaSp.Children.Add(scopeWrap);
            metaCard.Child = metaSp;
            root.Children.Add(metaCard);

            // Progress & status feedback
            _progBar = new ProgressBar
            {
                Height = 6, Minimum = 0, Maximum = 100, Value = 0,
                Foreground = Accent, Background = BorderSoft,
                Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 6)
            };
            root.Children.Add(_progBar);

            _statusText = new TextBlock
            {
                FontSize = 11.2, FontFamily = UiFont, Foreground = TextSub,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10),
                Visibility = Visibility.Collapsed
            };
            root.Children.Add(_statusText);

            // Action Buttons Row (Download & Apply strictly separated!)
            Grid footer = new Grid();
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _deleteBtn = CreateBtn(L.T("store_btn_delete"), false);
            _deleteBtn.Foreground = ErrFg;
            _deleteBtn.Click += delegate
            {
                string msg;
                if (ThemeStoreManager.ConfirmAndDeletePackInteractive(this, _host, _pack, out msg))
                {
                    ShowStatus(msg, false);
                    RefreshActionButtons();
                    if (_onStoreChanged != null) _onStoreChanged();
                }
                else if (!string.IsNullOrEmpty(msg))
                {
                    ShowStatus(msg, true);
                }
            };
            Grid.SetColumn(_deleteBtn, 0);
            footer.Children.Add(_deleteBtn);

            StackPanel rightBtns = new StackPanel { Orientation = Orientation.Horizontal };
            _previewBtn = CreateBtn(L.T("store_btn_preview_layout"), false);
            _previewBtn.Margin = new Thickness(0, 0, 8, 0);
            _previewBtn.Click += delegate
            {
                if (_onPreviewInSettings != null) _onPreviewInSettings(_pack);
                Close();
            };
            rightBtns.Children.Add(_previewBtn);

            _downloadBtn = CreateBtn(L.T("store_btn_download"), false);
            _downloadBtn.Margin = new Thickness(0, 0, 8, 0);
            _downloadBtn.Click += delegate
            {
                if (_isDownloading)
                {
                    _cancelFlag = true;
                    ShowStatus(L.T("store_status_cancelling"), false);
                    return;
                }
                StartDownload();
            };
            rightBtns.Children.Add(_downloadBtn);

            _applyBtn = CreateBtn(L.T("store_btn_apply"), true);
            _applyBtn.Click += delegate
            {
                if (_onApplyPack != null) _onApplyPack(_pack);
                Close();
            };
            rightBtns.Children.Add(_applyBtn);

            Grid.SetColumn(rightBtns, 2);
            footer.Children.Add(rightBtns);
            root.Children.Add(footer);

            Content = root;
        }

        private void RefreshPreviewStage()
        {
            if (_previewStage == null) return;
            _lightWallBtn.Background = !_darkWall ? Accent : BgCard;
            _lightWallBtn.Foreground = !_darkWall ? MediaBrushes.White : TextMain;
            _darkWallBtn.Background = _darkWall ? Accent : BgCard;
            _darkWallBtn.Foreground = _darkWall ? MediaBrushes.White : TextMain;

            _previewStage.Background = _darkWall
                ? new LinearGradientBrush(MediaColor.FromRgb(20, 26, 48), MediaColor.FromRgb(50, 34, 78), 22)
                : new LinearGradientBrush(MediaColor.FromRgb(214, 232, 250), MediaColor.FromRgb(242, 224, 244), 22);

            ThemeSettings t = ThemeStoreManager.BuildThemeSettingsFromPack(_pack, ThemeSettings.CreateDefault());
            FestivalSettings f = ThemeStoreManager.BuildFestivalSettingsFromPack(_pack, FestivalSettings.CreateDefault());
            ResolvedGlassStyle style = ThemeEngine.Resolve(t, true, f);

            bool isStarry = StarryThemeRenderer.IsStarryKey(f.Enabled ? f.Mode : "");
            bool starryDay = isStarry && StarryThemeRenderer.ResolveIsDay(f, DateTime.Now);
            int op = ThemeEngine.GetEffectiveOpacityPercent(t);

            Grid stage = new Grid { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Border dock = new Border
            {
                Width = 368,
                Height = 52,
                CornerRadius = new CornerRadius(starryDay ? 0 : 14),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            if (starryDay)
            {
                dock.Clip = StarryThemeRenderer.CreateAstrolabeFrameGeometry(0, 0, 368, 52, 9.0);
            }
            if (ThemeEngine.IsLiquidMaterial(t))
            {
                dock.BorderThickness = new Thickness(0);
                dock.Background = ThemeEngine.BuildLiquidGlassBrush(368, 52, 14, style.R, style.G, style.B, op, t.BorderMode, t.FeatherBlend, t.BorderCustomHex, false);
            }
            else if (string.Equals(t.BorderMode, "feather", StringComparison.OrdinalIgnoreCase))
            {
                dock.BorderThickness = new Thickness(0);
                dock.Background = ThemeEngine.BuildFeatheredGlassBrush(368, 52, 14, style.R, style.G, style.B, op, t.FeatherBlend, false);
            }
            else
            {
                dock.BorderThickness = style.OuterBorderThickness;
                dock.BorderBrush = style.OuterBorderBrush;
                dock.Background = style.OuterBackground;
            }

            StackPanel iconsRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            bool usedReal = false;
            if (_useMyLayout && _host != null && _host.DockWin != null && _host.DockWin.DockCfg != null && _host.DockWin.DockCfg.Items != null)
            {
                List<DockItemConfig> items = _host.DockWin.DockCfg.Items;
                int count = Math.Min(6, items.Count);
                for (int i = 0; i < count; i++)
                {
                    BitmapSource bmp = _host.DockWin.GetCachedIconPublic(items[i].Path);
                    if (bmp == null) continue;
                    usedReal = true;
                    System.Windows.Controls.Image im = new System.Windows.Controls.Image
                    {
                        Width = 24, Height = 24, Source = bmp, Stretch = Stretch.Uniform,
                        Margin = new Thickness(6, 0, 6, 0)
                    };
                    RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality);
                    iconsRow.Children.Add(im);
                }
            }
            if (!usedReal)
            {
                MediaColor[] cols = new MediaColor[]
                {
                    MediaColor.FromRgb(78, 158, 255), MediaColor.FromRgb(255, 118, 146),
                    MediaColor.FromRgb(82, 212, 154), MediaColor.FromRgb(255, 190, 76),
                    MediaColor.FromRgb(166, 124, 255), MediaColor.FromRgb(72, 212, 226)
                };
                for (int i = 0; i < cols.Length; i++)
                {
                    iconsRow.Children.Add(new Border
                    {
                        Width = 24, Height = 24, CornerRadius = new CornerRadius(7),
                        Background = FreezeBrush(245, cols[i].R, cols[i].G, cols[i].B),
                        Margin = new Thickness(7, 0, 7, 0)
                    });
                }
            }
            dock.Child = iconsRow;
            stage.Children.Add(dock);

            if (ThemeEngine.IsLaceBorder(t) || isStarry)
            {
                System.Windows.Controls.Image ov = new System.Windows.Controls.Image
                {
                    Width = 368, Height = 52, IsHitTestVisible = false, Stretch = Stretch.Fill
                };
                if (isStarry)
                {
                    ov.Source = StarryThemeRenderer.BuildInnerStarryBorderDrawing(368, 52, 14, starryDay, false);
                }
                else
                {
                    MediaColor lc = ThemeEngine.ResolveLaceColor(t, style, true, f);
                    ov.Source = ThemeEngine.BuildLaceBorderDrawing(368, 52, 14, t.BorderLaceStyle, lc, style.IsDarkBackground, op);
                }
                stage.Children.Add(ov);
            }

            _previewStage.Child = stage;
        }

        private void RefreshActionButtons()
        {
            bool downloaded = ThemeStoreManager.IsPackDownloaded(_pack.Id);
            bool compat = ThemePackSecurityValidator.IsVersionCompatible(_pack.MinAppVersion, AppInfo.Version);

            _deleteBtn.Visibility = (downloaded && !_isDownloading) ? Visibility.Visible : Visibility.Collapsed;
            _previewBtn.IsEnabled = compat && !_isDownloading;
            _previewBtn.Opacity = _previewBtn.IsEnabled ? 1.0 : 0.48;

            if (_isDownloading)
            {
                _downloadBtn.Content = L.T("store_btn_cancel_dl");
                _downloadBtn.IsEnabled = true;
                _applyBtn.IsEnabled = false;
                _applyBtn.Opacity = 0.45;
                return;
            }

            if (downloaded)
            {
                _downloadBtn.Visibility = Visibility.Collapsed;
                _applyBtn.IsEnabled = compat;
                _applyBtn.Opacity = compat ? 1.0 : 0.45;
            }
            else
            {
                _downloadBtn.Visibility = Visibility.Visible;
                _downloadBtn.Content = L.T("store_btn_download");
                _downloadBtn.IsEnabled = compat;
                _downloadBtn.Opacity = compat ? 1.0 : 0.45;
                // Strictly separate Download vs Apply!
                _applyBtn.IsEnabled = false;
                _applyBtn.Opacity = 0.45;
            }
        }

        private void StartDownload()
        {
            _isDownloading = true;
            _cancelFlag = false;
            _progBar.Visibility = Visibility.Visible;
            _progBar.Value = 10;
            ShowStatus(L.T("store_status_downloading"), false);
            RefreshActionButtons();

            bool useMirror = (_host == null || _host.Config == null || _host.Config.Update == null) ? true : _host.Config.Update.UseMirrorFallback;
            ThemeStoreManager.DownloadPackAsync(
                _pack,
                useMirror,
                delegate { return _cancelFlag; },
                delegate(int pct)
                {
                    Dispatcher.BeginInvoke(new Action(delegate { _progBar.Value = pct; }));
                },
                delegate(bool ok, string err)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        _isDownloading = false;
                        _progBar.Visibility = Visibility.Collapsed;
                        if (ok)
                        {
                            ShowStatus(L.T("store_status_dl_done"), false);
                            if (_onStoreChanged != null) _onStoreChanged();
                        }
                        else
                        {
                            ShowStatus(L.F("store_status_dl_fail", err), true);
                        }
                        RefreshActionButtons();
                    }));
                });
        }

        private void ShowStatus(string msg, bool isError)
        {
            _statusText.Text = msg ?? "";
            _statusText.Foreground = isError ? ErrFg : OkFg;
            _statusText.Visibility = string.IsNullOrEmpty(msg) ? Visibility.Collapsed : Visibility.Visible;
        }

        private static Button CreateBtn(string text, bool primary)
        {
            return new Button
            {
                Content = text,
                FontSize = 11.8,
                FontFamily = UiFont,
                FontWeight = primary ? FontWeights.SemiBold : FontWeights.Normal,
                Padding = new Thickness(13, 6.5, 13, 6.5),
                Background = primary ? Accent : BgCard,
                Foreground = primary ? MediaBrushes.White : TextMain,
                BorderBrush = primary ? Accent : BorderSoft,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
        }
    }

    #endregion
}
