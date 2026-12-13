using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace GlassDesk
{
    public partial class ConveyorWindow
    {
        private bool IsInteractiveActivityPresent()
        {
            if (_isMouseOverDock || _isReorderingIcon || _drawerAnimating || _isAllIconsPopupOpen) return true;
            if (_dockCfg != null && _dockCfg.LoopScrolling && !_dockCfg.Paused && !_isContextMenuOpen && _unpinnedItems.Count > 0) return true;
            if (Math.Abs(_currentSpeed) > 0.05 || Math.Abs(_wheelBoost) > 0.2) return true;
            if (IsPagedMode && (Math.Abs(_pageSlideOffset) > 0.25 || _pageFadeProgress < 0.999)) return true;
            return false;
        }

        private bool ShouldTickThemeAnimations()
        {
            if (_isFullscreenSuppressed || RenderPerformance.IsPausedForLock) return false;
            if (FollowsFestival && (FestivalEngine.IsBtthActive() || OceanTheme.Active) && !RenderPerformance.AllowStaticGlassOnly) return true;
            if (RenderPerformance.AllowAmbientParticles) return true;
            if (RenderPerformance.AllowInteractiveThemeAnim) return IsInteractiveActivityPresent();
            return false;
        }

        private bool NeedsRenderingLoop()
        {
            if (RenderPerformance.IsPausedForLock) return false;
            if (_drawerAnimating || _btthQuakeActive) return true;
            if (!IsVisible) return false;
            bool themeTick = ShouldTickThemeAnimations();
            if (themeTick && _festivalLayer != null && _festivalLayer.IsActive) return true;
            if (_frameDecor != null && _frameDecor.IsVisible && (themeTick || _frameDecor.HasActiveBurst)) return true;
            if (!_isFullscreenSuppressed && _liquidGlintActive &&
                (Math.Abs(_glintTargetOpacity - _glintOpacity) > 0.008 ||
                 (_glintOpacity > 0.01 && (Math.Abs(_glintTargetX - _glintCurX) > 0.4 || Math.Abs(_glintTargetY - _glintCurY) > 0.4))))
            {
                return true;
            }
            if (_totalTrackWidth <= 0 || _slots.Count == 0)
            {
                if (_pinnedSlots.Count > 0 && !_isFullscreenSuppressed && RenderPerformance.IsDynamicReflectionEnabledForDock(EffectiveVisualDock))
                {
                    return true;
                }
                return false;
            }

            if (_dockCfg.LoopScrolling)
            {
                bool activeScroll = !_isFullscreenSuppressed && !_dockCfg.Paused && !_isMouseOverDock && !_isContextMenuOpen && !_isReorderingIcon && !_isAllIconsPopupOpen;
                if (activeScroll || Math.Abs(_currentSpeed) > 0.05 || Math.Abs(_wheelBoost) > 0.2) return true;
            }
            else if (IsPagedMode)
            {
                if (Math.Abs(_pageSlideOffset) > 0.25 || _pageFadeProgress < 0.999) return true;
            }
            else
            {
                if (Math.Abs(_wheelBoost) > 0.2) return true;
            }

            if (!_isFullscreenSuppressed && RenderPerformance.IsDynamicReflectionEnabledForDock(EffectiveVisualDock))
            {
                return true;
            }
            return false;
        }

        public void UpdateRenderingLoopState()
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

        private void StartBtthLandingQuake()
        {
            if (RenderPerformance.AllowStaticGlassOnly || _isDraggingWindow || _isResizingWidth || _drawerAnimating || !IsVisible) return;
            _btthQuakeBaseLeft = Left;
            _btthQuakeBaseTop = Top;
            _btthQuakeElapsed = 0.0;
            _btthQuakeActive = true;
        }

        private void OnCompositionRendering(object sender, EventArgs e)
        {
            if (_isDraggingWindow || _isResizingWidth) return;
            if (!IsVisible && !_drawerAnimating)
            {
                UpdateRenderingLoopState();
                return;
            }

            double now = _stopwatch.Elapsed.TotalSeconds;
            double dt;
            if (!RenderPerformance.ShouldRenderFrame(now, ref _lastFrameTime, out dt)) return;

            if (_drawerAnimating)
            {
                _drawerSlideProgress += (_drawerSlideTarget - _drawerSlideProgress) * (1.0 - Math.Exp(-19.0 * dt));
                if (Math.Abs(_drawerSlideTarget - _drawerSlideProgress) < 0.008)
                {
                    _drawerSlideProgress = _drawerSlideTarget;
                    _drawerAnimating = false;
                }

                Rect wa = SystemParameters.WorkArea;
                double collapsedTop = wa.Top - Height;
                double expandedTop = GetDrawerExpandedTop(wa);
                Left = Math.Round(wa.Left + (wa.Width - Width) * 0.5);
                Top = collapsedTop + (expandedTop - collapsedTop) * _drawerSlideProgress;
                Opacity = Math.Max(0.0, Math.Min(1.0, _drawerSlideProgress * 1.45));

                if (!_drawerAnimating && _drawerSlideTarget <= 0.001)
                {
                    _drawerExpanded = false;
                    _openedByFileDrag = false;
                    Hide();
                    if (_frameDecor != null) _frameDecor.HideDecor();
                    UpdateRenderingLoopState();
                    return;
                }
                else if (_frameDecor != null)
                {
                    _frameDecor.SyncPositionOnly(Left, Top, IsVisible, Opacity);
                }
            }

            if (!IsVisible)
            {
                UpdateRenderingLoopState();
                return;
            }

            if (_btthQuakeActive)
            {
                const double QuakeDur = 0.62;
                _btthQuakeElapsed += dt;
                if (_btthQuakeElapsed >= QuakeDur || _drawerAnimating)
                {
                    _btthQuakeActive = false;
                    Left = _btthQuakeBaseLeft;
                    Top = _btthQuakeBaseTop;
                    if (_frameDecor != null && _frameDecor.IsVisible)
                    {
                        _frameDecor.SyncPositionOnly(Left, Top, IsVisible, Opacity);
                    }
                }
                else
                {
                    double qt = _btthQuakeElapsed;
                    double dScale = Math.Max(0.70, Math.Min(1.45, EffectiveScalePercent / 100.0));
                    double decay = Math.Exp(-qt * 6.4);
                    double amp = 9.0 * dScale * decay;
                    double slamDrop = 10.5 * dScale * Math.Exp(-qt * 15.5) * Math.Cos(qt * 28.0);
                    double qx = Math.Round(amp * (Math.Sin(qt * 142.0) * 0.72 + Math.Cos(qt * 224.0) * 0.32));
                    double qy = Math.Round(amp * (Math.Cos(qt * 118.0) * 0.65 + Math.Sin(qt * 196.0) * 0.30) + slamDrop);
                    Left = _btthQuakeBaseLeft + qx;
                    Top = _btthQuakeBaseTop + qy;
                    if (_frameDecor != null && _frameDecor.IsVisible)
                    {
                        _frameDecor.SyncPositionOnly(Left, Top, IsVisible, Opacity);
                    }
                }
            }

            if (_themeDirtyWhileHidden)
            {
                ApplyTheme(false);
            }

            bool themeTick = ShouldTickThemeAnimations();
            if (themeTick && _festivalLayer != null && _festivalLayer.IsActive)
            {
                _festivalLayer.Tick(dt, now);
            }
            if (_frameDecor != null && _frameDecor.IsVisible && (themeTick || _frameDecor.HasActiveBurst))
            {
                _frameDecor.Tick(dt, now);
            }

            // Smooth interactive Liquid Glass cursor specular glint (auto-sleeps when cursor leaves!)
            if (_liquidGlintActive && _liquidGlintSpot != null)
            {
                double opDiff = _glintTargetOpacity - _glintOpacity;
                if (Math.Abs(opDiff) > 0.004)
                {
                    _glintOpacity += opDiff * (1.0 - Math.Exp(-14.0 * dt));
                    if (Math.Abs(_glintTargetOpacity - _glintOpacity) <= 0.004) _glintOpacity = _glintTargetOpacity;
                    _liquidGlintSpot.Opacity = _glintOpacity;
                    if (_liquidTopCaustic != null) _liquidTopCaustic.Opacity = _glintOpacity * 0.85;
                }
                if (_glintOpacity > 0.005)
                {
                    double follow = 1.0 - Math.Exp(-18.0 * dt);
                    _glintCurX += (_glintTargetX - _glintCurX) * follow;
                    _glintCurY += (_glintTargetY - _glintCurY) * follow;
                    _liquidGlintTf.X = _glintCurX - 110.0;
                    _liquidGlintTf.Y = _glintCurY - 64.0;
                    if (_liquidCausticTf != null) _liquidCausticTf.X = _glintCurX - 68.0;
                }
            }

            if ((_totalTrackWidth <= 0 || _slots.Count == 0) && _pinnedSlots.Count == 0)
            {
                UpdateRenderingLoopState();
                return;
            }

            bool activelyMoving = false;
            if (_slots.Count == 0) { _wheelBoost = _currentSpeed = 0; }
            else if (_dockCfg.LoopScrolling)
            {
                bool shouldPause = _isFullscreenSuppressed || _dockCfg.Paused || _isMouseOverDock || _isContextMenuOpen || _isReorderingIcon || _isAllIconsPopupOpen || _easterIconsHidden;
                double targetSpeed = shouldPause ? 0.0 : (_dockCfg.Speed * _dockCfg.Direction);

                double dampRate = shouldPause ? 26.0 : 10.0;
                _currentSpeed += (targetSpeed - _currentSpeed) * (1.0 - Math.Exp(-dampRate * dt));
                if (shouldPause && Math.Abs(_currentSpeed) <= 0.05) _currentSpeed = 0.0;

                if (Math.Abs(_wheelBoost) > 0.2)
                {
                    _scrollOffset += _wheelBoost * dt;
                    _wheelBoost *= Math.Exp(-8.5 * dt);
                    activelyMoving = true;
                }
                else
                {
                    _wheelBoost = 0;
                }

                if (Math.Abs(_currentSpeed) > 0.05 || Math.Abs(_wheelBoost) > 0.05)
                {
                    _scrollOffset += _currentSpeed * dt;
                    _scrollOffset = ((_scrollOffset % _totalTrackWidth) + _totalTrackWidth) % _totalTrackWidth;
                    LayoutSlots();
                    activelyMoving = true;
                }
            }
            else if (IsPagedMode)
            {
                // Cyclic paged mode: smooth slide & fade transition between pages
                _currentSpeed = 0;
                _wheelBoost = 0;
                if (Math.Abs(_pageSlideOffset) > 0.25 || _pageFadeProgress < 0.999)
                {
                    _pageSlideOffset *= Math.Exp(-18.0 * dt);
                    if (Math.Abs(_pageSlideOffset) <= 0.25) _pageSlideOffset = 0.0;
                    _pageFadeProgress = Math.Min(1.0, _pageFadeProgress + dt * 6.8);
                    LayoutSlots();
                    activelyMoving = true;
                }
            }
            else
            {
                // Static non-looping mode: completely still, smooth mouse-wheel horizontal scroll clamped to [0, maxScroll]
                _currentSpeed = 0;
                if (Math.Abs(_wheelBoost) > 0.2)
                {
                    double viewW = (_scrollViewport != null && _scrollViewport.ActualWidth > 0)
                        ? _scrollViewport.ActualWidth : GetExpectedViewportWidth();
                    double maxScroll = Math.Max(0.0, _totalTrackWidth - viewW);

                    _scrollOffset += _wheelBoost * dt;
                    if (_scrollOffset < 0.0) { _scrollOffset = 0.0; _wheelBoost = 0; }
                    else if (_scrollOffset > maxScroll) { _scrollOffset = maxScroll; _wheelBoost = 0; }
                    else { _wheelBoost *= Math.Exp(-9.5 * dt); }

                    LayoutSlots();
                    activelyMoving = true;
                }
                else
                {
                    _wheelBoost = 0;
                }
            }

            // Animate water reflections according to effective runtime performance tier (non-destructive!)
            if (!_isFullscreenSuppressed && RenderPerformance.IsDynamicReflectionEnabledForDock(EffectiveVisualDock))
            {
                string quality = RenderPerformance.GetEffectiveReflectionQuality(EffectiveVisualDock);
                if (string.Equals(quality, "high", StringComparison.OrdinalIgnoreCase))
                {
                    // Full target FPS while hovering/scrolling; gentle 30Hz pacing when untouched to cut WS_EX_LAYERED readback in half
                    double highInterval = (_isMouseOverDock || activelyMoving) ? 0.0 : 0.032;
                    if (now - _lastHighWaveUpdate >= highInterval)
                    {
                        _lastHighWaveUpdate = now;
                        for (int pass = 0; pass < 2; pass++)
                        {
                            List<ConveyorSlot> list = (pass == 0) ? _pinnedSlots : _slots;
                            for (int i = 0; i < list.Count; i++)
                            {
                                ConveyorSlot slot = list[i];
                                if (slot.Root.Visibility != Visibility.Visible || slot.Root.Opacity <= 0.02 || slot.RippleSliceTransforms == null) continue;
                                double phaseBase = now * 3.1 + (pass * 13 + slot.SlotIndex) * 0.72;
                                for (int s = 0; s < slot.RippleSliceTransforms.Length; s++)
                                {
                                    TranslateTransform tf = slot.RippleSliceTransforms[s];
                                    if (tf == null) continue;
                                    double amp = 0.35 + s * 0.44;
                                    tf.X = Math.Sin(phaseBase + s * 1.15) * amp;
                                }
                            }
                        }
                    }
                }
                else if (string.Equals(quality, "medium", StringComparison.OrdinalIgnoreCase))
                {
                    // Throttled ~20fps gentle water shimmer to keep CPU usage minimal
                    if (now - _lastMediumWaveUpdate >= 0.05)
                    {
                        _lastMediumWaveUpdate = now;
                        for (int pass = 0; pass < 2; pass++)
                        {
                            List<ConveyorSlot> list = (pass == 0) ? _pinnedSlots : _slots;
                            for (int i = 0; i < list.Count; i++)
                            {
                                ConveyorSlot slot = list[i];
                                if (slot.Root.Visibility != Visibility.Visible || slot.Root.Opacity <= 0.02 || slot.MediumWaveTransform == null) continue;
                                double wave = Math.Sin(now * 2.1 + (pass * 13 + slot.SlotIndex) * 0.85);
                                slot.MediumWaveTransform.X = wave * 1.05;
                                if (slot.ReflectionHost != null)
                                {
                                    slot.ReflectionHost.Opacity = 0.88 + 0.12 * wave;
                                }
                            }
                        }
                    }
                }
            }

            UpdateRenderingLoopState();
        }
    }
}
