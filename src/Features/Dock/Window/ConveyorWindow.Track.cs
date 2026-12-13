using System;
using System.Windows;
using System.Windows.Media.Imaging;

namespace GlassDesk
{
    public partial class ConveyorWindow
    {
        public void ReloadDockItems()
        {
            _iconCache.Clear();
            _reflectionCache.Clear();
            Height = CurrentDockHeight;
            RebuildTrack();
        }

        private void RebuildTrackPreservingScroll()
        {
            double prevOffset = _scrollOffset;
            RebuildTrack();
            if (_totalTrackWidth > 0)
            {
                if (_dockCfg.LoopScrolling)
                {
                    _scrollOffset = ((prevOffset % _totalTrackWidth) + _totalTrackWidth) % _totalTrackWidth;
                }
                else
                {
                    double viewW = (_scrollViewport != null && _scrollViewport.ActualWidth > 0)
                        ? _scrollViewport.ActualWidth : GetExpectedViewportWidth();
                    double maxScroll = Math.Max(0.0, _totalTrackWidth - viewW);
                    _scrollOffset = Math.Max(0.0, Math.Min(maxScroll, prevOffset));
                }
                LayoutSlots();
            }
        }

        private BitmapSource GetCachedReflection(DockItemConfig item, string quality)
        {
            string key = item.StableKey + "|" + (quality ?? "medium");
            BitmapSource cached = _reflectionCache.Get(key);
            if (cached != null) return cached;
            BitmapSource icon = GetCachedIconPublic(item);
            if (icon == null) return null;
            BitmapSource refl = NativeMethods.BuildWaterReflectionBitmap(icon, quality);
            _reflectionCache.Add(key, refl);
            return refl;
        }

        public void ApplyReflectionSettings(bool enabled, string quality)
        {
            _dockCfg.WaterReflection = enabled;
            if (!string.IsNullOrEmpty(quality)) _dockCfg.ReflectionQuality = quality;
            AppDataStore.Save(_config);
            Height = CurrentDockHeight;
            RebuildTrack();
            ApplyTheme();
        }

        private void RebuildTrack()
        {
            UpdateBinWatcher();
            if (_pinnedCanvas != null) _pinnedCanvas.Children.Clear();
            _pinnedSlots.Clear();
            _pinnedItems.Clear();
            _unpinnedItems.Clear();
            _unpinnedOrder.Reset(_unpinnedItems);
            _pinnedOrder.Reset(_pinnedItems);
            _trackCanvas.Children.Clear();
            _slots.Clear();
            _realizedStart = -1;
            _scrollOffset = 0;
            _lastEffectiveReflVisible = RenderPerformance.IsReflectionVisibleForDock(EffectiveVisualDock);
            _lastEffectiveReflQuality = RenderPerformance.GetEffectiveReflectionQuality(EffectiveVisualDock);
            Height = CurrentDockHeight;

            if (_dockCfg.Items == null || _dockCfg.Items.Count == 0)
            {
                if (_pinnedCanvas != null) { _pinnedCanvas.Width = 0; _pinnedCanvas.Visibility = Visibility.Collapsed; }
                if (_pinnedDivider != null) _pinnedDivider.Visibility = Visibility.Collapsed;
                RecalcPagination();
                _emptyHint.Visibility = Visibility.Visible;
                _totalTrackWidth = 0;
                return;
            }

            _emptyHint.Visibility = Visibility.Collapsed;
            for (int i = 0; i < _dockCfg.Items.Count; i++)
            {
                DockItemConfig it = _dockCfg.Items[i];
                if (it == null) continue;
                if (it.IsPinned) _pinnedItems.Add(it);
                else _unpinnedItems.Add(it);
            }
            RecalcPagination();

            ResolvedGlassStyle curStyle = ThemeEngine.Resolve(ActiveTheme, FollowsFestival);

            // Build fixed left pinned zone (never moves during loop scroll or wheel paging!)
            _unpinnedOrder.Reset(_unpinnedItems);
            _pinnedOrder.Reset(_pinnedItems);
            if (_pinnedCanvas != null && _pinnedItems.Count > 0)
            {
                _pinnedCanvas.Width = _pinnedItems.Count * SlotPitch;
                _pinnedCanvas.Height = CurrentDockHeight;
                _pinnedCanvas.Visibility = Visibility.Visible;
                for (int pi = 0; pi < _pinnedItems.Count; pi++)
                {
                    DockItemConfig pItem = _pinnedItems[pi];
                    ConveyorSlot pSlot = CreateSlotVisual(pItem, pi, pi * SlotPitch, curStyle);
                    _pinnedSlots.Add(pSlot);
                    _pinnedCanvas.Children.Add(pSlot.Root);
                }
            }
            else if (_pinnedCanvas != null)
            {
                _pinnedCanvas.Width = 0;
                _pinnedCanvas.Visibility = Visibility.Collapsed;
            }
            if (_pinnedDivider != null)
            {
                _pinnedDivider.Height = Math.Max(26.0, CurrentDockHeight - 36.0);
                _pinnedDivider.Visibility = (_pinnedItems.Count > 0 && _unpinnedItems.Count > 0)
                    ? Visibility.Visible : Visibility.Collapsed;
            }

            // Build scrollable/paginated unpinned track
            int baseCount = _unpinnedItems.Count;
            if (baseCount > 0)
            {
                double viewportW = Math.Max(SlotPitch, GetExpectedViewportWidth());
                int repeatCount = 1;
                if (_dockCfg.LoopScrolling)
                {
                    while (baseCount * repeatCount * SlotPitch < viewportW + SlotPitch * 2)
                    {
                        repeatCount++;
                    }
                }

                int totalSlots = baseCount * repeatCount;
                _totalTrackWidth = totalSlots * SlotPitch;

                // Static pages only need their own visual tree. The full logical order remains available.
                for (int i = 0; !IsPagedMode && i < totalSlots; i++)
                {
                    DockItemConfig item = _unpinnedItems[i % baseCount];
                    ConveyorSlot slot = CreateSlotVisual(item, i, i * SlotPitch, curStyle);
                    _slots.Add(slot);
                    _trackCanvas.Children.Add(slot.Root);
                }
            }
            else
            {
                _totalTrackWidth = 0;
            }

            LayoutSlots();
            UpdateRenderingLoopState();
            RefreshRunningIndicatorDots();
            if (_allIconsPopup != null && _allIconsPopup.IsPopupOpenOrOpening)
            {
                _allIconsPopup.RefreshIfOpen();
            }
        }

        private void RealizePage(int first, int end)
        {
            if (_isReorderingIcon || _reorderSlot != null) return;
            if (_realizedStart == first && _slots.Count == end - first) return;
            _trackCanvas.Children.Clear();
            _slots.Clear();
            _realizedStart = first;
            var style = ThemeEngine.Resolve(ActiveTheme, FollowsFestival);
            for (int i = first; i < end; ++i)
            {
                var slot = CreateSlotVisual(_unpinnedItems[i], i, i * SlotPitch, style);
                _slots.Add(slot);
                _trackCanvas.Children.Add(slot.Root);
            }
            RefreshRunningIndicatorDots();
        }

        private void LayoutSlots()
        {
            double trackW = _totalTrackWidth;
            if (trackW <= 0) return;

            double viewW = (_scrollViewport != null && _scrollViewport.ActualWidth > 0)
                ? _scrollViewport.ActualWidth : GetExpectedViewportWidth();
            double fadeZone = 44.0;
            double slotCenterOffset = (SlotPitch - 6.0) * 0.5;

            if (_dockCfg.LoopScrolling)
            {
                for (int i = 0; i < _slots.Count; i++)
                {
                    ConveyorSlot slot = _slots[i];
                    slot.Root.Visibility = Visibility.Visible;
                    slot.Root.IsHitTestVisible = true;
                    if (_isReorderingIcon && slot == _reorderSlot)
                    {
                        slot.Root.Opacity = 0.92;
                        continue;
                    }
                    double rawX = slot.BaseX - _scrollOffset;
                    double wrappedX = ((rawX % trackW) + trackW) % trackW;
                    if (wrappedX > trackW - SlotPitch) wrappedX -= trackW;
                    slot.Translate.X = wrappedX;

                    double center = wrappedX + slotCenterOffset;
                    double op = 1.0;
                    if (center < fadeZone) op = center / fadeZone;
                    else if (center > viewW - fadeZone) op = (viewW - center) / fadeZone;
                    if (op < 0.0) op = 0.0;
                    if (op > 1.0) op = 1.0;
                    slot.Root.Opacity = op;
                }
            }
            else if (IsPagedMode)
            {
                RecalcPagination();
                double pageViewW = GetExpectedViewportWidth();
                int startIdx = _currentPage * _itemsPerPage;
                int endIdx = Math.Min(_unpinnedItems.Count, startIdx + _itemsPerPage);
                RealizePage(startIdx, endIdx);
                int countOnPage = Math.Max(0, endIdx - startIdx);
                double pageContentW = countOnPage * SlotPitch;
                double centerPad = (_pinnedItems.Count > 0) ? 0.0 : Math.Max(0.0, (pageViewW - pageContentW) * 0.5);
                double pageOpacity = 0.35 + 0.65 * _pageFadeProgress;

                for (int i = 0; i < _slots.Count; i++)
                {
                    ConveyorSlot slot = _slots[i];
                    if (_isReorderingIcon && slot == _reorderSlot)
                    {
                        slot.Root.Visibility = Visibility.Visible;
                        slot.Root.IsHitTestVisible = true;
                        slot.Root.Opacity = 0.92;
                        continue;
                    }

                    int itemIdx = _unpinnedOrder.Find(slot.Item);
                    if (itemIdx < 0) itemIdx = i;

                    if (itemIdx >= startIdx && itemIdx < endIdx)
                    {
                        int posInPage = itemIdx - startIdx;
                        slot.Translate.X = centerPad + posInPage * SlotPitch + _pageSlideOffset;
                        slot.Root.Visibility = Visibility.Visible;
                        slot.Root.IsHitTestVisible = true;
                        slot.Root.Opacity = pageOpacity;
                    }
                    else
                    {
                        slot.Root.Visibility = Visibility.Collapsed;
                        slot.Root.IsHitTestVisible = false;
                        slot.Root.Opacity = 0.0;
                    }
                }
            }
            else
            {
                double maxScroll = Math.Max(0.0, trackW - viewW);
                if (_scrollOffset < 0.0) _scrollOffset = 0.0;
                if (_scrollOffset > maxScroll) _scrollOffset = maxScroll;

                double centerPad = (maxScroll <= 0.5) ? (viewW - trackW) * 0.5 : 0.0;
                bool canScrollLeft = _scrollOffset > 2.0;
                bool canScrollRight = _scrollOffset < maxScroll - 2.0;

                for (int i = 0; i < _slots.Count; i++)
                {
                    ConveyorSlot slot = _slots[i];
                    slot.Root.Visibility = Visibility.Visible;
                    slot.Root.IsHitTestVisible = true;
                    if (_isReorderingIcon && slot == _reorderSlot)
                    {
                        slot.Root.Opacity = 0.92;
                        continue;
                    }
                    double x = centerPad + slot.BaseX - _scrollOffset;
                    slot.Translate.X = x;

                    double center = x + slotCenterOffset;
                    double op = 1.0;
                    if (canScrollLeft && center < fadeZone) op = center / fadeZone;
                    else if (canScrollRight && center > viewW - fadeZone) op = (viewW - center) / fadeZone;
                    if (x + SlotPitch < 0 || x > viewW) op = 0.0;
                    if (op < 0.0) op = 0.0;
                    if (op > 1.0) op = 1.0;
                    slot.Root.Opacity = op;
                }
            }
        }
    }
}
