using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace GlassDesk
{
    public partial class FileBoxWindow
    {
        private void PositionWindow()
        {
            Rect workArea = NativeMethods.GetPrimaryWorkAreaDip(this);
            if (_boxCfg.Left < -90000 || _boxCfg.Top < -90000)
            {
                Left = workArea.Right - Width - 18.0;
                Top = workArea.Top + 14.0;
            }
            else
            {
                Rect clamped = NativeMethods.ClampRectToConnectedWorkArea(_boxCfg.Left, _boxCfg.Top, Width, Height, this, 64.0);
                Left = clamped.Left;
                Top = clamped.Top;
            }
        }

        public void SnapToTopRight()
        {
            if (_boxCfg.SidebarMode)
            {
                SetSidebarMode(false, _boxCfg.SidebarSide, false);
            }
            Rect workArea = SystemParameters.WorkArea;
            Left = workArea.Right - Width - 18.0;
            Top = workArea.Top + 14.0;
            _boxCfg.Left = Left;
            _boxCfg.Top = Top;
            AppDataStore.Save(_config);
        }

        private void ComputeSidebarGeometry(out Rect workArea, out double drawerHeight, out double drawerTop)
        {
            workArea = SystemParameters.WorkArea;
            drawerHeight = Math.Max(360.0, Math.Round(workArea.Height * 0.65));
            drawerTop = Math.Round(workArea.Top + (workArea.Height - drawerHeight) * 0.5);
        }

        private void GetMonitorDpi(out double dpiX, out double dpiY)
        {
            dpiX = 1.0;
            dpiY = 1.0;
            PresentationSource ps = PresentationSource.FromVisual(this);
            if (ps == null && _sidebarHandle != null) ps = PresentationSource.FromVisual(_sidebarHandle);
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
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "FileBoxWindow"); }
        }

        private void EnsureSidebarRuntimeStarted()
        {
            if (!_stopwatch.IsRunning)
            {
                _stopwatch.Start();
                _lastFrameTime = _stopwatch.Elapsed.TotalSeconds;
            }
            if (_sidebarHandle == null)
            {
                _sidebarHandle = new SidebarHandleWindow(this);
                _sidebarHandle.ApplyTheme(ThemeEngine.Resolve(ActiveTheme));
                _sidebarHandle.ApplyPinMode(_boxCfg.PinToDesktop);
            }
            if (_edgeMonitorTimer == null)
            {
                _edgeMonitorTimer = new DispatcherTimer();
                _edgeMonitorTimer.Interval = TimeSpan.FromMilliseconds(50);
                _edgeMonitorTimer.Tick += OnEdgeMonitorTick;
            }
        }

        public void StartInSidebarCollapsed()
        {
            EnsureSidebarRuntimeStarted();
            Rect wa;
            double dh, dTop;
            ComputeSidebarGeometry(out wa, out dh, out dTop);
            Width = BoxWidth;
            Height = dh;
            Top = dTop;
            Left = IsRightSidebar ? wa.Right : (wa.Left - Width);
            Opacity = 0.0;
            _sidebarExpanded = false;
            _sidebarAnimating = false;
            _sidebarSlideProgress = 0.0;
            _sidebarSlideTarget = 0.0;
            _sidebarHandle.ConfigureSide(IsRightSidebar, wa, dTop, dh);
            _sidebarHandle.ApplyTheme(ThemeEngine.Resolve(ActiveTheme));
            _sidebarHandle.ApplyPinMode(_boxCfg.PinToDesktop);
            _sidebarHandle.HideImmediately();
            if (_frameDecor != null) _frameDecor.HideDecor();
            if (_collapseBtn != null) _collapseBtn.Visibility = Visibility.Visible;
            if (_collapseBtnText != null) _collapseBtnText.Text = IsRightSidebar ? "›" : "‹";
            if (_headerBar != null) _headerBar.Cursor = Cursors.Arrow;
            _edgeMonitorTimer.Start();
        }

        public void SetSidebarMode(bool enableSidebar, string side, bool expandNow)
        {
            _boxCfg.SidebarMode = enableSidebar;
            if (!string.IsNullOrEmpty(side)) _boxCfg.SidebarSide = side;
            AppDataStore.Save(_config);

            if (_collapseBtn != null) _collapseBtn.Visibility = enableSidebar ? Visibility.Visible : Visibility.Collapsed;
            if (_collapseBtnText != null) _collapseBtnText.Text = IsRightSidebar ? "›" : "‹";
            if (_headerBar != null) _headerBar.Cursor = (enableSidebar || _boxCfg.Locked) ? Cursors.Arrow : Cursors.SizeAll;

            if (enableSidebar)
            {
                EnsureSidebarRuntimeStarted();
                Rect wa;
                double dh, dTop;
                ComputeSidebarGeometry(out wa, out dh, out dTop);
                Width = BoxWidth;
                Height = dh;
                Top = dTop;
                _sidebarHandle.ConfigureSide(IsRightSidebar, wa, dTop, dh);
                _sidebarHandle.ApplyTheme(ThemeEngine.Resolve(ActiveTheme));
                _sidebarHandle.ApplyPinMode(_boxCfg.PinToDesktop);
                _sidebarHandle.HideImmediately();

                if (!_boxCfg.Visible)
                {
                    _edgeMonitorTimer.Stop();
                    _sidebarExpanded = false;
                    _sidebarAnimating = false;
                    Hide();
                    if (_frameDecor != null) _frameDecor.HideDecor();
                    return;
                }

                _edgeMonitorTimer.Start();
                if (expandNow)
                {
                    ExpandSidebar(true, false);
                }
                else
                {
                    _sidebarExpanded = false;
                    _sidebarAnimating = false;
                    _sidebarSlideProgress = 0.0;
                    _sidebarSlideTarget = 0.0;
                    Opacity = 0.0;
                    Hide();
                    if (_frameDecor != null) _frameDecor.HideDecor();
                }
            }
            else
            {
                if (_edgeMonitorTimer != null) _edgeMonitorTimer.Stop();
                if (_sidebarHandle != null) _sidebarHandle.HideImmediately();
                _sidebarExpanded = false;
                _sidebarAnimating = false;
                _sidebarSlideProgress = 1.0;
                _sidebarSlideTarget = 1.0;
                _openedByFileDrag = false;
                Opacity = 1.0;
                Width = BoxWidth;
                Height = BoxHeight;
                PositionWindow();
                if (_boxCfg.Visible)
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
                if (_boxCfg.SidebarMode)
                {
                    SetSidebarMode(true, _boxCfg.SidebarSide, true);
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
                if (_edgeMonitorTimer != null) _edgeMonitorTimer.Stop();
                if (_sidebarHandle != null) _sidebarHandle.HideImmediately();
                _sidebarExpanded = false;
                _sidebarAnimating = false;
                _openedByFileDrag = false;
                Hide();
                if (_frameDecor != null) _frameDecor.HideDecor();
                UpdateRenderingLoopState();
            }
        }

        public void ExpandSidebar(bool activateWindow, bool openedByFileDrag)
        {
            if (!_boxCfg.SidebarMode || !_boxCfg.Visible) return;
            EnsureSidebarRuntimeStarted();
            if (_btthDecor != null && FestivalEngine.IsBtthActive()) _btthDecor.TriggerOpenSeam();

            if (_sidebarHandle != null) _sidebarHandle.HideImmediately();

            Rect wa;
            double dh, dTop;
            ComputeSidebarGeometry(out wa, out dh, out dTop);
            Width = BoxWidth;
            Height = dh;
            Top = dTop;

            _openedByFileDrag = openedByFileDrag;
            _dragReleaseOutsideTicks = 0;
            _edgeDragHoldTicks = 0;
            _sidebarOpenedAt = _stopwatch.Elapsed.TotalSeconds;

            if (!IsVisible)
            {
                _sidebarSlideProgress = 0.0;
                Left = IsRightSidebar ? wa.Right : (wa.Left - Width);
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

            _sidebarExpanded = true;
            _sidebarSlideTarget = 1.0;
            _sidebarAnimating = true;
            _lastFrameTime = _stopwatch.Elapsed.TotalSeconds;
            UpdateRenderingLoopState();

            if (activateWindow)
            {
                try { Activate(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FileBoxWindow"); }
            }
        }

        public void CollapseSidebar()
        {
            if (!_boxCfg.SidebarMode) return;
            if (_btthDecor != null) _btthDecor.StopSeamImmediately();
            if (!_sidebarExpanded && !_sidebarAnimating) return;
            _sidebarExpanded = false;
            _openedByFileDrag = false;
            _sidebarSlideTarget = 0.0;
            _sidebarAnimating = true;
            _lastFrameTime = _stopwatch.Elapsed.TotalSeconds;
            UpdateRenderingLoopState();
        }

        public void ShowContextMenuFromHandle()
        {
            ShowContextMenu(null);
        }

        private void OnWindowDeactivated(object sender, EventArgs e)
        {
            if (!_boxCfg.SidebarMode || !_sidebarExpanded) return;
            if (_isContextMenuOpen || _isModalDialogOpen || _isDraggingOut || _inLivePreview || _inLiveBorderPreview) return;
            if ((_stopwatch.Elapsed.TotalSeconds - _sidebarOpenedAt) < 0.25) return;
            CollapseSidebar();
        }

        private void OnEdgeMonitorTick(object sender, EventArgs e)
        {
            if (!_boxCfg.SidebarMode || !_boxCfg.Visible) return;
            if (_isFullscreenSuppressed && !_sidebarExpanded) return;

            NativeMethods.WIN32_POINT pt;
            if (!NativeMethods.GetCursorPos(out pt)) return;

            double dpiX, dpiY;
            GetMonitorDpi(out dpiX, out dpiY);
            double dipX = pt.X / dpiX;
            double dipY = pt.Y / dpiY;

            Rect wa;
            double dh, dTop;
            ComputeSidebarGeometry(out wa, out dh, out dTop);

            bool lmbDown = NativeMethods.IsMouseButtonDown(0x01);
            bool rmbDown = NativeMethods.IsMouseButtonDown(0x02);

            if (_sidebarExpanded)
            {
                bool outside = (dipX < Left || dipX > Left + Width || dipY < Top || dipY > Top + Height);
                bool anyBtn = lmbDown || rmbDown;

                if (!_isContextMenuOpen && !_isModalDialogOpen && !_isDraggingOut && !_inLivePreview && !_inLiveBorderPreview &&
                    (_stopwatch.Elapsed.TotalSeconds - _sidebarOpenedAt) > 0.25)
                {
                    if (outside && anyBtn && !_wasMouseBtnDownOutside)
                    {
                        CollapseSidebar();
                    }
                    else if (_openedByFileDrag && !lmbDown && outside)
                    {
                        _dragReleaseOutsideTicks++;
                        if (_dragReleaseOutsideTicks >= 6)
                        {
                            CollapseSidebar();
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
            if (_sidebarAnimating) return;

            // Collapsed state: watch screen edge proximity
            bool inVertBand = (dipY >= dTop - 20.0 && dipY <= dTop + dh + 20.0);
            double distFromEdge = IsRightSidebar ? (wa.Right - dipX) : (dipX - wa.Left);
            IntPtr handleHwnd = (_sidebarHandle != null) ? _sidebarHandle.Handle : IntPtr.Zero;
            bool layerAllowed = !_boxCfg.PinToDesktop || NativeMethods.IsPointOnDesktopOrWindows(pt, _hwnd, handleHwnd);

            if (layerAllowed && inVertBand && distFromEdge >= -4.0)
            {
                if (lmbDown && distFromEdge <= 14.0)
                {
                    // Dragging a file near the edge -> briefly verify hold then auto-open drawer for drop!
                    _edgeDragHoldTicks++;
                    if (_edgeDragHoldTicks >= 3)
                    {
                        _edgeDragHoldTicks = 0;
                        ExpandSidebar(false, true);
                    }
                    return;
                }
                else
                {
                    _edgeDragHoldTicks = 0;
                }

                if (!lmbDown && distFromEdge <= 26.0)
                {
                    if (_sidebarHandle != null)
                    {
                        _sidebarHandle.ConfigureSide(IsRightSidebar, wa, dTop, dh);
                        _sidebarHandle.SlideOutHandle();
                    }
                    return;
                }
            }
            else
            {
                _edgeDragHoldTicks = 0;
            }

            if (_sidebarHandle != null && _sidebarHandle.IsHandleShown && !_isContextMenuOpen)
            {
                if (!inVertBand || distFromEdge > 54.0 || !layerAllowed)
                {
                    _sidebarHandle.SlideInHandle();
                }
            }
        }
    }
}
