using System;
using System.Windows;
using System.Windows.Media.Animation;

namespace GlassDesk
{
    public partial class ConveyorWindow
    {
        public void SetLoopScrolling(bool loop)
        {
            SetScrollMode(loop, false);
        }

        public void SetScrollMode(bool loopScrolling, bool staticPagedMode)
        {
            _dockCfg.LoopScrolling = loopScrolling;
            _dockCfg.StaticPagedMode = !loopScrolling && staticPagedMode;
            _scrollOffset = 0;
            _currentSpeed = 0;
            _wheelBoost = 0;
            _currentPage = 0;
            _pageSlideOffset = 0;
            _pageFadeProgress = 1.0;
            AppDataStore.Save(_config);
            RebuildTrack();
        }

        private double GetPinnedZoneReserveWidth()
        {
            if (_pinnedItems == null || _pinnedItems.Count == 0) return 0.0;
            double divW = (_unpinnedItems != null && _unpinnedItems.Count > 0) ? 11.0 : 0.0;
            return _pinnedItems.Count * SlotPitch + divW;
        }

        private double GetExpectedViewportWidth()
        {
            double leftW = (_leftGripCol != null) ? _leftGripCol.Width.Value : (SlotPitch + 6.0);
            double rightW = (_rightPadCol != null) ? _rightPadCol.Width.Value : 10.0;
            double fullW = Math.Max(140.0, Width - leftW - rightW);
            double pinW = GetPinnedZoneReserveWidth();
            return Math.Max(SlotPitch, fullW - pinW);
        }

        private void RecalcPagination()
        {
            double viewW = GetExpectedViewportWidth();
            _itemsPerPage = Math.Max(1, (int)Math.Floor(viewW / SlotPitch));
            int itemCount = (_unpinnedItems != null) ? _unpinnedItems.Count : 0;
            _totalPages = Math.Max(1, (int)Math.Ceiling((double)Math.Max(1, itemCount) / _itemsPerPage));
            _currentPage = ((_currentPage % _totalPages) + _totalPages) % _totalPages;
            UpdatePageControlsUI();
        }

        private void SetHoverChromeVisible(bool show)
        {
            if (_chromeHideTimer != null && show) _chromeHideTimer.Stop();
            if (_chromeVisible == show) return;
            _chromeVisible = show;

            double targetOp = show ? 0.92 : 0.0;
            TimeSpan dur = TimeSpan.FromMilliseconds(show ? 160 : 240);
            if (_settingsBtn != null)
            {
                _settingsBtn.IsHitTestVisible = show;
                DoubleAnimation a = new DoubleAnimation(targetOp, dur) { EasingFunction = SharedEaseOut };
                RenderPerformance.ApplyAnimationFrameRate(a);
                _settingsBtn.BeginAnimation(UIElement.OpacityProperty, a);
            }
            if (_collapseDrawerBtn != null)
            {
                _collapseDrawerBtn.IsHitTestVisible = show && _dockCfg.DrawerMode;
                DoubleAnimation a2 = new DoubleAnimation(targetOp, dur) { EasingFunction = SharedEaseOut };
                RenderPerformance.ApplyAnimationFrameRate(a2);
                _collapseDrawerBtn.BeginAnimation(UIElement.OpacityProperty, a2);
            }
        }

        private void FlashPageIndicatorBriefly()
        {
            if (_pageIndicatorPill == null || !IsPagedMode || _totalPages <= 1) return;
            if (_pageIndicatorText != null)
            {
                _pageIndicatorText.Text = string.Format("{0}/{1}", _currentPage + 1, _totalPages);
            }
            _pageIndicatorPill.Visibility = Visibility.Visible;
            _pageIndicatorPill.IsHitTestVisible = true;
            DoubleAnimation fadeIn = new DoubleAnimation(0.88, TimeSpan.FromMilliseconds(120)) { EasingFunction = SharedEaseOut };
            RenderPerformance.ApplyAnimationFrameRate(fadeIn);
            _pageIndicatorPill.BeginAnimation(UIElement.OpacityProperty, fadeIn);
            if (_pagePillHideTimer != null)
            {
                _pagePillHideTimer.Stop();
                _pagePillHideTimer.Start();
            }
        }

        private void FadeOutPageIndicator()
        {
            if (_pageIndicatorPill == null) return;
            _pageIndicatorPill.IsHitTestVisible = false;
            DoubleAnimation fadeOut = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(320)) { EasingFunction = SharedEaseOut };
            RenderPerformance.ApplyAnimationFrameRate(fadeOut);
            fadeOut.Completed += delegate
            {
                if (_pageIndicatorPill != null && !_pageIndicatorPill.IsHitTestVisible)
                {
                    _pageIndicatorPill.Visibility = Visibility.Collapsed;
                }
            };
            _pageIndicatorPill.BeginAnimation(UIElement.OpacityProperty, fadeOut);
        }

        private void UpdatePageControlsUI()
        {
            if (_prevBtnCol != null) _prevBtnCol.Width = new GridLength(0);
            if (_nextBtnCol != null) _nextBtnCol.Width = new GridLength(0);
            if (_pageIndicatorPill == null) return;

            if (IsPagedMode && _totalPages > 1)
            {
                if (_pageIndicatorText != null)
                {
                    _pageIndicatorText.Text = string.Format("{0}/{1}", _currentPage + 1, _totalPages);
                }
                // Keep desktop ultra-clean at rest; indicator flashes briefly only when user flips pages!
                if (!_pageIndicatorPill.IsHitTestVisible)
                {
                    _pageIndicatorPill.Opacity = 0.0;
                    _pageIndicatorPill.Visibility = Visibility.Collapsed;
                }
            }
            else
            {
                if (_pagePillHideTimer != null) _pagePillHideTimer.Stop();
                _pageIndicatorPill.IsHitTestVisible = false;
                _pageIndicatorPill.BeginAnimation(UIElement.OpacityProperty, null);
                _pageIndicatorPill.Opacity = 0.0;
                _pageIndicatorPill.Visibility = Visibility.Collapsed;
            }
        }

        public void GoToNextPage()
        {
            if (!IsPagedMode || _isReorderingIcon || _reorderSlot != null) return;
            RecalcPagination();
            if (_totalPages <= 1) return;
            _currentPage = (_currentPage + 1) % _totalPages;
            ClearBtthSelectedSlot();
            _pageSlideOffset = 68.0;
            _pageFadeProgress = 0.0;
            UpdatePageControlsUI();
            FlashPageIndicatorBriefly();
            LayoutSlots();
            UpdateRenderingLoopState();
        }

        public void GoToPrevPage()
        {
            if (!IsPagedMode || _isReorderingIcon || _reorderSlot != null) return;
            RecalcPagination();
            if (_totalPages <= 1) return;
            _currentPage = (_currentPage - 1 + _totalPages) % _totalPages;
            ClearBtthSelectedSlot();
            _pageSlideOffset = -68.0;
            _pageFadeProgress = 0.0;
            UpdatePageControlsUI();
            FlashPageIndicatorBriefly();
            LayoutSlots();
            UpdateRenderingLoopState();
        }
    }
}
