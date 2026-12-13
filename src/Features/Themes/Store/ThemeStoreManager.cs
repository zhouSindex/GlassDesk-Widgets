using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;

namespace GlassDesk
{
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
                DescZh = "单击让火莲穿过三重法阵，飞回传送带中央并点燃边框。长按火莲可重播。",
                DescTw = "點按讓火蓮穿過三重法陣，飛回傳送帶中央並點燃邊框。長按火蓮可重播。",
                DescEn = "Click to send the lotus through three seals and back to the center of the dock. Hold the lotus to replay.",
                Author = "GlassDesk Official",
                Version = "2.1.0",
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

        internal static string StreamArchive(Stream source, string path, long length, Func<bool> cancelled, Action<int> progress)
        {
            const long limit = ThemePackSecurityValidator.MaxTotalUncompressedBytes;
            if (length > limit) throw new InvalidDataException(L.T("store_err_zip_limit"));
            byte[] buffer = new byte[65536];
            long count = 0;
            using (var sha = System.Security.Cryptography.SHA256.Create())
            using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                while (true)
                {
                    if (cancelled != null && cancelled()) throw new OperationCanceledException();
                    int n = source.Read(buffer, 0, buffer.Length);
                    if (n == 0) break;
                    count += n;
                    if (count > limit) throw new InvalidDataException(L.T("store_err_zip_limit"));
                    sha.TransformBlock(buffer, 0, n, buffer, 0);
                    output.Write(buffer, 0, n);
                    if (progress != null && length > 0) progress(Math.Min(95, (int)(90.0 * count / length)));
                }
                if (count == 0 || (length >= 0 && count != length)) throw new EndOfStreamException();
                sha.TransformFinalBlock(buffer, 0, 0);
                return BitConverter.ToString(sha.Hash).Replace("-", "");
            }
        }

        private static string FetchArchive(string url, string path, Func<bool> cancelled, Action<int> progress)
        {
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = AppInfo.UserAgent;
            request.Timeout = request.ReadWriteTimeout = 15000;
            request.MaximumAutomaticRedirections = 4;
            using (var response = (HttpWebResponse)request.GetResponse())
            {
                if (response.StatusCode != HttpStatusCode.OK ||
                    !ThemePackSecurityValidator.IsAllowedOriginUrl(response.ResponseUri.AbsoluteUri))
                    throw new InvalidDataException(L.T("store_err_origin_blocked"));
                using (Stream stream = response.GetResponseStream())
                    return StreamArchive(stream, path, response.ContentLength, cancelled, progress);
            }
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
                            if (readTotal > ThemePackSecurityValidator.MaxSingleEntryBytes) return null;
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
                        if (!ThemePackSecurityValidator.ValidDigest(pack.Sha256))
                        {
                            if (onCompleted != null) onCompleted(false, L.T("store_err_hash_mismatch"));
                            return;
                        }
                        string digest = null;
                        string failure = L.T("store_err_network");
                        for (int i = 0; i < urls.Count; i++)
                        {
                            if (!ThemePackSecurityValidator.IsAllowedOriginUrl(urls[i])) continue;
                            if (isCancelled != null && isCancelled())
                            {
                                if (onCompleted != null) onCompleted(false, L.T("store_err_cancelled"));
                                return;
                            }
                            try
                            {
                                digest = FetchArchive(urls[i], tempZip, isCancelled, onProgress);
                                break;
                            }
                            catch (OperationCanceledException) { failure = L.T("store_err_cancelled"); break; }
                            catch (Exception ex)
                            {
                                AppLog.Warn("Store.Download", ex.Message, ex);
                                try { if (File.Exists(tempZip)) File.Delete(tempZip); }
                                catch (Exception cleanup) { AppLog.Swallow(cleanup, "Store.Download"); break; }
                            }
                        }
                        if (digest == null || !string.Equals(digest, pack.Sha256, StringComparison.OrdinalIgnoreCase))
                        {
                            if (onCompleted != null) onCompleted(false, digest == null ? failure : L.T("store_err_hash_mismatch"));
                            return;
                        }
                        ThemePackManifest verified;
                        string vErr;
                        if (!ThemePackSecurityValidator.ValidateAndExtractZipSafely(tempZip, targetDir, pack.Sha256, pack.Id, pack.Version, isCancelled, out verified, out vErr))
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
}
