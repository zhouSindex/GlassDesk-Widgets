using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaImage = System.Windows.Controls.Image;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    public partial class ConveyorWindow
    {
        private void MoveSlotKeyboardFocus(ConveyorSlot current, int delta)
        {
            List<ConveyorSlot> visible = new List<ConveyorSlot>();
            for (int i = 0; i < _pinnedSlots.Count; i++)
            {
                if (_pinnedSlots[i].Root != null && _pinnedSlots[i].Root.Visibility == Visibility.Visible)
                {
                    visible.Add(_pinnedSlots[i]);
                }
            }
            for (int i = 0; i < _slots.Count; i++)
            {
                ConveyorSlot s = _slots[i];
                if (s.Root != null && s.Root.Visibility == Visibility.Visible && s.Root.Opacity > 0.15)
                {
                    visible.Add(s);
                }
            }
            if (visible.Count == 0) return;
            int idx = visible.IndexOf(current);
            if (idx < 0) idx = 0;
            int next = ((idx + delta) % visible.Count + visible.Count) % visible.Count;
            try { visible[next].Root.Focus(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "ConveyorWindow"); }
        }

        private ConveyorSlot CreateSlotVisual(DockItemConfig item, int slotIndex, double baseX, ResolvedGlassStyle curStyle)
        {
            ConveyorSlot slot = new ConveyorSlot { SlotIndex = slotIndex, Item = item, BaseX = baseX };
            bool showRefl = RenderPerformance.IsReflectionVisibleForDock(EffectiveVisualDock);
            string quality = RenderPerformance.GetEffectiveReflectionQuality(EffectiveVisualDock);
            double sc = EffectiveScale;
            double slotH = CurrentDockHeight - Math.Round(10.0 * sc);
            double slotPad = Math.Max(4.0, Math.Round(6.0 * sc));

            Border root = new Border
            {
                Width = SlotPitch - slotPad,
                Height = slotH,
                Background = MediaBrushes.Transparent,
                Cursor = Cursors.Hand,
                Focusable = true,
                FocusVisualStyle = null,
                ToolTip = L.F("dock_icon_tip", item.DisplayName)
            };
            root.IsEnabled = item.CanOperate;
            ToolTipService.SetInitialShowDelay(root, 120);

            TranslateTransform translate = new TranslateTransform(baseX, Math.Round(4.0 * sc));
            root.RenderTransform = translate;

            Grid inner = new Grid { ClipToBounds = false };
            Border highlight = new Border
            {
                CornerRadius = new CornerRadius(Math.Round(12.0 * sc)),
                Background = SlotRestBg,
                BorderBrush = SlotRestBg,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(1, 2, 1, 2)
            };
            inner.Children.Add(highlight);

            StarryHoverOverlayElement starryHover = new StarryHoverOverlayElement
            {
                Margin = new Thickness(2, 4, 2, 8)
            };
            inner.Children.Add(starryHover);

            bool hideNames = _dockCfg.HideAppNames;
            double iconPx = Math.Round((hideNames ? 46.0 : 40.0) * sc);

            BtthHoverRingElement btthHover = new BtthHoverRingElement
            {
                Margin = new Thickness(2, 4, 2, 4)
            };
            btthHover.SetIconMetrics(iconPx, hideNames);
            inner.Children.Add(btthHover);

            StackPanel sp = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            double reflH = ScaledReflectionVisualHeight;
            MediaImage img = new MediaImage
            {
                Width = iconPx,
                Height = iconPx,
                Margin = hideNames
                    ? (showRefl ? new Thickness(0, Math.Round(3.0 * sc), 0, 0) : new Thickness(0))
                    : (showRefl ? new Thickness(0, Math.Round(3.0 * sc), 0, 0) : new Thickness(0, Math.Round(4.0 * sc), 0, Math.Round(3.0 * sc))),
                Source = GetCachedIconPublic(item),
                RenderTransformOrigin = new MediaPoint(0.5, 0.5)
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            ScaleTransform scale = new ScaleTransform(1.0, 1.0);
            img.RenderTransform = scale;
            sp.Children.Add(img);

            if (showRefl)
            {
                BitmapSource reflBmp = GetCachedReflection(item, quality);
                if (reflBmp != null)
                {
                    Grid reflBox = new Grid
                    {
                        Width = iconPx + Math.Round(4.0 * sc),
                        Height = reflH,
                        Margin = hideNames ? new Thickness(0, -1, 0, 0) : new Thickness(0, -1, 0, 1),
                        ClipToBounds = true,
                        IsHitTestVisible = false
                    };

                    // Subtle glassy waterline shimmer (shared frozen brush - zero per-slot allocation!)
                    Border waterLine = new Border
                    {
                        Height = 1,
                        Width = Math.Round(iconPx * 0.88),
                        VerticalAlignment = VerticalAlignment.Top,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Background = SharedWaterLineBrush
                    };
                    reflBox.Children.Add(waterLine);

                    if (string.Equals(quality, "high", StringComparison.OrdinalIgnoreCase))
                    {
                        // High quality: 5 horizontal ripple slices animated independently at 60fps
                        int sliceCount = 5;
                        StackPanel slicesPanel = new StackPanel
                        {
                            Orientation = Orientation.Vertical,
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Top
                        };
                        TranslateTransform[] sliceTfs = new TranslateTransform[sliceCount];
                        int pxW = reflBmp.PixelWidth;
                        int pxH = reflBmp.PixelHeight;
                        double sliceDisplayH = reflH / sliceCount;

                        for (int sIdx = 0; sIdx < sliceCount; sIdx++)
                        {
                            int y0 = (int)Math.Floor((double)sIdx * pxH / sliceCount);
                            int y1 = (int)Math.Floor((double)(sIdx + 1) * pxH / sliceCount);
                            int sh = Math.Max(1, y1 - y0);
                            if (y0 + sh > pxH) sh = pxH - y0;
                            if (sh <= 0) continue;

                            CroppedBitmap sliceBmp = new CroppedBitmap(reflBmp, new Int32Rect(0, y0, pxW, sh));
                            sliceBmp.Freeze();

                            TranslateTransform tf = new TranslateTransform(0, 0);
                            sliceTfs[sIdx] = tf;

                            MediaImage sliceImg = new MediaImage
                            {
                                Width = iconPx,
                                Height = sliceDisplayH,
                                Stretch = Stretch.Fill,
                                Source = sliceBmp,
                                RenderTransform = tf
                            };
                            RenderOptions.SetBitmapScalingMode(sliceImg, BitmapScalingMode.HighQuality);
                            slicesPanel.Children.Add(sliceImg);
                        }

                        slot.RippleSliceTransforms = sliceTfs;
                        reflBox.Children.Add(slicesPanel);
                    }
                    else
                    {
                        // Low (static) or Medium (gentle wave)
                        MediaImage reflImg = new MediaImage
                        {
                            Width = iconPx,
                            Height = reflH,
                            Stretch = Stretch.Fill,
                            Source = reflBmp,
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Top
                        };
                        bool isLow = string.Equals(quality, "low", StringComparison.OrdinalIgnoreCase);
                        RenderOptions.SetBitmapScalingMode(reflImg, isLow ? BitmapScalingMode.LowQuality : BitmapScalingMode.HighQuality);

                        if (!isLow)
                        {
                            TranslateTransform waveTf = new TranslateTransform(0, 0);
                            reflImg.RenderTransform = waveTf;
                            slot.MediumWaveTransform = waveTf;
                        }
                        reflBox.Children.Add(reflImg);
                    }

                    slot.ReflectionHost = reflBox;
                    sp.Children.Add(reflBox);
                }
            }

            TextBlock lbl = new TextBlock
            {
                Text = item.DisplayName,
                FontSize = Math.Max(9.0, Math.Round(11.2 * sc, 1)),
                FontWeight = FontWeights.Medium,
                FontFamily = L.GetUiFontFamily(),
                Foreground = curStyle.PrimaryTextBrush,
                Effect = curStyle.TextShadowEffect,
                MaxWidth = SlotPitch - Math.Round(10.0 * sc),
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Visibility = hideNames ? Visibility.Collapsed : Visibility.Visible
            };
            TextStyles.Role(lbl, 1);
            lbl.ToolTip = lbl.Text;
            sp.Children.Add(lbl);

            inner.Children.Add(sp);

            // Subtle corner pin dot for pinned favorite applications
            if (item.IsPinned)
            {
                inner.Children.Add(new Border
                {
                    Width = 6,
                    Height = 6,
                    CornerRadius = new CornerRadius(3),
                    Background = CreateFrozenBrush(235, 168, 134, 255),
                    BorderBrush = CreateFrozenBrush(215, 255, 255, 255),
                    BorderThickness = new Thickness(0.9),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 5, 6, 0),
                    IsHitTestVisible = false
                });
            }

            // Subtle glowing running indicator pill at the bottom of the slot
            Border runningDot = new Border
            {
                Width = Math.Max(5.0, Math.Round(6.0 * sc)),
                Height = Math.Max(3.0, Math.Round(3.4 * sc)),
                CornerRadius = new CornerRadius(Math.Max(1.5, Math.Round(2.0 * sc))),
                Background = RunningDotBg,
                BorderBrush = RunningDotBorder,
                BorderThickness = new Thickness(0.6),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, Math.Max(0.5, Math.Round(1.0 * sc))),
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false
            };
            inner.Children.Add(runningDot);

            // Floating compact caption shown on mouse hover OR keyboard focus whenever app names are hidden
            Border hoverNamePill = null;
            if (hideNames)
            {
                hoverNamePill = new Border
                {
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(4, 0.5, 4, 1),
                    Background = CreateFrozenBrush(212, 24, 18, 42),
                    BorderBrush = CreateFrozenBrush(115, 255, 255, 255),
                    BorderThickness = new Thickness(0.6),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(0, 0, 0, 1.5),
                    MaxWidth = SlotPitch - 6,
                    Visibility = Visibility.Collapsed,
                    IsHitTestVisible = false,
                    Child = new TextBlock
                    {
                        Text = item.DisplayName ?? "",
                        FontSize = 9.0,
                        FontWeight = FontWeights.Medium,
                        FontFamily = L.GetUiFontFamily(),
                        Foreground = MediaBrushes.White,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        TextAlignment = TextAlignment.Center
                    }
                };
                TextStyles.Role(hoverNamePill, 1);
                inner.Children.Add(hoverNamePill);
            }

            root.Child = inner;

            slot.Root = root;
            slot.Translate = translate;
            slot.IconScale = scale;
            slot.HighlightBg = highlight;
            slot.Label = lbl;
            slot.RunningDot = runningDot;
            slot.BtthHover = btthHover;
            if (FollowsFestival && FestivalEngine.IsBtthActive()
                && !string.IsNullOrEmpty(_btthSelectedItemPath)
                && string.Equals(_btthSelectedItemPath, item.StableKey, StringComparison.OrdinalIgnoreCase))
            {
                FestivalSettings fsetInit = FestivalEngine.EffectiveSettings;
                btthHover.SetSelected(true, fsetInit != null && fsetInit.ReducedFlashMode);
            }

            bool slotHovered = false;
            bool slotFocused = false;
            Action refreshSlotHoverFocus = delegate
            {
                bool active = slotHovered || slotFocused;
                AnimateScale(scale, active ? 1.18 : 1.0, active ? 150 : 180);
                if (active)
                {
                    if (FollowsFestival && FestivalEngine.IsBtthActive())
                    {
                        starryHover.SetState(false, false, false);
                        FestivalSettings fset = FestivalEngine.EffectiveSettings;
                        bool redM = (fset != null && fset.ReducedFlashMode);
                        btthHover.SetActive(true, redM);
                        highlight.Background = SlotRestBg;
                        highlight.BorderBrush = slotFocused ? CreateFrozenBrush(240, 255, 215, 160) : SlotRestBg;
                        highlight.BorderThickness = new Thickness(slotFocused ? 1.4 : 1.0);
                    }
                    else if (FollowsFestival && (StarryThemeRenderer.IsStarryActive() || OceanTheme.Active) && !slotFocused)
                    {
                        btthHover.SetActive(false, false);
                        highlight.Background = SlotRestBg;
                        highlight.BorderBrush = SlotRestBg;
                        starryHover.SetState(true, StarryThemeRenderer.IsCurrentDay(), false);
                    }
                    else
                    {
                        btthHover.SetActive(false, false);
                        starryHover.SetState(false, false, false);
                        highlight.Background = SlotHoverBg;
                        highlight.BorderBrush = slotFocused ? CreateFrozenBrush(240, 184, 146, 255) : SlotHoverBorder;
                        highlight.BorderThickness = new Thickness(slotFocused ? 1.8 : 1.0);
                    }
                }
                else
                {
                    btthHover.SetActive(false, false);
                    starryHover.SetState(false, false, false);
                    highlight.Background = SlotRestBg;
                    highlight.BorderBrush = SlotRestBg;
                    highlight.BorderThickness = new Thickness(1.0);
                }
                if (hoverNamePill != null)
                {
                    hoverNamePill.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
                }
            };

            root.MouseEnter += delegate
            {
                slotHovered = true;
                refreshSlotHoverFocus();
            };

            root.MouseLeave += delegate
            {
                slotHovered = false;
                refreshSlotHoverFocus();
            };

            root.GotKeyboardFocus += delegate
            {
                slotFocused = true;
                refreshSlotHoverFocus();
            };

            root.LostKeyboardFocus += delegate
            {
                slotFocused = false;
                refreshSlotHoverFocus();
            };

            root.PreviewKeyDown += delegate(object s, KeyEventArgs ev)
            {
                if (ev.Key == Key.Enter || ev.Key == Key.Space)
                {
                    if (FollowsFestival && FestivalEngine.IsBtthActive()) btthHover.TriggerClickBurst();
                    LaunchItem(item, slot);
                    ev.Handled = true;
                }
                else if (ev.Key == Key.Right)
                {
                    MoveSlotKeyboardFocus(slot, 1);
                    ev.Handled = true;
                }
                else if (ev.Key == Key.Left)
                {
                    MoveSlotKeyboardFocus(slot, -1);
                    ev.Handled = true;
                }
            };

            root.LostMouseCapture += delegate
            {
                if (_reorderSlot == slot && !root.IsMouseCaptured) CancelReorder();
            };
            root.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev)
            {
                if (Keyboard.Modifiers == ModifierKeys.Alt && !_dockCfg.Locked)
                {
                    StartWindowDrag();
                    ev.Handled = true;
                    return;
                }
                AnimateScale(scale, 0.92, 70);
                _reorderSlot = slot;
                _reorderStartWinX = ev.GetPosition(this).X;
                _reorderOrigSlotX = slot.Translate.X;
                _isReorderingIcon = false;
                _reorderPreDragSnapshot = null;
                _reorderChangedDuringDrag = false;
                root.Focus();
                if (!root.CaptureMouse()) _reorderSlot = null;
                ev.Handled = true;
            };

            root.MouseMove += delegate(object s, MouseEventArgs ev)
            {
                if (_reorderSlot == slot && ev.LeftButton == MouseButtonState.Pressed && root.IsMouseCaptured)
                {
                    List<DockItemConfig> groupList = slot.Item.IsPinned ? _pinnedItems : _unpinnedItems;
                    double curX = ev.GetPosition(this).X;
                    double dx = curX - _reorderStartWinX;
                    if (!_isReorderingIcon && Math.Abs(dx) > 9.0 && groupList.Count > 1)
                    {
                        _isReorderingIcon = true;
                        _reorderPreDragSnapshot = CaptureOrderSnapshot();
                        _reorderChangedDuringDrag = false;
                        Panel.SetZIndex(root, 100);
                        AnimateScale(scale, 1.12, 100);
                        highlight.Background = SlotDragBg;
                        highlight.BorderBrush = SlotDragBorder;
                    }

                    if (_isReorderingIcon)
                    {
                        double newX = _reorderOrigSlotX + dx;
                        slot.Translate.X = newX;

                        // Check if dragged past a neighbor's center within same pinned/unpinned group and swap order live!
                        int curItemIdx = (slot.Item.IsPinned ? _pinnedOrder : _unpinnedOrder).Find(slot.Item);
                        if (curItemIdx >= 0)
                        {
                            double shiftSlots = Math.Round(dx / SlotPitch);
                            if (Math.Abs(shiftSlots) >= 1.0)
                            {
                                int step = shiftSlots > 0 ? 1 : -1;
                                int nextIdx = curItemIdx + step;
                                if (!slot.Item.IsPinned && _dockCfg.LoopScrolling)
                                {
                                    nextIdx = ((nextIdx % groupList.Count) + groupList.Count) % groupList.Count;
                                }
                                else if (!slot.Item.IsPinned && IsPagedMode)
                                {
                                    int pStart = _currentPage * _itemsPerPage;
                                    int pEnd = Math.Min(groupList.Count - 1, pStart + _itemsPerPage - 1);
                                    if (nextIdx < pStart || nextIdx > pEnd) nextIdx = curItemIdx;
                                }
                                if (nextIdx >= 0 && nextIdx < groupList.Count && nextIdx != curItemIdx)
                                {
                                    DockItemConfig moving = groupList[curItemIdx];
                                    groupList.RemoveAt(curItemIdx);
                                    groupList.Insert(nextIdx, moving);
                                    (moving.IsPinned ? _pinnedOrder : _unpinnedOrder).Reset(groupList);
                                    _dockCfg.Items.Clear();
                                    _dockCfg.Items.AddRange(_pinnedItems);
                                    _dockCfg.Items.AddRange(_unpinnedItems);
                                    _reorderChangedDuringDrag = true;

                                    // Update anchor smoothly so continued dragging feels natural
                                    _reorderStartWinX += step * SlotPitch;
                                    _reorderOrigSlotX += step * SlotPitch;

                                    // Update BaseX of matching slots visually on the fly
                                    SyncSlotsOrderDuringDrag(slot);
                                }
                            }
                        }
                        ev.Handled = true;
                    }
                }
            };

            root.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                if (_reorderSlot != slot) return;
                bool wasCaptured = root.IsMouseCaptured;
                bool wasReordering = _isReorderingIcon && _reorderSlot == slot;
                bool changedOrder = _reorderChangedDuringDrag;
                List<ReorderSnapshotEntry> preSnap = _reorderPreDragSnapshot;
                _reorderSlot = null;
                if (wasCaptured) root.ReleaseMouseCapture();
                _isReorderingIcon = false;
                _reorderPreDragSnapshot = null;
                _reorderChangedDuringDrag = false;
                Panel.SetZIndex(root, 0);
                AnimateScale(scale, 1.18, 120);

                if (wasReordering)
                {
                    if (changedOrder && preSnap != null)
                    {
                        PushReorderUndoSnapshot(preSnap);
                        AppDataStore.Save(_config);
                        FlashUndoReorderPill();
                    }
                    RebuildTrackPreservingScroll();
                }
                else if (wasCaptured)
                {
                    if (FollowsFestival && FestivalEngine.IsBtthActive()) btthHover.TriggerClickBurst();
                    LaunchItem(item, slot);
                }
                ev.Handled = true;
            };

            root.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                ShowContextMenu(item);
            };

            return slot;
        }

        private void AnimateScale(ScaleTransform transform, double target, int durationMs)
        {
            DoubleAnimation ax = new DoubleAnimation(target, TimeSpan.FromMilliseconds(durationMs)) { EasingFunction = SharedEaseOut };
            DoubleAnimation ay = new DoubleAnimation(target, TimeSpan.FromMilliseconds(durationMs)) { EasingFunction = SharedEaseOut };
            RenderPerformance.ApplyAnimationFrameRate(ax);
            RenderPerformance.ApplyAnimationFrameRate(ay);
            transform.BeginAnimation(ScaleTransform.ScaleXProperty, ax);
            transform.BeginAnimation(ScaleTransform.ScaleYProperty, ay);
        }
    }
}
