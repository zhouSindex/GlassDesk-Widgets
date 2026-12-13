using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    public partial class FileBoxWindow
    {
        private bool ShouldTickThemeAnimations()
        {
            if (_isFullscreenSuppressed || RenderPerformance.IsPausedForLock) return false;
            if ((FestivalEngine.IsBtthActive() || OceanTheme.Active) && !RenderPerformance.AllowStaticGlassOnly) return true;
            if (RenderPerformance.AllowAmbientParticles) return true;
            if (RenderPerformance.AllowInteractiveThemeAnim)
            {
                return _isMouseOverBox || _isSmoothScrolling || _sidebarAnimating;
            }
            return false;
        }

        private bool NeedsRenderingLoop()
        {
            if (RenderPerformance.IsPausedForLock) return false;
            if (_sidebarAnimating) return true;
            if (!IsVisible) return false;
            if (_isSmoothScrolling) return true;
            bool themeTick = ShouldTickThemeAnimations();
            if (themeTick && _festivalLayer != null && _festivalLayer.IsActive) return true;
            if (_frameDecor != null && _frameDecor.IsVisible && (themeTick || _frameDecor.HasActiveBurst)) return true;
            if (!_isFullscreenSuppressed && _liquidGlintActive &&
                (Math.Abs(_glintTargetOpacity - _glintOpacity) > 0.008 ||
                 (_glintOpacity > 0.01 && (Math.Abs(_glintTargetX - _glintCurX) > 0.4 || Math.Abs(_glintTargetY - _glintCurY) > 0.4))))
            {
                return true;
            }
            return false;
        }

        private void OnBoxMouseEnter(object sender, MouseEventArgs e)
        {
            _isMouseOverBox = true;
            if (_liquidGlintActive)
            {
                MediaPoint p = e.GetPosition(_outerGlassBorder);
                _glintTargetX = p.X; _glintTargetY = p.Y;
                if (_glintOpacity <= 0.01) { _glintCurX = p.X; _glintCurY = p.Y; }
                _glintTargetOpacity = 0.68;
            }
            UpdateRenderingLoopState();
        }

        private void OnBoxMouseLeave(object sender, MouseEventArgs e)
        {
            _isMouseOverBox = false;
            if (_liquidGlintActive)
            {
                _glintTargetOpacity = 0.0;
            }
            UpdateRenderingLoopState();
        }

        private void OnBoxMouseMove(object sender, MouseEventArgs e)
        {
            if (!_liquidGlintActive) return;
            MediaPoint p = e.GetPosition(_outerGlassBorder);
            _glintTargetX = p.X; _glintTargetY = p.Y;
            _glintTargetOpacity = 0.68;
            UpdateRenderingLoopState();
        }

        private void UpdateRenderingLoopState()
        {
            bool need = NeedsRenderingLoop();
            if (need && !_renderingHooked)
            {
                if (!_stopwatch.IsRunning) _stopwatch.Start();
                _lastFrameTime = _stopwatch.Elapsed.TotalSeconds;
                FrameClock.Request(this, OnCompositionRendering);
                _renderingHooked = true;
            }
            else if (!need && _renderingHooked)
            {
                FrameClock.Release(this);
                _renderingHooked = false;
            }
        }

        private void OnScrollPreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (!_isSmoothScrolling)
            {
                _currentScrollY = _scrollViewer.VerticalOffset;
                _targetScrollY = _currentScrollY;
            }
            _targetScrollY += (e.Delta > 0 ? -74.0 : 74.0);
            double maxOffset = _scrollViewer.ScrollableHeight;
            if (_targetScrollY < 0) _targetScrollY = 0;
            if (_targetScrollY > maxOffset) _targetScrollY = maxOffset;
            _isSmoothScrolling = true;
            UpdateRenderingLoopState();
            e.Handled = true;
        }

        private void OnScrollViewerScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            RenderViewport(false);
            if (!_isSmoothScrolling)
            {
                _currentScrollY = _scrollViewer.VerticalOffset;
                _targetScrollY = _currentScrollY;
            }
        }

        private void OnCompositionRendering(object sender, EventArgs e)
        {
            if (_isDraggingBox) return;
            bool needScroll = IsVisible && _isSmoothScrolling;
            bool needSlide = _sidebarAnimating;
            bool themeTick = ShouldTickThemeAnimations();
            bool needFest = IsVisible && themeTick && _festivalLayer != null && _festivalLayer.IsActive;
            bool needDecor = _frameDecor != null && _frameDecor.IsVisible && (themeTick || _frameDecor.HasActiveBurst);
            bool needGlint = IsVisible && !_isFullscreenSuppressed && _liquidGlintActive &&
                (Math.Abs(_glintTargetOpacity - _glintOpacity) > 0.008 ||
                 (_glintOpacity > 0.01 && (Math.Abs(_glintTargetX - _glintCurX) > 0.4 || Math.Abs(_glintTargetY - _glintCurY) > 0.4)));
            if (!needScroll && !needSlide && !needFest && !needDecor && !needGlint)
            {
                UpdateRenderingLoopState();
                return;
            }

            double now = _stopwatch.Elapsed.TotalSeconds;
            double dt;
            if (!RenderPerformance.ShouldRenderFrame(now, ref _lastFrameTime, out dt)) return;

            if (IsVisible && _themeDirtyWhileHidden)
            {
                ApplyTheme(false);
            }

            if (needFest)
            {
                _festivalLayer.Tick(dt, now);
            }
            if (needDecor)
            {
                _frameDecor.Tick(dt, now);
            }

            if (needSlide)
            {
                _sidebarSlideProgress += (_sidebarSlideTarget - _sidebarSlideProgress) * (1.0 - Math.Exp(-19.0 * dt));
                if (Math.Abs(_sidebarSlideTarget - _sidebarSlideProgress) < 0.008)
                {
                    _sidebarSlideProgress = _sidebarSlideTarget;
                    _sidebarAnimating = false;
                }

                Rect wa;
                double dh, dTop;
                ComputeSidebarGeometry(out wa, out dh, out dTop);
                Top = dTop;
                Left = IsRightSidebar
                    ? (wa.Right - Width * _sidebarSlideProgress)
                    : (wa.Left - Width * (1.0 - _sidebarSlideProgress));
                Opacity = Math.Max(0.0, Math.Min(1.0, _sidebarSlideProgress * 1.45));

                if (!_sidebarAnimating && _sidebarSlideTarget <= 0.001)
                {
                    _sidebarExpanded = false;
                    _openedByFileDrag = false;
                    Hide();
                    if (_frameDecor != null) _frameDecor.HideDecor();
                }
                else if (_frameDecor != null)
                {
                    _frameDecor.SyncPositionOnly(Left, Top, IsVisible, Opacity);
                }
            }

            if (needScroll)
            {
                double diff = _targetScrollY - _currentScrollY;
                if (Math.Abs(diff) < 0.4)
                {
                    _currentScrollY = _targetScrollY;
                    _scrollViewer.ScrollToVerticalOffset(_currentScrollY);
                    _isSmoothScrolling = false;
                }
                else
                {
                    _currentScrollY += diff * (1.0 - Math.Exp(-18.0 * dt));
                    _scrollViewer.ScrollToVerticalOffset(_currentScrollY);
                }
            }

            if (needGlint && _liquidGlintSpot != null)
            {
                double opDiff = _glintTargetOpacity - _glintOpacity;
                if (Math.Abs(opDiff) > 0.004)
                {
                    _glintOpacity += opDiff * (1.0 - Math.Exp(-14.0 * dt));
                    if (Math.Abs(_glintTargetOpacity - _glintOpacity) <= 0.004) _glintOpacity = _glintTargetOpacity;
                    _liquidGlintSpot.Opacity = _glintOpacity;
                }
                if (_glintOpacity > 0.005)
                {
                    double follow = 1.0 - Math.Exp(-18.0 * dt);
                    _glintCurX += (_glintTargetX - _glintCurX) * follow;
                    _glintCurY += (_glintTargetY - _glintCurY) * follow;
                    _liquidGlintTf.X = _glintCurX - 130.0;
                    _liquidGlintTf.Y = _glintCurY - 120.0;
                }
            }

            UpdateRenderingLoopState();
        }
    }
}
