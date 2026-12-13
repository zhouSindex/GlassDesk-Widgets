using System;
using System.Windows;
using System.Windows.Input;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    public partial class ConveyorWindow
    {
        private void OnDockMouseEnter(object sender, MouseEventArgs e)
        {
            _isMouseOverDock = true;
            SetHoverChromeVisible(true);
            if (_liquidGlintActive)
            {
                MediaPoint p = e.GetPosition(_outerGlassBorder);
                _glintTargetX = p.X;
                _glintTargetY = p.Y;
                if (_glintOpacity <= 0.01) { _glintCurX = p.X; _glintCurY = p.Y; }
                _glintTargetOpacity = 0.82;
            }
            UpdateRenderingLoopState();
        }

        private void OnDockMouseLeave(object sender, MouseEventArgs e)
        {
            _isMouseOverDock = false;
            if (_chromeHideTimer != null)
            {
                _chromeHideTimer.Stop();
                _chromeHideTimer.Start();
            }
            if (_liquidGlintActive)
            {
                _glintTargetOpacity = 0.0;
            }
            UpdateRenderingLoopState();
        }

        private void OnDockPreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (!_liquidGlintActive) return;
            MediaPoint p = e.GetPosition(_outerGlassBorder);
            _glintTargetX = p.X;
            _glintTargetY = p.Y;
            _glintTargetOpacity = 0.82;
            UpdateRenderingLoopState();
        }

        private void OnDockMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (IsPagedMode)
            {
                double now = _stopwatch.Elapsed.TotalSeconds;
                if (now - _lastWheelPageTime >= 0.14)
                {
                    _lastWheelPageTime = now;
                    if (e.Delta < 0) GoToNextPage();
                    else if (e.Delta > 0) GoToPrevPage();
                }
                e.Handled = true;
                return;
            }
            _wheelBoost += (e.Delta > 0 ? -420.0 : 420.0);
            UpdateRenderingLoopState();
            e.Handled = true;
        }

        private void OnGripMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed) return;
            _suppressNextNineDotClick = (_allIconsPopup != null &&
                (_allIconsPopup.IsPopupOpenOrOpening || (RenderPerformance.NowSeconds - _allIconsPopup.LastClosedAtSeconds) < 0.25));
            if (_allIconsPopup != null && _allIconsPopup.IsPopupOpenOrOpening)
            {
                _allIconsPopup.Dismiss(true);
            }
            NativeMethods.GetCursorPos(out _gripDownCursorPx);
            _gripPointerDown = true;
            _gripDraggedWindow = false;
            _dragGrip.CaptureMouse();
            e.Handled = true;
        }

        private void OnGripMouseMove(object sender, MouseEventArgs e)
        {
            if (!_gripPointerDown || e.LeftButton != MouseButtonState.Pressed) return;
            if (_dockCfg.Locked || _dockCfg.DrawerMode) return;

            NativeMethods.WIN32_POINT cur;
            if (!NativeMethods.GetCursorPos(out cur)) return;
            double dx = cur.X - _gripDownCursorPx.X;
            double dy = cur.Y - _gripDownCursorPx.Y;
            if ((dx * dx + dy * dy) > 36.0)
            {
                _gripPointerDown = false;
                _gripDraggedWindow = true;
                if (_dragGrip.IsMouseCaptured) _dragGrip.ReleaseMouseCapture();
                StartWindowDrag();
                e.Handled = true;
            }
        }

        private void OnGripMouseUp(object sender, MouseButtonEventArgs e)
        {
            bool wasDown = _gripPointerDown;
            bool dragged = _gripDraggedWindow;
            bool suppress = _suppressNextNineDotClick;
            _gripPointerDown = false;
            _gripDraggedWindow = false;
            _suppressNextNineDotClick = false;
            if (_dragGrip.IsMouseCaptured) _dragGrip.ReleaseMouseCapture();

            if (wasDown && !dragged && !suppress)
            {
                ToggleAllIconsPopup();
            }
            e.Handled = true;
        }

        private void OnBackgroundMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed && !_dockCfg.Locked && !_dockCfg.DrawerMode)
            {
                StartWindowDrag();
                e.Handled = true;
            }
        }

        private void StartWindowDrag()
        {
            if (_btthQuakeActive)
            {
                _btthQuakeActive = false;
                Left = _btthQuakeBaseLeft;
                Top = _btthQuakeBaseTop;
            }
            DismissAllIconsPopup(false);
            _isDraggingWindow = true;
            try
            {
                // Suspend rectangular DWM blur-behind during DragMove to eliminate Windows 11 rubber-band drag lag
                if (_hwnd != IntPtr.Zero)
                {
                    NativeMethods.ApplyBlurEffect(_hwnd, NativeMethods.AccentState.ACCENT_DISABLED, 0x00000000, false, NativeMethods.DWMWA_COLOR_NONE);
                }
                DragMove();
                // Group E4: 12 DIP edge/centerline magnetic snap (hold Shift to disable) + auto-hide taskbar clearance + relative pos
                Rect curWa = DisplayPositionHelper.GetWorkAreaForRectDip(Left, Top, Width, Height, this);
                bool shiftBypass = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
                double sLeft, sTop;
                DisplayPositionHelper.SnapToWorkAreaEdges(
                    Left, Top, Width, Height, curWa, shiftBypass, DisplayPositionHelper.IsTaskbarAutoHideEnabled(),
                    out sLeft, out sTop);
                Left = sLeft;
                Top = sTop;
                _dockCfg.Left = Left;
                _dockCfg.Top = Top;
                double relX, relY;
                DisplayPositionHelper.ComputeRelativePosition(Left, Top, Width, Height, curWa, out relX, out relY);
                _dockCfg.MonitorDeviceName = DisplayPositionHelper.GetMonitorDeviceNameForRect(Left, Top, Width, Height, this);
                _dockCfg.RelWorkX = relX;
                _dockCfg.RelWorkY = relY;
                RefreshAdaptiveScaleIfNeeded();
                AppDataStore.SaveDeferred(_config, 150);
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "ConveyorWindow"); }
            finally
            {
                _isDraggingWindow = false;
                ApplyTheme(false);
                if (_dockCfg.PinToDesktop) ApplyPinMode();
                SyncFrameDecor();
                UpdateRenderingLoopState();
            }
        }

        private void OnDockLocationChanged(object sender, EventArgs e)
        {
            if (IsLoaded && !_dockCfg.DrawerMode)
            {
                _dockCfg.Left = Left;
                _dockCfg.Top = Top;
            }
            if (_frameDecor != null)
            {
                string activeKey = FollowsFestival ? FestivalEngine.GetCurrentActiveKey() : "none";
                if (!string.Equals(activeKey, "none", StringComparison.OrdinalIgnoreCase) && IsVisible && Opacity > 0.02)
                {
                    _frameDecor.SyncPositionOnly(Left, Top, IsVisible, Opacity);
                }
                else
                {
                    _frameDecor.HideDecor();
                }
            }
        }

        private void OnDockDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.Copy;
                _dropOverlay.Visibility = Visibility.Visible;
            }
            else e.Effects = DragDropEffects.None;
            e.Handled = true;
        }

        private void OnDockDragOver(object sender, DragEventArgs e)
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        }

        private void OnDockDragLeave(object sender, DragEventArgs e)
        {
            _dropOverlay.Visibility = Visibility.Collapsed;
        }

        private void OnDockDrop(object sender, DragEventArgs e)
        {
            _dropOverlay.Visibility = Visibility.Collapsed;
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;

            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length == 0) return;

            AddDroppedFilesFromPopup(files);
            _openedByFileDrag = false;
            e.Handled = true;
        }
    }
}
