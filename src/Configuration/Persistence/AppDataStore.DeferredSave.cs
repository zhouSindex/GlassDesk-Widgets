using System;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace GlassDesk
{
    public static partial class AppDataStore
    {
        public static void SaveDeferred(GlassDeskConfig cfg)
        {
            SaveDeferred(cfg, 300);
        }

        public static void SaveDeferred(GlassDeskConfig cfg, int delayMs)
        {
            if (cfg == null || IsSavingSuppressed || ConfigReadOnlyBecauseNewerSchema || ConfigRecoveryLockActive) return;
            _pendingSaveCfg = cfg;
            try
            {
                if (Application.Current == null || Application.Current.Dispatcher == null)
                {
                    Save(cfg);
                    return;
                }
                if (_deferredSaveTimer == null)
                {
                    _deferredSaveTimer = new DispatcherTimer(DispatcherPriority.Background, Application.Current.Dispatcher);
                    _deferredSaveTimer.Tick += delegate
                    {
                        _deferredSaveTimer.Stop();
                        GlassDeskConfig toWrite = _pendingSaveCfg;
                        if (toWrite == null || IsSavingSuppressed || ConfigReadOnlyBecauseNewerSchema || ConfigRecoveryLockActive) return;
                        try
                        {
                            long seq = Interlocked.Increment(ref _saveSequence);
                            string json;
                            lock (SaveIoLock)
                            {
                                json = SerializeConfig(toWrite);
                            }
                            ThreadPool.QueueUserWorkItem(delegate
                            {
                                string err;
                                lock (SaveIoLock)
                                {
                                    if (WriteJsonAtomicLocked(json, seq, out err))
                                    {
                                        if (_pendingSaveCfg == toWrite) _pendingSaveCfg = null;
                                    }
                                }
                            });
                        }
                        catch (Exception ex)
                        {
                            AppLog.Error("Config.SaveDeferred", "Deferred save failed; keeping pending config", ex);
                        }
                    };
                }
                _deferredSaveTimer.Stop();
                _deferredSaveTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(80, delayMs));
                _deferredSaveTimer.Start();
            }
            catch (Exception ex)
            {
                AppLog.Warn("Config.SaveDeferred", "Timer setup failed; falling back to synchronous Save", ex);
                Save(cfg);
            }
        }

        public static void FlushSave()
        {
            try
            {
                if (_deferredSaveTimer != null && _deferredSaveTimer.IsEnabled)
                {
                    _deferredSaveTimer.Stop();
                }
                GlassDeskConfig toWrite = _pendingSaveCfg;
                if (toWrite != null)
                {
                    string err;
                    TrySave(toWrite, out err);
                }
            }
            catch (Exception ex)
            {
                AppLog.Error("Config.FlushSave", "FlushSave failed", ex);
            }
        }
    }
}
