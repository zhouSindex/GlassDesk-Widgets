using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace GlassDesk
{
    #region Security Validator (Origin, Zip-Slip, Extension Allowlist, Size & Image Dimensions)

    public static class ThemePackSecurityValidator
    {
        private static readonly object InstallGate = new object();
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

        internal static bool ValidDigest(string sha)
        {
            return sha != null && sha.Length == 64 && Regex.IsMatch(sha, @"\A[a-fA-F0-9]{64}\z");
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
            string expectedSha256, string expectedId, string expectedVersion, Func<bool> cancelled,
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

            Version version;
            if (!IsValidPackId(expectedId) || !TryParseSemVer(expectedVersion, out version))
            {
                error = L.T("store_err_manifest_invalid");
                return false;
            }
            if (!ValidDigest(expectedSha256))
            {
                error = L.T("store_err_hash_mismatch");
                return false;
            }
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

                    long totalUncompressed = 0, actualTotal = 0;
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
                                actualTotal += n;
                                if (cancelled != null && cancelled()) { error = L.T("store_err_cancelled"); return false; }
                                if (actualWritten > MaxSingleEntryBytes || actualTotal > MaxTotalUncompressedBytes)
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

                if (parsed.Id != expectedId || parsed.Version != expectedVersion)
                {
                    error = L.T("store_err_manifest_invalid");
                    return false;
                }
                if (!IsVersionCompatible(parsed.MinAppVersion, AppInfo.Version))
                {
                    error = L.F("store_err_incompatible", parsed.MinAppVersion, AppInfo.Version);
                    return false;
                }
                lock (InstallGate)
                {
                    if (cancelled != null && cancelled()) { error = L.T("store_err_cancelled"); return false; }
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
}
