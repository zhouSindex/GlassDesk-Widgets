using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;

namespace GlassDesk
{
    public partial class SettingsWindow
    {
        public void ForceCloseWithoutPrompt()
        {
            _forceCloseWithoutPrompt = true;
            // Revert any unapplied live desktop previews before app shutdown saves Config
            if (HasAnyDirtyChanges())
            {
                try { RevertAllChanges(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SettingsWindow"); }
            }
            else
            {
                ClearDesktopVisualPreviewOnly();
            }
            try { Close(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SettingsWindow"); }
        }

        private bool HasAnyDirtyChanges()
        {
            if (_host == null || _host.Config == null) return false;
            return _draft.HasDirtyChanges(_host.Config) || _sysSnap.CountDirtyItems(_host.Config, _draftStartupEnabled) > 0;
        }

        private int CountTotalDirtyItems()
        {
            if (_host == null || _host.Config == null) return 0;
            return _draft.CountDirtyItems(_host.Config) + _sysSnap.CountDirtyItems(_host.Config, _draftStartupEnabled);
        }

        private void RunSystemLivePreview(Action action)
        {
            if (action == null) return;
            _inInternalLivePreview = true;
            AppDataStore.HasSystemPreview = true;
            try
            {
                AppDataStore.RunWithoutSaving(action);
            }
            finally
            {
                _inInternalLivePreview = false;
            }
            RefreshDraftIndicators();
        }

        /// <summary>
        /// Pushes current appearance and theme draft live onto desktop widgets WITHOUT mutating committed Config or saving disk!
        /// </summary>
        private void PushLiveDesktopPreview(bool fastDraft)
        {
            if (_host == null || _host.Config == null) return;
            GlassDeskConfig cfg = _host.Config;
            try
            {
                bool festDirty = _draft.IsFestivalDirty(cfg);
                FestivalEngine.PreviewSettings = festDirty ? _draft.Festival.Clone() : null;
                if (!fastDraft) ThemeEngine.ClearStyleCache();

                bool hasAppOrFest = _draft.HasDirtyChanges(cfg);
                for (int i = 0; i < _host.DockWins.Count; i++)
                {
                    ConveyorWindow dw = _host.DockWins[i];
                    if (dw == null || dw.DockCfg == null) continue;
                    if (hasAppOrFest)
                    {
                        DockVisualDraft dv = _draft.GetOrCreateDockDraft(dw.DockCfg);
                        dw.SetLivePreviewDraft(dv, _draft.GlobalTheme, _draft.OverwriteIndependentOnGlobalApply, fastDraft);
                    }
                    else
                    {
                        dw.ClearLivePreviewDraft();
                    }
                }
                if (_host.BoxWin != null)
                {
                    if (hasAppOrFest)
                    {
                        ThemeSettings boxTheme = (_draft.OverwriteIndependentOnGlobalApply || _draft.GlobalTheme.SyncAll)
                            ? _draft.GlobalTheme
                            : _draft.FileBoxTheme;
                        _host.BoxWin.SetLivePreviewDraft(boxTheme, fastDraft);
                    }
                    else
                    {
                        _host.BoxWin.ClearLivePreviewDraft();
                    }
                }
                if (_host.AiQuotaWin != null)
                {
                    if (hasAppOrFest) _host.AiQuotaWin.SetLivePreviewDraft(_draft.GlobalTheme, fastDraft);
                    else _host.AiQuotaWin.ClearLivePreviewDraft();
                }
                if (_host.MusicWin != null)
                {
                    if (hasAppOrFest) _host.MusicWin.SetLivePreviewDraft(_draft.GlobalTheme, fastDraft);
                    else _host.MusicWin.ClearLivePreviewDraft();
                }
                if (_host.ClockWin != null)
                {
                    if (hasAppOrFest) _host.ClockWin.SetLivePreviewDraft(_draft.GlobalTheme, fastDraft);
                    else _host.ClockWin.ClearLivePreviewDraft();
                }
                if (_host.SystemMonitorWin != null)
                {
                    if (hasAppOrFest) _host.SystemMonitorWin.SetLivePreviewDraft(_draft.GlobalTheme, fastDraft);
                    else _host.SystemMonitorWin.ClearLivePreviewDraft();
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "SettingsWindow"); }
        }

        private void ClearDesktopVisualPreviewOnly()
        {
            FestivalEngine.PreviewSettings = null;
            ThemeEngine.ClearStyleCache();
            if (_host == null) return;
            for (int i = 0; i < _host.DockWins.Count; i++)
            {
                try { _host.DockWins[i].ClearLivePreviewDraft(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SettingsWindow"); }
            }
            if (_host.BoxWin != null)
            {
                try { _host.BoxWin.ClearLivePreviewDraft(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SettingsWindow"); }
            }
            if (_host.AiQuotaWin != null)
            {
                try { _host.AiQuotaWin.ClearLivePreviewDraft(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SettingsWindow"); }
            }
            if (_host.MusicWin != null)
            {
                try { _host.MusicWin.ClearLivePreviewDraft(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SettingsWindow"); }
            }
            if (_host.ClockWin != null)
            {
                try { _host.ClockWin.ClearLivePreviewDraft(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SettingsWindow"); }
            }
            if (_host.SystemMonitorWin != null)
            {
                try { _host.SystemMonitorWin.ClearLivePreviewDraft(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SettingsWindow"); }
            }
        }

        public bool ApplyAllChanges()
        {
            if (_host == null || _host.Config == null) return false;
            string error;
            bool change = _draftStartupEnabled != _sysSnap.StartupEnabled;
            if (!SettingsCommit.TryApply(_host.Config, _draft, change ? (Func<Action>)delegate
                { return StartupHelper.ChangeVerified(_draftStartupEnabled, System.Reflection.Assembly.GetEntryAssembly().Location); }
                : null, out error))
            {
                MessageBox.Show(this, error + "\n" + L.T("commit_retry"), Title, MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
            _sysSnap.CaptureFrom(_host.Config, _draftStartupEnabled);
            AppDataStore.HasSystemPreview = false;
            ClearDesktopVisualPreviewOnly();
            AppDataStore.RunWithoutSaving(delegate { _draft.ApplyToLive(_host); });
            _host.TryTriggerBtthFirstIntroIfNeeded();
            DesignTokens.ShowToast(L.T("commit_ok"), null, null, 2000);
            return true;
        }

        public void RevertAllChanges()
        {
            if (_host == null || _host.Config == null) return;
            _inInternalLivePreview = true;
            try
            {
                FestivalEngine.PreviewSettings = null;
                _draftStartupEnabled = _sysSnap.StartupEnabled;
                _sysSnap.RestoreToLive(_host);
                AppDataStore.HasSystemPreview = false;
                _draft.ResetFromConfig(_host.Config);
                ClearDesktopVisualPreviewOnly();
                _host.RefreshTrayIconPublic();
            }
            finally
            {
                _inInternalLivePreview = false;
            }
        }

        private void OnSettingsClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_sliderFrameTimer != null) _sliderFrameTimer.Stop();
            if (_sliderSettleTimer != null) _sliderSettleTimer.Stop();
            FlushPendingSliderCommit();

            if (!_forceCloseWithoutPrompt && HasAnyDirtyChanges())
            {
                int dirtyCount = CountTotalDirtyItems();
                int choice = ShowDraftCloseConfirmDialog(dirtyCount);
                if (choice == 1)
                {
                    if (!ApplyAllChanges()) { e.Cancel = true; return; }
                }
                else if (choice == 2)
                {
                    RevertAllChanges();
                }
                else
                {
                    e.Cancel = true;
                    return;
                }
            }
            else if (HasAnyDirtyChanges())
            {
                RevertAllChanges();
            }
            else
            {
                ClearDesktopVisualPreviewOnly();
            }
        }

        /// <summary>
        /// Returns 1 = Apply, 2 = Discard, 0 = Continue editing.
        /// </summary>
        private void ScheduleSliderUpdate(Action draftAction, Action commitAction)
        {
            _pendingSliderDraft = draftAction;
            _pendingSliderCommit = commitAction;
            if (!_sliderFrameTimer.IsEnabled)
            {
                _sliderFrameTimer.Start();
            }
            _sliderSettleTimer.Stop();
            _sliderSettleTimer.Start();
        }

        private void FlushPendingSliderCommit()
        {
            if (_sliderFrameTimer != null && _sliderFrameTimer.IsEnabled)
            {
                _sliderFrameTimer.Stop();
            }
            _pendingSliderDraft = null;
            Action commit = _pendingSliderCommit;
            _pendingSliderCommit = null;
            if (commit != null)
            {
                try { commit(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SettingsWindow"); }
            }
        }
    }
}
