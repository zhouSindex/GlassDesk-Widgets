using System;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Threading;

namespace GlassDesk
{
    public static partial class AppDataStore
    {
        private static bool TryDeserializeConfigBytes(byte[] bytes, out GlassDeskConfig cfg, out string error)
        {
            cfg = null;
            error = "";
            if (bytes == null || bytes.Length == 0)
            {
                error = "Config file is empty";
                return false;
            }
            try
            {
                int offset = (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) ? 3 : 0;
                using (MemoryStream ms = new MemoryStream(bytes, offset, bytes.Length - offset))
                {
                    DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(GlassDeskConfig));
                    GlassDeskConfig parsed = ser.ReadObject(ms) as GlassDeskConfig;
                    if (parsed == null)
                    {
                        error = "Deserialized config was null";
                        return false;
                    }
                    cfg = parsed;
                    return true;
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static bool TryReadAllBytesWithRetry(string path, out byte[] bytes, out string error)
        {
            bytes = null;
            error = "";
            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    bytes = File.ReadAllBytes(path);
                    return true;
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                    if (attempt < 2) Thread.Sleep(80);
                }
            }
            return false;
        }

        private static string QuarantineCorruptFile(string sourcePath)
        {
            if (string.IsNullOrEmpty(sourcePath) || !File.Exists(sourcePath)) return "";
            try
            {
                string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
                string dst = Path.Combine(DataDir, "config.corrupt." + stamp + ".json");
                for (int n = 1; n <= 99 && File.Exists(dst); n++)
                {
                    dst = Path.Combine(DataDir, string.Format("config.corrupt.{0}.{1}.json", stamp, n));
                }
                try
                {
                    File.Move(sourcePath, dst);
                    return dst;
                }
                catch
                {
                    File.Copy(sourcePath, dst, false);
                    return dst;
                }
            }
            catch (Exception ex)
            {
                AppLog.Error("Config.Quarantine", "Failed to quarantine corrupt config", ex);
                return "";
            }
        }

        public static GlassDeskConfig Load()
        {
            ResetDiagnosticFlags();

            string cfgPath = ConfigPath;
            if (!File.Exists(cfgPath))
            {
                // If main config is missing (e.g. crashed mid-rename) but a healthy .bak exists, recover it!
                string bakPath = ConfigBackupPath;
                if (File.Exists(bakPath))
                {
                    byte[] bakBytes;
                    string bakReadErr;
                    GlassDeskConfig bakCfg;
                    string bakParseErr;
                    if (TryReadAllBytesWithRetry(bakPath, out bakBytes, out bakReadErr) &&
                        TryDeserializeConfigBytes(bakBytes, out bakCfg, out bakParseErr))
                    {
                        ConfigRecoveredFromBackup = true;
                        LastLoadWarning = "Recovered config from backup (.bak) because config.json was missing.";
                        AppLog.Warn("Config.Load", LastLoadWarning, null);
                        bool mig = MigrateLegacyConfigIfNeeded(bakCfg, bakBytes);
                        Normalize(bakCfg);
                        if (!ConfigReadOnlyBecauseNewerSchema)
                        {
                            string saveErr;
                            TrySave(bakCfg, out saveErr);
                        }
                        else if (mig)
                        {
                            AppLog.Warn("Config.Load", "Skipped save due to newer schema read-only guard", null);
                        }
                        return bakCfg;
                    }
                }

                // Genuine first-time launch (neither config.json nor valid .bak exists)
                GlassDeskConfig fresh = GlassDeskConfig.CreateDefault();
                fresh.Initialized = false;
                EnsureDirectory(fresh.FileBox.StoragePath);
                return fresh;
            }

            // config.json exists -> NEVER silently treat a read/parse error as first-run!
            byte[] bytes;
            string readErr;
            if (TryReadAllBytesWithRetry(cfgPath, out bytes, out readErr))
            {
                GlassDeskConfig cfg;
                string parseErr;
                if (TryDeserializeConfigBytes(bytes, out cfg, out parseErr))
                {
                    bool migrated = MigrateLegacyConfigIfNeeded(cfg, bytes);
                    Normalize(cfg);
                    if (migrated && !ConfigReadOnlyBecauseNewerSchema)
                    {
                        string saveErr;
                        if (!TrySave(cfg, out saveErr))
                        {
                            AppLog.Error("Config.Load", "Failed to save migrated config: " + saveErr, null);
                        }
                    }
                    return cfg;
                }
                readErr = parseErr;
            }

            // Read or parse failed on an EXISTING config.json -> quarantine it & attempt backup recovery!
            AppLog.Error("Config.Load", "Existing config.json failed to load (" + readErr + "); quarantining.", null);
            ConfigCorruptQuarantinePath = QuarantineCorruptFile(cfgPath);

            string[] backupCandidates = new string[]
            {
                ConfigBackupPath,
                Path.Combine(DataDir, "config.v170.bak")
            };
            for (int i = 0; i < backupCandidates.Length; i++)
            {
                string cand = backupCandidates[i];
                if (!File.Exists(cand)) continue;
                byte[] bBytes;
                string bReadErr;
                GlassDeskConfig bCfg;
                string bParseErr;
                if (TryReadAllBytesWithRetry(cand, out bBytes, out bReadErr) &&
                    TryDeserializeConfigBytes(bBytes, out bCfg, out bParseErr))
                {
                    ConfigRecoveredFromBackup = true;
                    LastLoadWarning = "Corrupt config quarantined; recovered from " + Path.GetFileName(cand);
                    AppLog.Warn("Config.Load", LastLoadWarning, null);
                    MigrateLegacyConfigIfNeeded(bCfg, bBytes);
                    Normalize(bCfg);
                    if (!ConfigReadOnlyBecauseNewerSchema)
                    {
                        string saveErr;
                        TrySave(bCfg, out saveErr);
                    }
                    return bCfg;
                }
            }

            // No usable backup available: return safe in-memory defaults with recovery write-lock active so
            // background Saves CANNOT overwrite user's quarantined state or non-empty recovery_index.json!
            ConfigRecoveryLockActive = true;
            LastLoadWarning = "Config corrupted and no valid backup found (" + readErr + "); auto-save paused to protect remaining data.";
            AppLog.Error("Config.Load", LastLoadWarning, null);

            GlassDeskConfig safeDef = GlassDeskConfig.CreateDefault();
            safeDef.Initialized = true; // Do NOT re-trigger destructive first-run desktop collection on corrupt load!
            EnsureDirectory(safeDef.FileBox.StoragePath);
            return safeDef;
        }

        private static void Normalize(GlassDeskConfig cfg)
        {
            if (string.IsNullOrEmpty(cfg.Language)) cfg.Language = "zh-CN";
            L.CurrentLanguage = cfg.Language;
            ConfigNormalizer.Apply(cfg);
            RenderPerformance.ApplySettings(cfg.Performance);

            EnsureDirectory(cfg.FileBox.StoragePath);
        }
    }
}
