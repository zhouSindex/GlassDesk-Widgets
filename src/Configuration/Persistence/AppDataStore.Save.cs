using System;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Threading;

namespace GlassDesk
{
    public static partial class AppDataStore
    {
        public static bool IsSavingSuppressed
        {
            get { return Thread.VolatileRead(ref _suppressSaveDepth) > 0; }
        }

        public static void RunWithoutSaving(Action action)
        {
            if (action == null) return;
            Interlocked.Increment(ref _suppressSaveDepth);
            try
            {
                action();
            }
            finally
            {
                int remaining = Interlocked.Decrement(ref _suppressSaveDepth);
                if (remaining < 0)
                {
                    Interlocked.CompareExchange(ref _suppressSaveDepth, 0, remaining);
                }
            }
        }

        internal static GlassDeskConfig CopyConfig(GlassDeskConfig cfg)
        {
            using (var ms = new MemoryStream())
            {
                var serializer = new DataContractJsonSerializer(typeof(GlassDeskConfig));
                serializer.WriteObject(ms, cfg);
                ms.Position = 0;
                var copy = (GlassDeskConfig)serializer.ReadObject(ms);
                if (copy.Docks != null && copy.Docks.Count > 0) copy.Dock = copy.Docks[0];
                return copy;
            }
        }

        private static string SerializeConfig(GlassDeskConfig cfg)
        {
            // An unrelated autosave must not persist a settings preview.
            if (cfg != null && cfg == EditingConfig && EditingBaseline != null && HasSystemPreview)
            {
                cfg = CopyConfig(cfg);
                EditingBaseline.RestoreData(cfg);
            }
            if (cfg == null) return null;
            if (cfg.Docks != null)
            {
                cfg.Dock = (cfg.Docks.Count > 0) ? cfg.Docks[0] : null;
            }
            using (MemoryStream ms = new MemoryStream())
            {
                DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(GlassDeskConfig));
                ser.WriteObject(ms, cfg);
                return Utf8NoBom.GetString(ms.ToArray());
            }
        }

        private static bool WriteJsonAtomicLocked(string json, long seq, out string error)
        {
            error = "";
            if (string.IsNullOrEmpty(json))
            {
                error = "Serialized config JSON was empty";
                return false;
            }
            if (seq > 0 && seq < _lastCommittedSaveSeq)
            {
                return true; // Stale async snapshot superseded by a newer save
            }

            byte[] bytes = Utf8NoBom.GetBytes(json);
            if (!WriteFileAtomicWithReplace(ConfigPath, bytes, ConfigBackupPath, out error))
            {
                LastSaveError = error;
                AppLog.Error("Config.Save", "Atomic config write failed: " + error, null);
                return false;
            }
            if (seq > _lastCommittedSaveSeq) _lastCommittedSaveSeq = seq;
            LastSaveError = "";
            return true;
        }

        public static void Save(GlassDeskConfig cfg)
        {
            string err;
            TrySave(cfg, out err);
        }

        /// <summary>
        /// Group D3/D5: Persists ONLY support-prompt state to on-disk config.json without flushing
        /// unrelated live-preview draft edits currently open in SettingsWindow.
        /// </summary>
        public static bool SaveSupportStateOnly(string newState)
        {
            if (ConfigReadOnlyBecauseNewerSchema || ConfigRecoveryLockActive) return false;
            try
            {
                lock (SaveIoLock)
                {
                    if (!File.Exists(ConfigPath)) return false;
                    byte[] raw = File.ReadAllBytes(ConfigPath);
                    GlassDeskConfig diskCfg = null;
                    using (MemoryStream ms = new MemoryStream(raw))
                    {
                        DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(GlassDeskConfig));
                        diskCfg = ser.ReadObject(ms) as GlassDeskConfig;
                    }
                    if (diskCfg == null) return false;
                    diskCfg.SupportPromptState = newState ?? "";
                    diskCfg.PendingSupportPrompt = false;
                    string json = SerializeConfig(diskCfg);
                    long seq = Interlocked.Increment(ref _saveSequence);
                    string err;
                    return WriteJsonAtomicLocked(json, seq, out err);
                }
            }
            catch (Exception ex)
            {
                AppLog.Warn("Config.SupportOnly", "Failed to save support state independently", ex);
                return false;
            }
        }

        public static bool TrySave(GlassDeskConfig cfg, out string error)
        {
            return TrySave(cfg, out error, false);
        }

        internal static bool TrySave(GlassDeskConfig cfg, out string error, bool explicitDraft)
        {
            error = "";
            if (cfg == null) return false;
            if (IsSavingSuppressed)
            {
                if (explicitDraft) error = L.T("commit_paused");
                return !explicitDraft;
            }
            if (ConfigReadOnlyBecauseNewerSchema)
            {
                error = "Config is read-only because schema version is newer than this app.";
                return false;
            }
            if (ConfigRecoveryLockActive)
            {
                error = "Auto-save paused after config corruption until user explicitly confirms recovery.";
                return false;
            }

            try
            {
                if (!explicitDraft && _deferredSaveTimer != null && _deferredSaveTimer.IsEnabled)
                {
                    _deferredSaveTimer.Stop();
                }

                long seq = Interlocked.Increment(ref _saveSequence);
                bool ok;
                lock (SaveIoLock)
                {
                    string json = SerializeConfig(cfg);
                    ok = WriteJsonAtomicLocked(json, seq, out error);
                    if (ok)
                    {
                        WriteRecoveryIndexAtomicLocked(cfg, false);
                    }
                }
                if (ok)
                {
                    _pendingSaveCfg = null;
                }
                else
                {
                    if (!explicitDraft) _pendingSaveCfg = cfg;
                }
                return ok;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                LastSaveError = error;
                if (!explicitDraft) _pendingSaveCfg = cfg;
                AppLog.Error("Config.Save", "Unexpected exception while saving config", ex);
                return false;
            }
        }
    }
}
