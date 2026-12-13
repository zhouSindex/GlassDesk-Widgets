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
        public void SelectDockById(string dockId)
        {
            _selectedDockId = dockId;
            EnsureValidSelectedDock();
        }

        public void SelectEditingTarget(string targetKey)
        {
            if (string.IsNullOrEmpty(targetKey)) return;
            _themeTargetKey = targetKey;
            if (targetKey.StartsWith("dock:", StringComparison.OrdinalIgnoreCase))
            {
                _selectedDockId = targetKey.Substring(5);
                EnsureValidSelectedDock();
            }
            RebuildTargetPills();
            UpdateLivePreviewStrip(false);
            if (_activeTab == TabAppearance || _activeTab == TabThemes)
            {
                RebuildActivePage();
            }
        }

        /// <summary>
        /// Stages a theme pick coming from tray / right-click menu into the preview draft (never commits immediately!).
        /// </summary>
        public void StageThemePreview(string targetKey, ThemeSettings previewTheme, bool syncAll, bool syncTaskbar)
        {
            if (previewTheme == null || _host == null || _host.Config == null) return;
            _draft.SyncDockTopology(_host.Config);
            string tk = string.IsNullOrEmpty(targetKey) ? "global" : targetKey;
            _themeTargetKey = tk;

            if (tk.StartsWith("dock:", StringComparison.OrdinalIgnoreCase))
            {
                string id = tk.Substring(5);
                _selectedDockId = id;
                DockSettings dc = FindLiveDockConfig(id);
                if (dc != null)
                {
                    DockVisualDraft dv = _draft.GetOrCreateDockDraft(dc);
                    if (IsSingleDockMode())
                    {
                        if (_draft.GlobalTheme.SyncAll)
                        {
                            _draft.FileBoxTheme = _draft.GlobalTheme.Clone();
                            _draft.GlobalTheme.SyncAll = false;
                        }
                        ThemeSettings g = previewTheme.Clone();
                        g.SyncAll = false;
                        g.SyncTaskbar = _draft.GlobalTheme.SyncTaskbar;
                        _draft.GlobalTheme = g;
                        dv.UseCustomStyle = false;
                        dv.LocalTheme = g.Clone();
                    }
                    else
                    {
                        dv.UseCustomStyle = true;
                        dv.LocalTheme = previewTheme.Clone();
                    }
                }
            }
            else if (string.Equals(tk, "filebox", StringComparison.OrdinalIgnoreCase))
            {
                _draft.GlobalTheme.SyncAll = false;
                _draft.FileBoxTheme = previewTheme.Clone();
            }
            else
            {
                ThemeSettings g = previewTheme.Clone();
                g.SyncAll = syncAll;
                g.SyncTaskbar = syncTaskbar;
                _draft.GlobalTheme = g;
                if (syncAll)
                {
                    _draft.FileBoxTheme = g.Clone();
                }
                EnsureSingleDockFollowsGlobalDraft();
            }
            SelectTab(TabAppearance);
            PushLiveDesktopPreview(false);
            RefreshDraftIndicators();
        }

        public void StageFestivalPreview(bool enabled, string mode)
        {
            if (_host == null || _host.Config == null) return;
            _draft.Festival.Enabled = enabled;
            if (!string.IsNullOrEmpty(mode)) _draft.Festival.Mode = mode;
            EnsureSingleDockFollowsGlobalDraft();
            SelectTab(TabThemes);
            PushLiveDesktopPreview(false);
            RefreshDraftIndicators();
        }

        public void StageDockVisualPreview(string dockId, double? cornerRadius, bool? waterReflection, string reflectionQuality)
        {
            if (_host == null || _host.Config == null) return;
            _draft.SyncDockTopology(_host.Config);
            DockSettings dc = FindLiveDockConfig(dockId) ?? _host.Config.Dock;
            if (dc != null)
            {
                _selectedDockId = dc.Id;
                DockVisualDraft dv = _draft.GetOrCreateDockDraft(dc);
                if (cornerRadius.HasValue) dv.CornerRadius = Math.Max(0.0, Math.Min(60.0, cornerRadius.Value));
                if (waterReflection.HasValue) dv.WaterReflection = waterReflection.Value;
                if (!string.IsNullOrEmpty(reflectionQuality)) dv.ReflectionQuality = reflectionQuality;
            }
            SelectTab(TabAppearance);
            PushLiveDesktopPreview(false);
            RefreshDraftIndicators();
        }

        public void RefreshFromExternalChange()
        {
            if (_host != null && _host.Config != null)
            {
                if (_inInternalLivePreview || AppDataStore.HasSystemPreview || _draft.HasDirtyChanges(_host.Config) || _draftStartupEnabled != _sysSnap.StartupEnabled)
                {
                    _draft.SyncDockTopology(_host.Config);
                    _sysSnap.SyncDockTopology(_host.Config);
                }
                else
                {
                    // Direct switch from tray / right-click menu commits immediately -> sync clean baseline
                    FestivalEngine.PreviewSettings = null;
                    _draft.ResetFromConfig(_host.Config);
                    try { _draftStartupEnabled = StartupHelper.IsEnabled(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SettingsWindow"); }
                    _sysSnap.CaptureFrom(_host.Config, _draftStartupEnabled);
                }
            }
            FontFamily = UiFont;
            Title = L.T("settings_title");
            RefreshLabels();
            RebuildTargetPills();
            RebuildActivePage(true);
            RefreshDraftIndicators();
        }
    }
}
