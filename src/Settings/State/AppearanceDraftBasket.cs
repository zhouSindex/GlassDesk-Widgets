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
    /// <summary>
    /// Isolated appearance and theme draft basket implementing strict "preview before apply".
    /// Modifying properties on this basket NEVER alters live windows, system taskbar, FestivalEngine.ActiveSettings,
    /// or config.json on disk until ApplyToLive is explicitly called.
    /// </summary>
    public sealed class AppearanceDraftBasket
    {
        public TypographySettings Typography = new TypographySettings();
        public ThemeSettings GlobalTheme { get; set; }
        public ThemeSettings FileBoxTheme { get; set; }
        public FestivalSettings Festival { get; set; }
        public Dictionary<string, DockVisualDraft> Docks { get; private set; }
        public bool OverwriteIndependentOnGlobalApply { get; set; }

        public AppearanceDraftBasket()
        {
            Docks = new Dictionary<string, DockVisualDraft>(StringComparer.OrdinalIgnoreCase);
        }

        public void ResetFromConfig(GlassDeskConfig liveCfg)
        {
            Typography = (liveCfg == null || liveCfg.Typography == null) ? new TypographySettings() : liveCfg.Typography.Copy();
            Docks.Clear();
            OverwriteIndependentOnGlobalApply = false;
            if (liveCfg == null)
            {
                GlobalTheme = ThemeSettings.CreateDefault();
                FileBoxTheme = ThemeSettings.CreateDefault();
                Festival = FestivalSettings.CreateDefault();
                return;
            }
            GlobalTheme = (liveCfg.GlobalTheme != null ? liveCfg.GlobalTheme : ThemeSettings.CreateDefault()).Clone();
            FileBoxTheme = (liveCfg.FileBox != null && liveCfg.FileBox.LocalTheme != null
                ? liveCfg.FileBox.LocalTheme : GlobalTheme).Clone();
            Festival = (liveCfg.Festival != null ? liveCfg.Festival : FestivalSettings.CreateDefault()).Clone();

            if (liveCfg.Docks != null)
            {
                for (int i = 0; i < liveCfg.Docks.Count; i++)
                {
                    DockSettings d = liveCfg.Docks[i];
                    if (d != null && !string.IsNullOrEmpty(d.Id))
                    {
                        Docks[d.Id] = DockVisualDraft.FromDock(d, GlobalTheme);
                    }
                }
            }
        }

        /// <summary>
        /// Syncs newly added or deleted docks from live config without discarding pending drafts on existing widgets.
        /// </summary>
        public void SyncDockTopology(GlassDeskConfig liveCfg)
        {
            if (liveCfg == null || liveCfg.Docks == null) return;
            HashSet<string> alive = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < liveCfg.Docks.Count; i++)
            {
                DockSettings d = liveCfg.Docks[i];
                if (d == null || string.IsNullOrEmpty(d.Id)) continue;
                alive.Add(d.Id);
                if (!Docks.ContainsKey(d.Id))
                {
                    Docks[d.Id] = DockVisualDraft.FromDock(d, GlobalTheme);
                }
            }
            List<string> stale = new List<string>();
            foreach (KeyValuePair<string, DockVisualDraft> kv in Docks)
            {
                if (!alive.Contains(kv.Key)) stale.Add(kv.Key);
            }
            for (int i = 0; i < stale.Count; i++) Docks.Remove(stale[i]);
        }

        public DockVisualDraft GetOrCreateDockDraft(DockSettings d)
        {
            if (d == null || string.IsNullOrEmpty(d.Id)) return null;
            DockVisualDraft dv;
            if (!Docks.TryGetValue(d.Id, out dv))
            {
                dv = DockVisualDraft.FromDock(d, GlobalTheme);
                Docks[d.Id] = dv;
            }
            return dv;
        }

        public bool IsGlobalDirty(GlassDeskConfig liveCfg)
        {
            if (liveCfg == null || liveCfg.GlobalTheme == null) return false;
            return !GlobalTheme.VisualEquals(liveCfg.GlobalTheme)
                || GlobalTheme.SyncAll != liveCfg.GlobalTheme.SyncAll
                || GlobalTheme.SyncTaskbar != liveCfg.GlobalTheme.SyncTaskbar;
        }

        public bool IsFileBoxDirty(GlassDeskConfig liveCfg)
        {
            if (liveCfg == null || liveCfg.FileBox == null || liveCfg.FileBox.LocalTheme == null) return false;
            return !FileBoxTheme.VisualEquals(liveCfg.FileBox.LocalTheme);
        }

        public bool IsDockDirty(DockSettings liveDock)
        {
            if (liveDock == null || string.IsNullOrEmpty(liveDock.Id)) return false;
            DockVisualDraft dv;
            if (!Docks.TryGetValue(liveDock.Id, out dv)) return false;
            if (dv.UseCustomStyle != liveDock.UseCustomStyle) return true;
            if (dv.UseCustomStyle && !dv.LocalTheme.VisualEquals(liveDock.LocalTheme)) return true;
            if (Math.Abs(dv.CornerRadius - liveDock.CornerRadius) > 0.25) return true;
            if (Math.Abs(dv.Width - liveDock.Width) > 0.5) return true;
            if (dv.WaterReflection != liveDock.WaterReflection) return true;
            if (!string.Equals(dv.ReflectionQuality ?? "medium", liveDock.ReflectionQuality ?? "medium", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public bool IsFestivalDirty(GlassDeskConfig liveCfg)
        {
            if (liveCfg == null) return false;
            FestivalSettings liveFest = liveCfg.Festival ?? FestivalSettings.CreateDefault();
            return !Festival.ContentEquals(liveFest);
        }

        public int CountDirtyItems(GlassDeskConfig liveCfg)
        {
            if (liveCfg == null) return 0;
            int n = 0;
            if (liveCfg.GlobalTheme != null)
            {
                if (!GlobalTheme.VisualEquals(liveCfg.GlobalTheme)) n++;
                if (GlobalTheme.SyncAll != liveCfg.GlobalTheme.SyncAll) n++;
                if (GlobalTheme.SyncTaskbar != liveCfg.GlobalTheme.SyncTaskbar) n++;
            }
            if (IsFileBoxDirty(liveCfg) && !GlobalTheme.SyncAll) n++;
            if (liveCfg.Docks != null)
            {
                for (int i = 0; i < liveCfg.Docks.Count; i++)
                {
                    if (IsDockDirty(liveCfg.Docks[i])) n++;
                }
            }
            if (IsFestivalDirty(liveCfg)) n++;
            if (!Typography.Same(liveCfg.Typography)) n++;
            if (OverwriteIndependentOnGlobalApply && GetIndependentWidgetNames(liveCfg).Count > 0) n++;
            return n;
        }

        public bool HasDirtyChanges(GlassDeskConfig liveCfg)
        {
            return CountDirtyItems(liveCfg) > 0;
        }

        public List<string> GetIndependentWidgetNames(GlassDeskConfig liveCfg)
        {
            List<string> names = new List<string>();
            if (liveCfg == null) return names;
            if (liveCfg.Docks != null)
            {
                for (int i = 0; i < liveCfg.Docks.Count; i++)
                {
                    DockSettings d = liveCfg.Docks[i];
                    if (d == null) continue;
                    DockVisualDraft dv;
                    bool isCustom = Docks.TryGetValue(d.Id, out dv) ? dv.UseCustomStyle : d.UseCustomStyle;
                    if (isCustom)
                    {
                        names.Add(string.IsNullOrEmpty(d.Name) ? L.F("set_dock_fallback_name", i + 1) : d.Name);
                    }
                }
            }
            if (!GlobalTheme.SyncAll)
            {
                names.Add(L.T("set_grp_box_title"));
            }
            return names;
        }

        /// <summary>
        /// Commits pending draft changes strictly to liveCfg (pure data step, usable by both UI host and tests).
        /// Returns whether taskbar sync should run or restore.
        /// </summary>
        public void ApplyToConfigData(GlassDeskConfig liveCfg, out bool shouldSyncTaskbar, out bool shouldRestoreTaskbar)
        {
            shouldSyncTaskbar = false;
            shouldRestoreTaskbar = false;
            if (liveCfg == null) return;

            bool prevSyncTb = (liveCfg.GlobalTheme != null && liveCfg.GlobalTheme.SyncTaskbar);
            bool globalVisualChanged = (liveCfg.GlobalTheme == null) || !GlobalTheme.VisualEquals(liveCfg.GlobalTheme);
            bool festChanged = IsFestivalDirty(liveCfg);
            bool overwriteAll = OverwriteIndependentOnGlobalApply;

            if (overwriteAll)
            {
                GlobalTheme.SyncAll = true;
            }

            liveCfg.Typography = Typography.Copy();
            liveCfg.GlobalTheme = GlobalTheme.Clone();

            if (liveCfg.Docks != null)
            {
                for (int i = 0; i < liveCfg.Docks.Count; i++)
                {
                    DockSettings d = liveCfg.Docks[i];
                    if (d == null) continue;
                    DockVisualDraft dv;
                    bool hasDv = Docks.TryGetValue(d.Id, out dv);

                    if (overwriteAll)
                    {
                        d.UseCustomStyle = false;
                        d.LocalTheme = GlobalTheme.Clone();
                        if (hasDv)
                        {
                            d.CornerRadius = dv.CornerRadius;
                            d.Width = dv.Width;
                            d.WaterReflection = dv.WaterReflection;
                            d.ReflectionQuality = dv.ReflectionQuality;
                        }
                    }
                    else if (hasDv)
                    {
                        d.UseCustomStyle = dv.UseCustomStyle;
                        d.LocalTheme = dv.UseCustomStyle ? dv.LocalTheme.Clone() : GlobalTheme.Clone();
                        d.CornerRadius = dv.CornerRadius;
                        d.Width = dv.Width;
                        d.WaterReflection = dv.WaterReflection;
                        d.ReflectionQuality = dv.ReflectionQuality;
                    }
                    else if (!d.UseCustomStyle)
                    {
                        d.LocalTheme = GlobalTheme.Clone();
                    }
                }
            }

            if (liveCfg.FileBox != null)
            {
                if (overwriteAll || GlobalTheme.SyncAll)
                {
                    liveCfg.FileBox.LocalTheme = GlobalTheme.Clone();
                }
                else
                {
                    liveCfg.FileBox.LocalTheme = FileBoxTheme.Clone();
                }
            }

            liveCfg.Festival = Festival.Clone();

            if (liveCfg.GlobalTheme.SyncTaskbar)
            {
                if (!prevSyncTb || globalVisualChanged || festChanged || overwriteAll)
                {
                    shouldSyncTaskbar = true;
                }
            }
            else if (prevSyncTb)
            {
                shouldRestoreTaskbar = true;
            }
        }

        public void ApplyToLive(GlassDeskHost host)
        {
            if (host == null || host.Config == null) return;
            GlassDeskConfig cfg = host.Config;
            bool syncTb, restoreTb;
            ApplyToConfigData(cfg, out syncTb, out restoreTb);

            TextStyles.Activate(cfg.Typography);
            FestivalEngine.ActiveSettings = cfg.Festival;
            ThemeEngine.ClearStyleCache();

            for (int i = 0; i < host.DockWins.Count; i++)
            {
                ConveyorWindow dw = host.DockWins[i];
                DockSettings dc = dw.DockCfg;
                if (Math.Abs(dw.Width - dc.Width) > 0.5)
                {
                    dw.SetDockWidth(dc.Width);
                }
                dw.ApplyReflectionSettings(dc.WaterReflection, dc.ReflectionQuality);
                dw.SetCornerRadius(dc.CornerRadius, false, false);
                dw.ApplyTheme(false);
            }
            if (host.BoxWin != null)
            {
                host.BoxWin.ApplyTheme(false);
            }
            host.RefreshTrayIconPublic();

            if (syncTb)
            {
                ThemeEngine.SyncTaskbarThemeAsync(cfg.GlobalTheme.Clone(), false);
            }
            else if (restoreTb)
            {
                ThemeEngine.RestoreTaskbarAsync(true);
            }

            ResetFromConfig(cfg);
        }
    }
}
