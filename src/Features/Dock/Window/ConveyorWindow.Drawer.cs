using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace GlassDesk
{
    public partial class ConveyorWindow
    {
        private double GetDrawerExpandedTop(Rect wa)
        {
            string festKey = FollowsFestival ? FestivalEngine.GetCurrentActiveKey() : "none";
            bool hasFest = !string.Equals(festKey, "none", StringComparison.OrdinalIgnoreCase);
            return wa.Top + (hasFest ? 34.0 : 10.0);
        }

        private void GetMonitorDpi(out double dpiX, out double dpiY)
        {
            dpiX = 1.0;
            dpiY = 1.0;
            PresentationSource ps = PresentationSource.FromVisual(this);
            if (ps == null && _drawerHandle != null) ps = PresentationSource.FromVisual(_drawerHandle);
            if (ps != null && ps.CompositionTarget != null)
            {
                dpiX = ps.CompositionTarget.TransformToDevice.M11;
                dpiY = ps.CompositionTarget.TransformToDevice.M22;
                return;
            }
            try
            {
                using (System.Drawing.Graphics g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero))
                {
                    dpiX = g.DpiX / 96.0;
                    dpiY = g.DpiY / 96.0;
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "ConveyorWindow"); }
        }

        private void EnsureDrawerRuntimeStarted()
        {
            if (!_stopwatch.IsRunning)
            {
                _stopwatch.Start();
                _lastFrameTime = _stopwatch.Elapsed.TotalSeconds;
            }
            if (_drawerHandle == null)
            {
                _drawerHandle = new ConveyorDrawerHandleWindow(this);
                _drawerHandle.ApplyTheme(ThemeEngine.Resolve(ActiveTheme, FollowsFestival));
                _drawerHandle.ApplyPinMode(_dockCfg.PinToDesktop);
            }
            if (_edgeMonitorTimer == null)
            {
                _edgeMonitorTimer = new DispatcherTimer();
                _edgeMonitorTimer.Interval = TimeSpan.FromMilliseconds(50);
                _edgeMonitorTimer.Tick += OnTopEdgeMonitorTick;
            }
        }

        public void SetExternalDialogGuard(bool active)
        {
            _isModalDialogOpen = active;
        }

        public void StartInDrawerCollapsed()
        {
            EnsureDrawerRuntimeStarted();
            Rect wa = SystemParameters.WorkArea;
            Height = CurrentDockHeight;
            Width = _dockCfg.Width;
            Left = Math.Round(wa.Left + (wa.Width - Width) * 0.5);
            Top = wa.Top - Height;
            Opacity = 0.0;
            _drawerExpanded = false;
            _drawerAnimating = false;
            _drawerSlideProgress = 0.0;
            _drawerSlideTarget = 0.0;
            _drawerHandle.ConfigurePosition(wa);
            _drawerHandle.ApplyTheme(ThemeEngine.Resolve(ActiveTheme, FollowsFestival));
            _drawerHandle.ApplyPinMode(_dockCfg.PinToDesktop);
            _drawerHandle.HideImmediately();
            if (_frameDecor != null) _frameDecor.HideDecor();
            DismissAllIconsPopup(false);
            UpdateLeftGripModeVisual();
            UpdateRenderingLoopState();
            _edgeMonitorTimer.Start();
        }

        public void SetDrawerMode(bool enableDrawer, bool expandNow)
        {
            DismissAllIconsPopup(false);
            _dockCfg.DrawerMode = enableDrawer;
            AppDataStore.Save(_config);
            UpdateLeftGripModeVisual();

            if (enableDrawer)
            {
                EnsureDrawerRuntimeStarted();
                Rect wa = SystemParameters.WorkArea;
                Height = CurrentDockHeight;
                Width = _dockCfg.Width;
                Left = Math.Round(wa.Left + (wa.Width - Width) * 0.5);
                _drawerHandle.ConfigurePosition(wa);
                _drawerHandle.ApplyTheme(ThemeEngine.Resolve(ActiveTheme, FollowsFestival));
                _drawerHandle.ApplyPinMode(_dockCfg.PinToDesktop);
                _drawerHandle.HideImmediately();

                if (!_dockCfg.Visible)
                {
                    _edgeMonitorTimer.Stop();
                    _drawerExpanded = false;
                    _drawerAnimating = false;
                    Hide();
                    if (_frameDecor != null) _frameDecor.HideDecor();
                    return;
                }

                _edgeMonitorTimer.Start();
                if (expandNow)
                {
                    ExpandDrawer(true, false);
                }
                else
                {
                    _drawerExpanded = false;
                    _drawerAnimating = false;
                    _drawerSlideProgress = 0.0;
                    _drawerSlideTarget = 0.0;
                    Opacity = 0.0;
                    Hide();
                    if (_frameDecor != null) _frameDecor.HideDecor();
                }
            }
            else
            {
                if (_edgeMonitorTimer != null) _edgeMonitorTimer.Stop();
                if (_drawerHandle != null) _drawerHandle.HideImmediately();
                _drawerExpanded = false;
                _drawerAnimating = false;
                _drawerSlideProgress = 1.0;
                _drawerSlideTarget = 1.0;
                _openedByFileDrag = false;
                Opacity = 1.0;
                Height = CurrentDockHeight;
                Width = _dockCfg.Width;
                PositionWindow();
                if (_dockCfg.Visible)
                {
                    Show();
                    ApplyTheme();
                    ApplyPinMode();
                }
                UpdateRenderingLoopState();
            }
        }

        public void SetVisibleByHost(bool visible)
        {
            if (visible)
            {
                if (_dockCfg.DrawerMode)
                {
                    SetDrawerMode(true, true);
                }
                else
                {
                    Opacity = 1.0;
                    Show();
                    ApplyTheme();
                    ApplyPinMode();
                    UpdateRenderingLoopState();
                }
            }
            else
            {
                DismissAllIconsPopup(false);
                if (_edgeMonitorTimer != null) _edgeMonitorTimer.Stop();
                if (_drawerHandle != null) _drawerHandle.HideImmediately();
                _drawerExpanded = false;
                _drawerAnimating = false;
                _openedByFileDrag = false;
                Hide();
                if (_frameDecor != null) _frameDecor.HideDecor();
                UpdateRenderingLoopState();
            }
        }

        public void ExpandDrawer(bool activateWindow, bool openedByFileDrag)
        {
            if (!_dockCfg.DrawerMode || !_dockCfg.Visible) return;
            EnsureDrawerRuntimeStarted();

            if (_drawerHandle != null) _drawerHandle.HideImmediately();

            Rect wa = SystemParameters.WorkArea;
            Height = CurrentDockHeight;
            Width = _dockCfg.Width;
            Left = Math.Round(wa.Left + (wa.Width - Width) * 0.5);

            _openedByFileDrag = openedByFileDrag;
            _dragReleaseOutsideTicks = 0;
            _edgeDragHoldTicks = 0;
            _drawerOpenedAt = _stopwatch.Elapsed.TotalSeconds;

            if (!IsVisible)
            {
                _drawerSlideProgress = 0.0;
                Top = wa.Top - Height;
                Opacity = 0.0;
                Show();
                ApplyTheme();
                ApplyPinMode();
            }
            else
            {
                ApplyTheme();
                ApplyPinMode();
            }

            _drawerExpanded = true;
            _drawerSlideTarget = 1.0;
            _drawerAnimating = true;
            _lastFrameTime = _stopwatch.Elapsed.TotalSeconds;
            UpdateRenderingLoopState();

            if (activateWindow)
            {
                try { Activate(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "ConveyorWindow"); }
            }
        }

        public void CollapseDrawer()
        {
            DismissAllIconsPopup(false);
            if (!_dockCfg.DrawerMode) return;
            if (!_drawerExpanded && !_drawerAnimating) return;
            _drawerExpanded = false;
            _openedByFileDrag = false;
            _drawerSlideTarget = 0.0;
            _drawerAnimating = true;
            _lastFrameTime = _stopwatch.Elapsed.TotalSeconds;
            UpdateRenderingLoopState();
        }

        public void ShowContextMenuFromHandle()
        {
            ShowContextMenu(null);
        }

        private void OnWindowDeactivated(object sender, EventArgs e)
        {
            if (!_dockCfg.DrawerMode || !_drawerExpanded) return;
            if (_isContextMenuOpen || _isModalDialogOpen || _isReorderingIcon || _isResizingWidth || _inLivePreview || _inLiveBorderPreview || _isAllIconsPopupOpen) return;
            if (_allIconsPopup != null && (_allIconsPopup.IsPopupOpenOrOpening || (RenderPerformance.NowSeconds - _allIconsPopup.LastClosedAtSeconds) < 0.2)) return;
            if ((_stopwatch.Elapsed.TotalSeconds - _drawerOpenedAt) < 0.25) return;
            CollapseDrawer();
        }

        private void OnTopEdgeMonitorTick(object sender, EventArgs e)
        {
            if (!_dockCfg.DrawerMode || !_dockCfg.Visible) return;
            if (_isFullscreenSuppressed && !_drawerExpanded) return;

            NativeMethods.WIN32_POINT pt;
            if (!NativeMethods.GetCursorPos(out pt)) return;

            double dpiX, dpiY;
            GetMonitorDpi(out dpiX, out dpiY);
            double dipX = pt.X / dpiX;
            double dipY = pt.Y / dpiY;

            Rect wa = SystemParameters.WorkArea;
            bool lmbDown = NativeMethods.IsMouseButtonDown(0x01);
            bool rmbDown = NativeMethods.IsMouseButtonDown(0x02);

            if (_drawerExpanded)
            {
                bool inPopup = (_allIconsPopup != null && _allIconsPopup.ContainsDipPoint(dipX, dipY));
                bool outside = !inPopup && (dipX < Left || dipX > Left + Width || dipY < Top - 38.0 || dipY > Top + Height);
                bool anyBtn = lmbDown || rmbDown;

                if (!_isContextMenuOpen && !_isModalDialogOpen && !_isReorderingIcon && !_isResizingWidth && !_inLivePreview && !_inLiveBorderPreview && !_isAllIconsPopupOpen &&
                    (_stopwatch.Elapsed.TotalSeconds - _drawerOpenedAt) > 0.25)
                {
                    if (outside && anyBtn && !_wasMouseBtnDownOutside)
                    {
                        CollapseDrawer();
                    }
                    else if (_openedByFileDrag && !lmbDown && outside)
                    {
                        _dragReleaseOutsideTicks++;
                        if (_dragReleaseOutsideTicks >= 6)
                        {
                            CollapseDrawer();
                        }
                    }
                    else
                    {
                        _dragReleaseOutsideTicks = 0;
                    }
                }
                _wasMouseBtnDownOutside = outside && anyBtn;
                return;
            }

            _wasMouseBtnDownOutside = false;
            if (_drawerAnimating) return;

            double bandHalfW = Math.Max(Width * 0.36, 180.0);
            double centerX = wa.Left + wa.Width * 0.5;
            bool inHorizBand = (dipX >= centerX - bandHalfW && dipX <= centerX + bandHalfW);
            double distFromTop = dipY - wa.Top;
            IntPtr handleHwnd = (_drawerHandle != null) ? _drawerHandle.Handle : IntPtr.Zero;
            bool layerAllowed = !_dockCfg.PinToDesktop || NativeMethods.IsPointOnDesktopOrWindows(pt, _hwnd, handleHwnd);

            if (layerAllowed && inHorizBand && distFromTop >= -4.0)
            {
                if (lmbDown && distFromTop <= 14.0)
                {
                    _edgeDragHoldTicks++;
                    if (_edgeDragHoldTicks >= 3)
                    {
                        _edgeDragHoldTicks = 0;
                        ExpandDrawer(false, true);
                    }
                    return;
                }
                else
                {
                    _edgeDragHoldTicks = 0;
                }

                if (!lmbDown && distFromTop <= 24.0)
                {
                    if (_drawerHandle != null)
                    {
                        _drawerHandle.ConfigurePosition(wa);
                        _drawerHandle.SlideOutHandle();
                    }
                    return;
                }
            }
            else
            {
                _edgeDragHoldTicks = 0;
            }

            if (_drawerHandle != null && _drawerHandle.IsHandleShown && !_isContextMenuOpen)
            {
                if (!inHorizBand || distFromTop > 54.0 || !layerAllowed)
                {
                    _drawerHandle.SlideInHandle();
                }
            }
        }
    }
}
