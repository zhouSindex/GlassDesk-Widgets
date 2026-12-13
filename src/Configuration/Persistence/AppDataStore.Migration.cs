using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace GlassDesk
{
    public static partial class AppDataStore
    {
        private static string ComputeBytesSha256(byte[] data)
        {
            if (data == null || data.Length == 0) return "";
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
            {
                byte[] h = sha.ComputeHash(data);
                StringBuilder sb = new StringBuilder(64);
                for (int i = 0; i < h.Length; i++) sb.Append(h[i].ToString("X2"));
                return sb.ToString();
            }
        }

        private static bool WriteVerifiedAtomicBackup(string targetPath, byte[] rawBytes, out string error)
        {
            error = "";
            if (string.IsNullOrEmpty(targetPath) || rawBytes == null || rawBytes.Length == 0)
            {
                error = "Empty backup payload";
                return false;
            }
            string expectedSha = ComputeBytesSha256(rawBytes);
            string tmp = targetPath + ".tmp." + Process.GetCurrentProcess().Id + "." + Thread.CurrentThread.ManagedThreadId;
            try
            {
                using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    fs.Write(rawBytes, 0, rawBytes.Length);
                    fs.Flush(true);
                }
                FileInfo fi = new FileInfo(tmp);
                if (fi.Length != rawBytes.Length)
                {
                    error = "Backup length mismatch";
                    return false;
                }
                string actualSha = ComputeFileSha256(tmp);
                if (!string.Equals(actualSha, expectedSha, StringComparison.OrdinalIgnoreCase))
                {
                    error = "Backup SHA-256 verification mismatch";
                    return false;
                }
                if (File.Exists(targetPath))
                {
                    File.Replace(tmp, targetPath, null, true);
                }
                else
                {
                    File.Move(tmp, targetPath);
                }
                return File.Exists(targetPath) && string.Equals(ComputeFileSha256(targetPath), expectedSha, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            }
        }

        public static bool MigrateLegacyConfigIfNeeded(GlassDeskConfig cfg, byte[] rawBackupBytes)
        {
            if (cfg == null) return false;

            // Group A3: Future schema version guard (prevent older app from silently downgrading newer config!)
            if (cfg.ConfigSchemaVersion > CurrentConfigSchemaVersion)
            {
                ConfigReadOnlyBecauseNewerSchema = true;
                LastLoadWarning = string.Format("Config schema v{0} is newer than supported v{1}; running in read-only config protection mode.",
                    cfg.ConfigSchemaVersion, CurrentConfigSchemaVersion);
                AppLog.Warn("Config.Migrate", LastLoadWarning, null);
                if (rawBackupBytes != null && rawBackupBytes.Length > 0)
                {
                    string newerBak = Path.Combine(DataDir, string.Format("config.newer-v{0}.{1}.bak",
                        cfg.ConfigSchemaVersion, DateTime.Now.ToString("yyyyMMdd-HHmmss")));
                    string bakErr;
                    WriteVerifiedAtomicBackup(newerBak, rawBackupBytes, out bakErr);
                }
                return false;
            }

            if (cfg.ConfigSchemaVersion >= CurrentConfigSchemaVersion) return false;

            // Verify a full backup before upgrading any older schema.
            if (rawBackupBytes == null || rawBackupBytes.Length == 0)
            {
                ConfigRecoveryLockActive = true;
                AppLog.Error("Config.Migrate", "Missing backup source.", null);
                return false;
            }

            string prefix = cfg.ConfigSchemaVersion == 2 ? "config.v2" : "config.v170";
            string bakPath = Path.Combine(DataDir, prefix + ".bak");
            string expectedSha = ComputeBytesSha256(rawBackupBytes);
            bool needWriteBackup = true;
            if (File.Exists(bakPath))
            {
                string existingSha = ComputeFileSha256(bakPath);
                if (string.Equals(existingSha, expectedSha, StringComparison.OrdinalIgnoreCase))
                {
                    needWriteBackup = false; // Exact backup already verified on disk
                }
                else
                {
                    // Different v1 config after downgrade+re-upgrade -> preserve previous backup and save timestamped copy!
                    bakPath = Path.Combine(DataDir, prefix + "." + Guid.NewGuid().ToString("N") + ".bak");
                }
            }

            if (needWriteBackup)
            {
                string bakErr;
                if (!WriteVerifiedAtomicBackup(bakPath, rawBackupBytes, out bakErr))
                {
                    ConfigRecoveryLockActive = true;
                    AppLog.Error("Config.Migrate", "Aborting schema migration because backup failed: " + bakErr, null);
                    return false;
                }
            }

            // v2 already has provenance. Keep all existing ordering and metadata intact.
            if (cfg.ConfigSchemaVersion == 2) { cfg.ConfigSchemaVersion = CurrentConfigSchemaVersion; return true; }

            // Idempotent per-item provenance backfill with reference deduplication (never crashes Load!)
            HashSet<DockItemConfig> visited = new HashSet<DockItemConfig>();
            if (cfg.Docks != null)
            {
                for (int d = 0; d < cfg.Docks.Count; d++)
                {
                    DockSettings ds = cfg.Docks[d];
                    if (ds == null || ds.Items == null) continue;
                    for (int i = 0; i < ds.Items.Count; i++)
                    {
                        DockItemConfig it = ds.Items[i];
                        if (it == null || !visited.Add(it)) continue;
                        try { BackfillItemProvenance(it); }
                        catch (Exception ex) { AppLog.Warn("Config.Backfill", "Failed backfilling dock item", ex); }
                    }
                }
            }
            if (cfg.Dock != null && cfg.Dock.Items != null)
            {
                for (int i = 0; i < cfg.Dock.Items.Count; i++)
                {
                    DockItemConfig it = cfg.Dock.Items[i];
                    if (it == null || !visited.Add(it)) continue;
                    try { BackfillItemProvenance(it); }
                    catch (Exception ex) { AppLog.Warn("Config.Backfill", "Failed backfilling legacy dock item", ex); }
                }
            }
            cfg.ConfigSchemaVersion = CurrentConfigSchemaVersion;
            return true;
        }
    }
}
