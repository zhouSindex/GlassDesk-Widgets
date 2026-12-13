using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace GlassDesk
{
    public partial class ConveyorWindow
    {
        public double CurrentDockHeightPublic
        {
            get { return CurrentDockHeight; }
        }

        private double CurrentDockHeight
        {
            get
            {
                bool effRefl = RenderPerformance.IsReflectionVisibleForDock(EffectiveVisualDock);
                double baseH;
                if (_dockCfg != null && _dockCfg.HideAppNames)
                {
                    baseH = effRefl ? 94.0 : 74.0;
                }
                else
                {
                    baseH = effRefl ? ReflectionDockHeight : BaseDockHeight;
                }
                return Math.Max(48.0, Math.Round(baseH * EffectiveScale));
            }
        }

        public int ComputeAdaptiveScaleForCurrentScreen()
        {
            Rect wa;
            try
            {
                wa = IsLoaded
                    ? DisplayPositionHelper.GetWorkAreaForRectDip(Left, Top, Width, Height, this)
                    : NativeMethods.GetPrimaryWorkAreaDip(this);
            }
            catch
            {
                wa = SystemParameters.WorkArea;
            }
            return DisplayPositionHelper.ComputeAdaptiveDockScalePercent(wa);
        }

        public void RefreshAdaptiveScaleIfNeeded()
        {
            if (_dockCfg == null) return;
            int nextAuto = ComputeAdaptiveScaleForCurrentScreen();
            bool changed = (nextAuto != _cachedAdaptiveScalePercent);
            _cachedAdaptiveScalePercent = nextAuto;
            if (changed && _dockCfg.AutoScaleToScreen)
            {
                ApplyScaleVisuals(false);
            }
        }

        public void SetScaleSettings(bool autoScale, int scalePercent, bool fastDraft)
        {
            if (_dockCfg == null) return;
            _dockCfg.AutoScaleToScreen = autoScale;
            _dockCfg.ScalePercent = Math.Max(60, Math.Min(150, scalePercent));
            _cachedAdaptiveScalePercent = ComputeAdaptiveScaleForCurrentScreen();
            ApplyScaleVisuals(fastDraft);
            if (!fastDraft) AppDataStore.SaveDeferred(_config, 180);
        }

        private void ApplyScaleVisuals(bool fastDraft)
        {
            double sc = EffectiveScale;
            double oldH = Height;
            double newH = CurrentDockHeight;
            Height = newH;
            if (IsLoaded && !_dockCfg.DrawerMode && Math.Abs(newH - oldH) > 0.5)
            {
                // Keep bottom-anchored or center-anchored cleanly inside work area when height changes
                Rect wa = DisplayPositionHelper.GetWorkAreaForRectDip(Left, Top, Width, newH, this);
                if (Top + newH > wa.Bottom)
                {
                    Top = Math.Max(wa.Top, wa.Bottom - newH);
                    _dockCfg.Top = Top;
                }
            }
            double btnScale = Math.Max(0.82, Math.Min(1.25, sc));
            double btnSz = Math.Round(23.0 * btnScale);
            if (_settingsBtn != null)
            {
                _settingsBtn.Width = btnSz;
                _settingsBtn.Height = btnSz;
                _settingsBtn.CornerRadius = new CornerRadius(btnSz * 0.5);
            }
            if (_collapseDrawerBtn != null)
            {
                _collapseDrawerBtn.Width = btnSz;
                _collapseDrawerBtn.Height = btnSz;
                _collapseDrawerBtn.CornerRadius = new CornerRadius(btnSz * 0.5);
                _collapseDrawerBtn.Margin = new Thickness(0, 5, Math.Round(btnSz + 11.0), 0);
            }
            // Keep left 9-grid Launchpad column and icon proportionally scaled in real time (even during fastDraft drag!)
            if (_leftGripCol != null)
            {
                double visualR = EffectiveCornerRadius;
                bool isSideless = (ActiveTheme != null && string.Equals(ActiveTheme.BorderMode, "sideless", StringComparison.OrdinalIgnoreCase));
                double extraLeft = isSideless ? 8.0 : Math.Max(4.0, Math.Round(visualR * 0.34));
                _leftGripCol.Width = new GridLength(Math.Round(SlotPitch + extraLeft));
            }
            UpdateNineDotSlotLayout();
            if (!fastDraft)
            {
                RebuildTrackPreservingScroll();
                ApplyTheme(false);
                SyncFrameDecor();
            }
            else
            {
                RebuildTrackPreservingScroll();
                SyncFrameDecor();
            }
        }

        public void SetHideAppNames(bool hide)
        {
            if (_dockCfg.HideAppNames == hide) return;
            _dockCfg.HideAppNames = hide;
            AppDataStore.SaveDeferred(_config, 200);
            Height = CurrentDockHeight;
            RebuildTrackPreservingScroll();
            ApplyTheme(false);
            if (_allIconsPopup != null && _allIconsPopup.IsPopupOpenOrOpening)
            {
                _allIconsPopup.RefreshIfOpen();
            }
        }

        public void EnsureVisibleOnConnectedMonitors(bool forcePrimary)
        {
            if (_dockCfg == null) return;
            RefreshAdaptiveScaleIfNeeded();
            if (_dockCfg.DrawerMode)
            {
                Rect wa = NativeMethods.GetPrimaryWorkAreaDip(this);
                double maxW = Math.Max(300.0, wa.Width - 24.0);
                if (Width > maxW)
                {
                    Width = Math.Round(maxW);
                    _dockCfg.Width = Width;
                    RebuildTrackPreservingScroll();
                }
                Left = Math.Round(wa.Left + (wa.Width - Width) * 0.5);
                if (_drawerExpanded && IsVisible)
                {
                    Top = GetDrawerExpandedTop(wa);
                    SyncFrameDecor();
                }
                if (_drawerHandle != null)
                {
                    _drawerHandle.ConfigurePosition(wa);
                }
                return;
            }

            if (forcePrimary)
            {
                Rect pri = NativeMethods.GetPrimaryWorkAreaDip(this);
                double maxW = Math.Max(300.0, pri.Width - 24.0);
                if (Width > maxW)
                {
                    Width = Math.Round(maxW);
                    _dockCfg.Width = Width;
                    RebuildTrackPreservingScroll();
                }
                Left = Math.Round(pri.Left + Math.Max(0.0, (pri.Width - Width) * 0.5));
                Top = Math.Round(Math.Max(pri.Top + 14.0, Math.Min(pri.Bottom - Height - 14.0, Top)));
                if (Top < pri.Top || Top + Height > pri.Bottom) Top = pri.Top + 34.0;
                _dockCfg.Left = Left;
                _dockCfg.Top = Top;
                AppDataStore.SaveDeferred(_config, 200);
                SyncFrameDecor();
                return;
            }

            Rect clamped = NativeMethods.ClampRectToConnectedWorkArea(Left, Top, Width, Height, this, 80.0);
            bool sizeChanged = Math.Abs(clamped.Width - Width) > 2.0 && clamped.Width >= 300.0;
            bool posChanged = Math.Abs(clamped.Left - Left) > 1.0 || Math.Abs(clamped.Top - Top) > 1.0;
            if (sizeChanged)
            {
                Width = Math.Round(clamped.Width);
                _dockCfg.Width = Width;
                RebuildTrackPreservingScroll();
            }
            if (posChanged)
            {
                Left = clamped.Left;
                Top = clamped.Top;
                _dockCfg.Left = Left;
                _dockCfg.Top = Top;
                AppDataStore.SaveDeferred(_config, 250);
                SyncFrameDecor();
            }
        }

        private Border CreateEdgeResizeHandle(bool isLeft)
        {
            Border edge = new Border
            {
                Width = 9,
                Background = EdgeHitBrush,
                HorizontalAlignment = isLeft ? HorizontalAlignment.Left : HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Stretch,
                Cursor = Cursors.SizeWE,
                ToolTip = L.T("dock_resize_tip")
            };
            edge.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev)
            {
                NativeMethods.WIN32_POINT pt;
                if (!NativeMethods.GetCursorPos(out pt)) return;
                DismissAllIconsPopup(false);
                double dpiX, dpiY;
                GetMonitorDpi(out dpiX, out dpiY);
                _isResizingWidth = true;
                _resizeIsLeft = isLeft;
                _resizeStartDipX = pt.X / dpiX;
                _resizeOrigLeft = Left;
                _resizeOrigWidth = Width;
                // Temporarily disable DWM rectangular blur-behind during resize to prevent Win11 rubber-band lag
                if (_hwnd != IntPtr.Zero)
                {
                    NativeMethods.ApplyBlurEffect(_hwnd, NativeMethods.AccentState.ACCENT_DISABLED, 0x00000000, false, NativeMethods.DWMWA_COLOR_NONE);
                }
                edge.CaptureMouse();
                ev.Handled = true;
            };
            edge.MouseMove += delegate(object s, MouseEventArgs ev)
            {
                if (!_isResizingWidth || !edge.IsMouseCaptured) return;
                NativeMethods.WIN32_POINT pt;
                if (!NativeMethods.GetCursorPos(out pt)) return;
                double dpiX, dpiY;
                GetMonitorDpi(out dpiX, out dpiY);
                double curDipX = pt.X / dpiX;
                double delta = curDipX - _resizeStartDipX;

                Rect wa = SystemParameters.WorkArea;
                double minW = 300.0;
                double maxW = Math.Max(420.0, wa.Width - 40.0);

                double newW;
                double newL;
                if (_dockCfg.DrawerMode)
                {
                    newW = _resizeOrigWidth + (_resizeIsLeft ? -2.0 * delta : 2.0 * delta);
                    newW = Math.Max(minW, Math.Min(maxW, Math.Round(newW)));
                    newL = Math.Round(wa.Left + (wa.Width - newW) * 0.5);
                }
                else if (_resizeIsLeft)
                {
                    double rightAnchor = _resizeOrigLeft + _resizeOrigWidth;
                    newW = Math.Max(minW, Math.Min(maxW, Math.Round(_resizeOrigWidth - delta)));
                    newL = Math.Round(rightAnchor - newW);
                }
                else
                {
                    newW = Math.Max(minW, Math.Min(maxW, Math.Round(_resizeOrigWidth + delta)));
                    newL = _resizeOrigLeft;
                }

                if (Math.Abs(Width - newW) >= 1.0 || Math.Abs(Left - newL) >= 1.0)
                {
                    Width = newW;
                    Left = newL;
                    LayoutSlots();
                    // Existing frozen brush GPU-stretches smoothly during drag; full SDF/DWM crisp rebuild runs on release!
                    if (_frameDecor != null && _frameDecor.IsVisible)
                    {
                        _frameDecor.SyncPositionOnly(Left, Top, IsVisible, Opacity);
                    }
                }
                ev.Handled = true;
            };
            Action completeResize = delegate
            {
                if (!_isResizingWidth) return;
                _isResizingWidth = false;
                _dockCfg.Width = Math.Round(Width);
                if (!_dockCfg.DrawerMode) _dockCfg.Left = Left;
                AppDataStore.SaveDeferred(_config, 150);
                RebuildTrack();
                ApplyTheme(false);
                _host.NotifySettingsChanged();
            };
            edge.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                if (edge.IsMouseCaptured) edge.ReleaseMouseCapture();
                completeResize();
                ev.Handled = true;
            };
            edge.LostMouseCapture += delegate
            {
                completeResize();
            };
            return edge;
        }

        public void RefreshNameBadge()
        {
            Title = L.T("app_name") + " · " + (_dockCfg.Name ?? L.T("dock_title"));
            if (_nameBadgeText != null) _nameBadgeText.Text = _dockCfg.Name ?? L.T("dock_default_name");
            if (_nameBadgeBorder != null)
            {
                _nameBadgeBorder.Visibility = _dockCfg.ShowNameBadge ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        public void SetShowNameBadge(bool show)
        {
            _dockCfg.ShowNameBadge = show;
            AppDataStore.Save(_config);
            RefreshNameBadge();
        }

        private void PositionWindow()
        {
            Rect workArea = NativeMethods.GetPrimaryWorkAreaDip(this);
            if (_dockCfg.Left < -90000 || _dockCfg.Top < -90000)
            {
                double maxW = Math.Max(420.0, workArea.Width - 48.0);
                if (Width > maxW)
                {
                    Width = Math.Round(maxW);
                    _dockCfg.Width = Width;
                }
                if (_dockCfg.RelWorkX >= 0.0 && _dockCfg.RelWorkY >= 0.0)
                {
                    double rx, ry;
                    DisplayPositionHelper.RestoreFromRelative(_dockCfg.RelWorkX, _dockCfg.RelWorkY, Width, Height, workArea, out rx, out ry);
                    Left = Math.Round(rx);
                    Top = Math.Round(ry);
                }
                else
                {
                    Left = Math.Round(workArea.Left + (workArea.Width - Width) / 2.0);
                    Top = workArea.Top + 34.0;
                }
            }
            else
            {
                Rect clamped = NativeMethods.ClampRectToConnectedWorkArea(_dockCfg.Left, _dockCfg.Top, Width, Height, this, 80.0);
                Left = clamped.Left;
                Top = clamped.Top;
            }
        }

        public void ResetPositionToTopCenter()
        {
            if (_dockCfg.DrawerMode)
            {
                SetDrawerMode(false, false);
            }
            Rect workArea = SystemParameters.WorkArea;
            Left = Math.Round(workArea.Left + (workArea.Width - Width) / 2.0);
            Top = workArea.Top + 34.0;
            _dockCfg.Left = Left;
            _dockCfg.Top = Top;
            AppDataStore.Save(_config);
            SyncFrameDecor();
        }

        public void SetLocked(bool locked)
        {
            _dockCfg.Locked = locked;
            UpdateLeftGripModeVisual();
            AppDataStore.Save(_config);
        }

        public void SetDockWidthLive(double newWidth, bool isFinal)
        {
            double targetW = Math.Max(300.0, Math.Round(newWidth));
            double center = Left + Width / 2.0;
            bool prevResize = _isResizingWidth;
            if (!isFinal) _isResizingWidth = true;
            try
            {
                Width = targetW;
                if (_dockCfg.DrawerMode)
                {
                    Rect wa = SystemParameters.WorkArea;
                    Left = Math.Round(wa.Left + (wa.Width - Width) * 0.5);
                }
                else
                {
                    Left = Math.Round(center - Width / 2.0);
                    _dockCfg.Left = Left;
                }
                _dockCfg.Width = Width;
            }
            finally
            {
                _isResizingWidth = prevResize;
            }

            if (isFinal)
            {
                AppDataStore.SaveDeferred(_config, 250);
                RebuildTrack();
                ApplyTheme(false);
            }
            else
            {
                LayoutSlots();
                if (_allIconsPopup != null && _allIconsPopup.IsPopupOpenOrOpening)
                {
                    _allIconsPopup.RefreshIfOpen();
                }
            }
        }

        public void SetDockWidth(double newWidth)
        {
            SetDockWidthLive(newWidth, true);
        }
    }
}
