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
        private DockSettings GetEditingDockConfig()
        {
            if (!string.IsNullOrEmpty(_themeTargetKey) && _themeTargetKey.StartsWith("dock:", StringComparison.OrdinalIgnoreCase))
            {
                return FindLiveDockConfig(_themeTargetKey.Substring(5));
            }
            return null;
        }

        private ThemeSettings GetEditingThemeDraft()
        {
            if (string.Equals(_themeTargetKey, "filebox", StringComparison.OrdinalIgnoreCase))
            {
                return _draft.GlobalTheme.SyncAll ? _draft.GlobalTheme : _draft.FileBoxTheme;
            }
            DockSettings dc = GetEditingDockConfig();
            if (dc != null)
            {
                DockVisualDraft dv = _draft.GetOrCreateDockDraft(dc);
                return dv.UseCustomStyle ? dv.LocalTheme : _draft.GlobalTheme;
            }
            return _draft.GlobalTheme;
        }

        private bool IsSingleDockMode()
        {
            return _host != null && _host.Config != null && _host.Config.Docks != null && _host.Config.Docks.Count == 1;
        }

        private void EnsureSingleDockFollowsGlobalDraft()
        {
            if (!IsSingleDockMode()) return;
            DockSettings onlyDock = _host.Config.Docks[0];
            if (onlyDock == null) return;
            DockVisualDraft dv = _draft.GetOrCreateDockDraft(onlyDock);
            dv.UseCustomStyle = false;
            dv.LocalTheme = _draft.GlobalTheme.Clone();
        }

        private void EnsureAllDocksFollowGlobalDraft()
        {
            if (_host == null || _host.Config == null || _host.Config.Docks == null) return;
            for (int i = 0; i < _host.Config.Docks.Count; i++)
            {
                DockSettings d = _host.Config.Docks[i];
                if (d == null) continue;
                DockVisualDraft dv = _draft.GetOrCreateDockDraft(d);
                dv.UseCustomStyle = false;
                dv.LocalTheme = _draft.GlobalTheme.Clone();
            }
        }

        private void MutateEditingThemeDraft(Action<ThemeSettings> mutator, bool fastDraft, bool rebuildPage)
        {
            if (mutator == null) return;
            DockSettings dc = GetEditingDockConfig();
            if (dc != null)
            {
                DockVisualDraft dv = _draft.GetOrCreateDockDraft(dc);
                if (IsSingleDockMode())
                {
                    // Single Conveyor editing: keep UseCustomStyle=false so Festival & Theme Store decorations stay active,
                    // while detaching FileBox via SyncAll=false so FileBox preserves its own appearance!
                    if (_draft.GlobalTheme.SyncAll)
                    {
                        _draft.FileBoxTheme = _draft.GlobalTheme.Clone();
                        _draft.GlobalTheme.SyncAll = false;
                    }
                    if (dv.UseCustomStyle && dv.LocalTheme != null)
                    {
                        bool keepTb = _draft.GlobalTheme.SyncTaskbar;
                        _draft.GlobalTheme = dv.LocalTheme.Clone();
                        _draft.GlobalTheme.SyncAll = false;
                        _draft.GlobalTheme.SyncTaskbar = keepTb;
                    }
                    mutator(_draft.GlobalTheme);
                    dv.UseCustomStyle = false;
                    dv.LocalTheme = _draft.GlobalTheme.Clone();
                }
                else
                {
                    if (!dv.UseCustomStyle)
                    {
                        dv.UseCustomStyle = true;
                        dv.LocalTheme = _draft.GlobalTheme.Clone();
                    }
                    mutator(dv.LocalTheme);
                }
            }
            else if (string.Equals(_themeTargetKey, "filebox", StringComparison.OrdinalIgnoreCase))
            {
                if (_draft.GlobalTheme.SyncAll)
                {
                    _draft.GlobalTheme.SyncAll = false;
                    _draft.FileBoxTheme = _draft.GlobalTheme.Clone();
                }
                mutator(_draft.FileBoxTheme);
            }
            else
            {
                mutator(_draft.GlobalTheme);
                if (_draft.GlobalTheme.SyncAll)
                {
                    _draft.FileBoxTheme = _draft.GlobalTheme.Clone();
                }
                EnsureSingleDockFollowsGlobalDraft();
            }
            UpdateLivePreviewStrip(fastDraft);
            PushLiveDesktopPreview(fastDraft);
            if (!fastDraft)
            {
                RebuildTargetPills();
            }
            RefreshDraftIndicators();
            if (rebuildPage)
            {
                RebuildActivePage();
            }
        }

        private void SetDockGeometryDraft(bool isGlobal, DockVisualDraft currentDv, double? width, double? cornerRadius)
        {
            if (isGlobal && _host != null && _host.Config != null && _host.Config.Docks != null)
            {
                bool single = (_host.Config.Docks.Count == 1);
                for (int i = 0; i < _host.Config.Docks.Count; i++)
                {
                    DockVisualDraft ddv = _draft.GetOrCreateDockDraft(_host.Config.Docks[i]);
                    if (!ddv.UseCustomStyle || _draft.OverwriteIndependentOnGlobalApply || single)
                    {
                        if (width.HasValue) ddv.Width = width.Value;
                        if (cornerRadius.HasValue) ddv.CornerRadius = cornerRadius.Value;
                    }
                }
            }
            else if (currentDv != null)
            {
                if (width.HasValue) currentDv.Width = width.Value;
                if (cornerRadius.HasValue) currentDv.CornerRadius = cornerRadius.Value;
            }
        }

        private void SetDockReflectionDraft(bool isGlobal, DockVisualDraft currentDv, bool enabled, string quality)
        {
            if (isGlobal && _host != null && _host.Config != null && _host.Config.Docks != null)
            {
                bool single = (_host.Config.Docks.Count == 1);
                for (int i = 0; i < _host.Config.Docks.Count; i++)
                {
                    DockVisualDraft ddv = _draft.GetOrCreateDockDraft(_host.Config.Docks[i]);
                    if (!ddv.UseCustomStyle || _draft.OverwriteIndependentOnGlobalApply || single)
                    {
                        ddv.WaterReflection = enabled;
                        if (!string.IsNullOrEmpty(quality)) ddv.ReflectionQuality = quality;
                    }
                }
            }
            else if (currentDv != null)
            {
                currentDv.WaterReflection = enabled;
                if (!string.IsNullOrEmpty(quality)) currentDv.ReflectionQuality = quality;
            }
        }
    }
}
