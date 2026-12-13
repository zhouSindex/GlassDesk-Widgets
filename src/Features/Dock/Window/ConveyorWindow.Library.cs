using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Win32;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;

namespace GlassDesk
{
    public partial class ConveyorWindow
    {
        private void UpdateLeftGripModeVisual()
        {
            if (_collapseDrawerBtn != null) _collapseDrawerBtn.Visibility = _dockCfg.DrawerMode ? Visibility.Visible : Visibility.Collapsed;
            if (_dragGrip != null)
            {
                _dragGrip.Cursor = Cursors.Hand;
                _dragGrip.ToolTip = (_dockCfg.DrawerMode || _dockCfg.Locked)
                    ? L.T("dock_grip_tip_locked")
                    : L.T("dock_grip_tip");
            }
            UpdateNineDotVisualState();
        }

        private void AnimateNineDotScale(double target)
        {
            if (_nineDotScale == null) return;
            DoubleAnimation ax = new DoubleAnimation(target, TimeSpan.FromMilliseconds(130)) { EasingFunction = SharedEaseOut };
            DoubleAnimation ay = new DoubleAnimation(target, TimeSpan.FromMilliseconds(130)) { EasingFunction = SharedEaseOut };
            RenderPerformance.ApplyAnimationFrameRate(ax);
            RenderPerformance.ApplyAnimationFrameRate(ay);
            _nineDotScale.BeginAnimation(ScaleTransform.ScaleXProperty, ax);
            _nineDotScale.BeginAnimation(ScaleTransform.ScaleYProperty, ay);
        }

        private void UpdateNineDotSlotLayout()
        {
            if (_nineDotBtn == null) return;
            bool hideNames = (_dockCfg != null && _dockCfg.HideAppNames);
            bool showRefl = RenderPerformance.IsReflectionVisibleForDock(EffectiveVisualDock);
            double sc = EffectiveScale;
            double iconPx = Math.Round((hideNames ? 46.0 : 40.0) * sc);
            double cornerPx = Math.Max(4.0, Math.Round((hideNames ? 12.5 : 11.0) * sc, 1));
            double dotSz = Math.Max(2.2, Math.Round((hideNames ? 5.2 : 4.6) * sc, 2));
            double dotPitch = Math.Max(3.6, Math.Round((hideNames ? 8.1 : 7.2) * sc, 2));
            double gridSz = dotPitch * 2.0 + dotSz;

            _nineDotBtn.Width = iconPx;
            _nineDotBtn.Height = iconPx;
            _nineDotBtn.CornerRadius = new CornerRadius(cornerPx);
            _nineDotBtn.BorderThickness = new Thickness(Math.Max(0.8, Math.Round(1.2 * sc, 2)));
            _nineDotBtn.Margin = hideNames
                ? (showRefl ? new Thickness(0, Math.Round(3.0 * sc), 0, 0) : new Thickness(0))
                : (showRefl ? new Thickness(0, Math.Round(3.0 * sc), 0, 0) : new Thickness(0, Math.Round(4.0 * sc), 0, Math.Round(3.0 * sc)));

            if (_nineDotSlotHighlight != null)
            {
                _nineDotSlotHighlight.CornerRadius = new CornerRadius(Math.Round(12.0 * sc));
                _nineDotSlotHighlight.Margin = new Thickness(Math.Round(4.0 * sc), Math.Round(6.0 * sc), Math.Round(8.0 * sc), Math.Round(6.0 * sc));
            }
            if (_nineDotGrid != null)
            {
                _nineDotGrid.Width = gridSz;
                _nineDotGrid.Height = gridSz;
            }
            for (int r = 0; r < 3; r++)
            {
                for (int c = 0; c < 3; c++)
                {
                    int idx = r * 3 + c;
                    if (_nineDotCells[idx] != null)
                    {
                        _nineDotCells[idx].Width = dotSz;
                        _nineDotCells[idx].Height = dotSz;
                        _nineDotCells[idx].CornerRadius = new CornerRadius(dotSz * 0.34);
                        _nineDotCells[idx].Margin = new Thickness(c * dotPitch, r * dotPitch, 0, 0);
                    }
                    if (_nineDotReflCells[idx] != null)
                    {
                        _nineDotReflCells[idx].Width = dotSz;
                        _nineDotReflCells[idx].Height = dotSz;
                        _nineDotReflCells[idx].CornerRadius = new CornerRadius(dotSz * 0.34);
                        _nineDotReflCells[idx].Margin = new Thickness(c * dotPitch, r * dotPitch, 0, 0);
                    }
                }
            }

            if (_nineDotReflBox != null)
            {
                _nineDotReflBox.Width = iconPx + Math.Round(4.0 * sc);
                _nineDotReflBox.Height = ScaledReflectionVisualHeight;
                _nineDotReflBox.Margin = hideNames ? new Thickness(0, -1, 0, 0) : new Thickness(0, -1, 0, 1);
                _nineDotReflBox.Visibility = showRefl ? Visibility.Visible : Visibility.Collapsed;
            }
            if (_nineDotReflTile != null)
            {
                _nineDotReflTile.Width = iconPx;
                _nineDotReflTile.Height = iconPx;
                _nineDotReflTile.CornerRadius = new CornerRadius(cornerPx);
                Grid rg = _nineDotReflTile.Child as Grid;
                if (rg != null) { rg.Width = gridSz; rg.Height = gridSz; }
            }
            if (_nineDotWaterLine != null)
            {
                _nineDotWaterLine.Width = Math.Round(iconPx * 0.88);
            }
            if (_nineDotLabel != null)
            {
                _nineDotLabel.Text = L.T("dock_all_apps");
                _nineDotLabel.FontSize = Math.Max(9.0, Math.Round(11.2 * sc, 1));
                _nineDotLabel.FontFamily = L.GetUiFontFamily();
                _nineDotLabel.MaxWidth = SlotPitch - Math.Round(10.0 * sc);
                _nineDotLabel.Visibility = hideNames ? Visibility.Collapsed : Visibility.Visible;
            }
            if (_nineDotDivider != null)
            {
                _nineDotDivider.Height = Math.Max(22.0, CurrentDockHeight - Math.Round(36.0 * sc));
            }
        }

        private void UpdateNineDotVisualState()
        {
            if (_nineDotBtn == null) return;
            MediaBrush dotBrush;
            if (_isAllIconsPopupOpen)
            {
                _nineDotBtn.Background = NineDotActiveBg;
                _nineDotBtn.BorderBrush = NineDotActiveBorder;
                dotBrush = MediaBrushes.White;
            }
            else if (_nineDotHovered)
            {
                _nineDotBtn.Background = BtnHoverBg;
                _nineDotBtn.BorderBrush = SettingsHoverBorder;
                dotBrush = _currentPrimaryTextBrush;
            }
            else
            {
                _nineDotBtn.Background = _btnRestBg;
                _nineDotBtn.BorderBrush = _btnRestBorder;
                dotBrush = _currentPrimaryTextBrush;
            }
            if (_nineDotSlotHighlight != null)
            {
                bool useStarry = _nineDotHovered && FollowsFestival && (StarryThemeRenderer.IsStarryActive() || OceanTheme.Active);
                bool useBtth = _nineDotHovered && FollowsFestival && FestivalEngine.IsBtthActive();
                if (_nineDotStarryHover != null)
                {
                    _nineDotStarryHover.SetState(useStarry, StarryThemeRenderer.IsCurrentDay(), false);
                }
                if (_nineDotBtthHover != null)
                {
                    FestivalSettings fset = FestivalEngine.EffectiveSettings;
                    bool redM = (fset != null && fset.ReducedFlashMode);
                    _nineDotBtthHover.SetActive(useBtth, redM);
                }
                _nineDotSlotHighlight.Background = (_nineDotHovered && !useStarry && !useBtth) ? SlotHoverBg : SlotRestBg;
                _nineDotSlotHighlight.BorderBrush = (_nineDotHovered && !useStarry && !useBtth) ? SlotHoverBorder : SlotRestBg;
            }
            if (_nineDotReflTile != null)
            {
                _nineDotReflTile.Background = _nineDotBtn.Background;
                _nineDotReflTile.BorderBrush = _nineDotBtn.BorderBrush;
            }
            for (int i = 0; i < _nineDotCells.Length; i++)
            {
                if (_nineDotCells[i] != null) _nineDotCells[i].Background = dotBrush;
                if (_nineDotReflCells[i] != null) _nineDotReflCells[i].Background = dotBrush;
            }
        }

        public void ToggleAllIconsPopup()
        {
            if (FollowsFestival && FestivalEngine.IsBtthActive() && _nineDotBtthHover != null)
            {
                _nineDotBtthHover.TriggerClickBurst();
            }
            if (_allIconsPopup != null && _allIconsPopup.IsPopupOpenOrOpening)
            {
                _allIconsPopup.Dismiss(true);
                return;
            }
            if (_allIconsPopup == null)
            {
                _allIconsPopup = new AllIconsPopupWindow(this);
            }
            _allIconsPopup.OpenForDock();
        }

        public void DismissAllIconsPopup(bool animated)
        {
            if (_allIconsPopup != null && (_allIconsPopup.IsPopupOpenOrOpening || _allIconsPopup.IsVisible))
            {
                _allIconsPopup.Dismiss(animated);
            }
        }

        internal ThemeSettings GetActiveThemeForPopup()
        {
            return ActiveTheme;
        }

        internal bool FollowsFestivalForPopup
        {
            get { return FollowsFestival; }
        }

        internal void GetMonitorDpiPublic(out double dpiX, out double dpiY)
        {
            GetMonitorDpi(out dpiX, out dpiY);
        }

        internal void OnAllIconsPopupStateChanged(bool isOpen)
        {
            _isAllIconsPopupOpen = isOpen;
            UpdateNineDotVisualState();
        }

        internal void LaunchItemFromPopup(DockItemConfig item)
        {
            LaunchItem(item);
        }

        internal void RestoreSingleItemFromPopup(DockItemConfig item)
        {
            if (item == null) return;
            string actualPath;
            if (AppDataStore.RestoreShortcutToDesktop(item, out actualPath))
            {
                DockShortcuts.KeepVisible(_config, item);
                AppDataStore.Save(_config);
                _host.SyncWatchdogState();
                DesktopIconPositioner.RestorePositionsOnDesktop(
                    new List<DockItemConfig> { item },
                    new List<string> { actualPath });
            }
            else
            {
                MessageBox.Show(L.F("rec_err_fmt", item.LastRestoreError ?? ""), L.T("msg_warn_title"),
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private bool TryRestoreBeforeRemove(DockItemConfig item)
        {
            if (item == null || !item.CanOperate) return false;
            if (!item.IsFileSystem || !item.RemovedFromDesktop || DockShortcuts.HasOtherOwner(_config, item, null)) return true;
            string actualPath;
            if (AppDataStore.RestoreShortcutToDesktop(item, out actualPath))
            {
                DesktopIconPositioner.RestorePositionsOnDesktop(
                    new List<DockItemConfig> { item },
                    new List<string> { actualPath });
                return true;
            }
            MessageBox.Show(
                L.F("restore_fail_keep_msg", item.DisplayName ?? ""),
                L.T("msg_warn_title"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return false;
        }

        internal void RemoveSingleItemFromPopup(DockItemConfig item)
        {
            if (item == null) return;
            if (SystemItems.Known(item.Kind)) { SetSystemItem(item.Kind, false); return; }
            if (!TryRestoreBeforeRemove(item)) return;
            if (item.IsFileSystem && !_dockCfg.ExcludedShortcutNames.Contains(item.DisplayName))
            {
                _dockCfg.ExcludedShortcutNames.Add(item.DisplayName);
            }
            _dockCfg.Items.Remove(item);
            AppDataStore.Save(_config);
            RebuildTrackPreservingScroll();
        }

        internal void BrowseAndAddItemFromPopup()
        {
            BrowseAndAddItem();
        }

        internal void OnItemsReorderedFromPopup()
        {
            AppDataStore.SaveDeferred(_config, 200);
            RebuildTrackPreservingScroll();
        }

        internal void AddDroppedFilesFromPopup(string[] files)
        {
            if (files == null || files.Length == 0) return;
            var result = DockShortcuts.Import(_config, _dockCfg, files, true, false, null);
            result.Notify();
            if (result.Changed)
            {
                _host.SyncWatchdogState();
                RebuildTrackPreservingScroll();
                if (_allIconsPopup != null) _allIconsPopup.RefreshIfOpen();
            }
        }

        private void BrowseAndAddItem()
        {
            _isModalDialogOpen = true;
            try
            {
                OpenFileDialog dlg = new OpenFileDialog
                {
                    Title = L.T("dlg_browse_app_title"),
                    Filter = L.T("dlg_browse_app_filter"),
                    DereferenceLinks = false,
                    Multiselect = true
                };
                if (dlg.ShowDialog() == true) AddDroppedFilesFromPopup(dlg.FileNames);
            }
            finally
            {
                _isModalDialogOpen = false;
            }
        }
    }
}
