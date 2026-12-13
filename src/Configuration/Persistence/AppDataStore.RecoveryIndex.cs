using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace GlassDesk
{
    public static partial class AppDataStore
    {
        public static void WriteRecoveryIndexAtomic(GlassDeskConfig cfg)
        {
            WriteRecoveryIndexAtomic(cfg, false);
        }

        public static bool WriteRecoveryIndexAtomic(GlassDeskConfig cfg, bool allowEmptyOverwrite)
        {
            if (cfg == null) return false;
            lock (SaveIoLock)
            {
                return WriteRecoveryIndexAtomicLocked(cfg, allowEmptyOverwrite);
            }
        }

        private static bool ExistingRecoveryIndexHasEntries(string indexPath)
        {
            try
            {
                if (!File.Exists(indexPath)) return false;
                string existing = File.ReadAllText(indexPath, Encoding.UTF8);
                return existing.IndexOf("\"managedPath\"", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch
            {
                return false;
            }
        }

        private static bool WriteRecoveryIndexAtomicLocked(GlassDeskConfig cfg, bool allowEmptyOverwrite)
        {
            if (cfg == null) return false;
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.Append("{\n");
                sb.Append("  \"schema\": 2,\n");
                sb.Append("  \"appVersion\": \"").Append(EscapeJson(AppInfo.Version)).Append("\",\n");
                sb.Append("  \"updatedUtc\": \"").Append(DateTime.UtcNow.ToString("o")).Append("\",\n");
                sb.Append("  \"managedShortcutsDir\": \"").Append(EscapeJson(ManagedShortcutsDir)).Append("\",\n");
                string boxDir = (cfg.FileBox != null && !string.IsNullOrEmpty(cfg.FileBox.StoragePath)) ? cfg.FileBox.StoragePath : "";
                sb.Append("  \"fileBoxStoragePath\": \"").Append(EscapeJson(boxDir)).Append("\",\n");
                sb.Append("  \"entries\": [\n");

                List<DockSettings> allDocks = new List<DockSettings>();
                if (cfg.Docks != null)
                {
                    for (int d = 0; d < cfg.Docks.Count; d++)
                    {
                        if (cfg.Docks[d] != null) allDocks.Add(cfg.Docks[d]);
                    }
                }
                if (cfg.Dock != null && !allDocks.Contains(cfg.Dock))
                {
                    allDocks.Add(cfg.Dock);
                }

                HashSet<DockItemConfig> seenItems = new HashSet<DockItemConfig>();
                int entryCount = 0;
                for (int d = 0; d < allDocks.Count; d++)
                {
                    DockSettings ds = allDocks[d];
                    if (ds == null || ds.Items == null) continue;
                    for (int i = 0; i < ds.Items.Count; i++)
                    {
                        DockItemConfig it = ds.Items[i];
                        if (it == null || !it.IsFileSystem || !seenItems.Add(it)) continue;
                        if (!DesktopLayoutManager.IsShortcutExtension(it.Path) && !it.RemovedFromDesktop) continue;
                        if (entryCount > 0) sb.Append(",\n");
                        entryCount++;
                        string srcFull = !string.IsNullOrEmpty(it.SourceFullPath) ? it.SourceFullPath : (it.OriginalDesktopPath ?? "");
                        sb.Append("    {");
                        sb.Append("\"dock\": \"").Append(EscapeJson(ds.Name ?? "")).Append("\", ");
                        sb.Append("\"name\": \"").Append(EscapeJson(it.Name ?? "")).Append("\", ");
                        sb.Append("\"managedPath\": \"").Append(EscapeJson(it.Path ?? "")).Append("\", ");
                        sb.Append("\"sourceFullPath\": \"").Append(EscapeJson(srcFull)).Append("\", ");
                        sb.Append("\"originKind\": \"").Append(EscapeJson(it.SourceOriginKind ?? ClassifySourceOrigin(srcFull))).Append("\", ");
                        sb.Append("\"copyId\": \"").Append(EscapeJson(it.CopyId ?? "")).Append("\", ");
                        sb.Append("\"importMode\": \"").Append(EscapeJson(it.ImportMode ?? "")).Append("\", ");
                        sb.Append("\"removedFromDesktop\": ").Append(it.RemovedFromDesktop ? "true" : "false").Append(", ");
                        sb.Append("\"hasOrigPos\": ").Append(it.HasOrigPos ? "true" : "false").Append(", ");
                        sb.Append("\"origX\": ").Append(it.OrigDesktopX).Append(", ");
                        sb.Append("\"origY\": ").Append(it.OrigDesktopY).Append(", ");
                        sb.Append("\"createdOnLastRestore\": ").Append(it.CreatedOnLastRestore ? "true" : "false").Append(", ");
                        sb.Append("\"restoreStatus\": \"").Append(EscapeJson(it.RestoreStatus ?? "")).Append("\", ");
                        sb.Append("\"lastRestoredPath\": \"").Append(EscapeJson(it.LastRestoredPath ?? "")).Append("\", ");
                        sb.Append("\"lastRestoreError\": \"").Append(EscapeJson(it.LastRestoreError ?? "")).Append("\"}");
                    }
                }
                sb.Append("\n  ]\n}\n");

                string target = RecoveryIndexPath;
                if (entryCount == 0 && !allowEmptyOverwrite && ExistingRecoveryIndexHasEntries(target))
                {
                    AppLog.Warn("Config.RecoveryIndex", "Refused to overwrite non-empty recovery_index.json with 0 entries.", null);
                    return false;
                }

                string err;
                if (!WriteFileAtomicWithReplace(target, Utf8NoBom.GetBytes(sb.ToString()), target + ".prev", out err))
                {
                    AppLog.Error("Config.RecoveryIndex", "Atomic recovery_index write failed: " + err, null);
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                AppLog.Error("Config.RecoveryIndex", "Unexpected error writing recovery_index.json", ex);
                return false;
            }
        }

        public static string EscapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder sb = new StringBuilder(s.Length + 8);
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                if (ch == '\\') sb.Append("\\\\");
                else if (ch == '"') sb.Append("\\\"");
                else if (ch == '\r') sb.Append("\\r");
                else if (ch == '\n') sb.Append("\\n");
                else if (ch == '\t') sb.Append("\\t");
                else if (ch == '\b') sb.Append("\\b");
                else if (ch == '\f') sb.Append("\\f");
                else if (ch < 0x20) sb.AppendFormat("\\u{0:X4}", (int)ch);
                else sb.Append(ch);
            }
            return sb.ToString();
        }
    }
}
