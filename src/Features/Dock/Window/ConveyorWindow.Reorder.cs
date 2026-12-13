using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace GlassDesk
{
    public partial class ConveyorWindow
    {
        private List<ReorderSnapshotEntry> CaptureOrderSnapshot()
        {
            List<ReorderSnapshotEntry> snap = new List<ReorderSnapshotEntry>();
            if (_dockCfg == null || _dockCfg.Items == null) return snap;
            for (int i = 0; i < _dockCfg.Items.Count; i++)
            {
                DockItemConfig it = _dockCfg.Items[i];
                if (it == null) continue;
                snap.Add(new ReorderSnapshotEntry { Item = it, IsPinned = it.IsPinned });
            }
            return snap;
        }

        private void PushReorderUndoSnapshot(List<ReorderSnapshotEntry> snapshot)
        {
            if (snapshot == null || snapshot.Count == 0) return;
            if (_reorderUndoStack.Count >= 20)
            {
                List<List<ReorderSnapshotEntry>> keep = new List<List<ReorderSnapshotEntry>>(_reorderUndoStack);
                keep.Reverse();
                while (keep.Count >= 20) keep.RemoveAt(0);
                _reorderUndoStack.Clear();
                for (int i = 0; i < keep.Count; i++) _reorderUndoStack.Push(keep[i]);
            }
            _reorderUndoStack.Push(snapshot);
        }

        public bool UndoLastReorder()
        {
            if (_reorderUndoStack.Count == 0 || _dockCfg == null || _dockCfg.Items == null) return false;
            List<ReorderSnapshotEntry> snap = _reorderUndoStack.Pop();
            List<DockItemConfig> restored = new List<DockItemConfig>();
            for (int i = 0; i < snap.Count; i++)
            {
                ReorderSnapshotEntry e = snap[i];
                if (e.Item != null && _dockCfg.Items.Contains(e.Item))
                {
                    e.Item.IsPinned = e.IsPinned;
                    restored.Add(e.Item);
                }
            }
            // Keep any item added after the snapshot at the tail so nothing is ever lost
            for (int i = 0; i < _dockCfg.Items.Count; i++)
            {
                DockItemConfig cur = _dockCfg.Items[i];
                if (cur != null && !restored.Contains(cur))
                {
                    restored.Add(cur);
                }
            }
            _dockCfg.Items.Clear();
            _dockCfg.Items.AddRange(restored);
            AppDataStore.Save(_config);
            HideUndoReorderPill();
            RebuildTrackPreservingScroll();
            return true;
        }

        public void ToggleItemPinned(DockItemConfig item)
        {
            if (item == null || !item.CanOperate || _dockCfg == null || _dockCfg.Items == null) return;
            PushReorderUndoSnapshot(CaptureOrderSnapshot());
            item.IsPinned = !item.IsPinned;
            NormalizePinnedOrdering();
            AppDataStore.Save(_config);
            RebuildTrackPreservingScroll();
            FlashUndoReorderPill();
        }

        private void NormalizePinnedOrdering()
        {
            if (_dockCfg == null || _dockCfg.Items == null) return;
            List<DockItemConfig> pinned = new List<DockItemConfig>();
            List<DockItemConfig> unpinned = new List<DockItemConfig>();
            for (int i = 0; i < _dockCfg.Items.Count; i++)
            {
                DockItemConfig it = _dockCfg.Items[i];
                if (it == null) continue;
                if (it.IsPinned) pinned.Add(it);
                else unpinned.Add(it);
            }
            _dockCfg.Items.Clear();
            _dockCfg.Items.AddRange(pinned);
            _dockCfg.Items.AddRange(unpinned);
        }

        private void CancelReorder()
        {
            var slot = _reorderSlot;
            var previous = _reorderPreDragSnapshot;
            _reorderSlot = null;
            _reorderPreDragSnapshot = null;
            _isReorderingIcon = _reorderChangedDuringDrag = false;
            if (slot != null && slot.Root.IsMouseCaptured) slot.Root.ReleaseMouseCapture();
            if (previous != null)
            {
                var remaining = new List<DockItemConfig>(_dockCfg.Items);
                _dockCfg.Items.Clear();
                foreach (var entry in previous)
                    if (remaining.Remove(entry.Item)) _dockCfg.Items.Add(entry.Item);
                _dockCfg.Items.AddRange(remaining);
            }
            RebuildTrackPreservingScroll();
        }

        private void OnDockPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape && _reorderSlot != null)
            {
                CancelReorder();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Z && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                if (UndoLastReorder())
                {
                    e.Handled = true;
                }
            }
        }

        private void FlashUndoReorderPill()
        {
            if (_undoReorderPill == null || _reorderUndoStack.Count == 0) return;
            if (_undoReorderText != null) _undoReorderText.Text = L.T("dock_reorder_undo_toast");
            _undoReorderPill.Visibility = Visibility.Visible;
            _undoReorderPill.IsHitTestVisible = true;
            DoubleAnimation fadeIn = new DoubleAnimation(0.95, TimeSpan.FromMilliseconds(130)) { EasingFunction = SharedEaseOut };
            RenderPerformance.ApplyAnimationFrameRate(fadeIn);
            _undoReorderPill.BeginAnimation(UIElement.OpacityProperty, fadeIn);
            if (_undoPillHideTimer == null)
            {
                _undoPillHideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4.5) };
                _undoPillHideTimer.Tick += delegate
                {
                    _undoPillHideTimer.Stop();
                    HideUndoReorderPill();
                };
            }
            _undoPillHideTimer.Stop();
            _undoPillHideTimer.Start();
        }

        private void HideUndoReorderPill()
        {
            if (_undoPillHideTimer != null) _undoPillHideTimer.Stop();
            if (_undoReorderPill == null) return;
            _undoReorderPill.IsHitTestVisible = false;
            _undoReorderPill.BeginAnimation(UIElement.OpacityProperty, null);
            _undoReorderPill.Opacity = 0.0;
            _undoReorderPill.Visibility = Visibility.Collapsed;
        }

        public void OpenOrderManager()
        {
            OrderManagerWindow dlg = new OrderManagerWindow(
                _dockCfg.Items,
                delegate
                {
                    AppDataStore.Save(_config);
                    RebuildTrackPreservingScroll();
                },
                delegate(DockItemConfig item)
                {
                    if (SystemItems.Known(item.Kind)) { SetSystemItem(item.Kind, false); return; }
                    if (!TryRestoreBeforeRemove(item)) return;
                    if (item.IsFileSystem && !_dockCfg.ExcludedShortcutNames.Contains(item.DisplayName))
                    {
                        _dockCfg.ExcludedShortcutNames.Add(item.DisplayName);
                    }
                    _dockCfg.Items.Remove(item);
                    AppDataStore.Save(_config);
                    RebuildTrackPreservingScroll();
                }, GetCachedIconPublic);
            _isModalDialogOpen = true;
            try
            {
                dlg.ShowDialog();
            }
            finally
            {
                _isModalDialogOpen = false;
            }
        }

        private void SyncSlotsOrderDuringDrag(ConveyorSlot draggedSlot)
        {
            if (draggedSlot != null && draggedSlot.Item != null && draggedSlot.Item.IsPinned)
            {
                for (int i = 0; i < _pinnedSlots.Count; i++)
                {
                    ConveyorSlot ps = _pinnedSlots[i];
                    int pi = _pinnedOrder.Find(ps.Item);
                    if (pi < 0) continue;
                    ps.BaseX = pi * SlotPitch;
                    if (!(_isReorderingIcon && ps == _reorderSlot))
                    {
                        ps.Translate.X = ps.BaseX;
                    }
                }
                return;
            }
            // Reassign BaseX according to updated _unpinnedItems order so neighbors glide aside immediately
            int baseCount = _unpinnedItems.Count;
            if (baseCount <= 0) return;

            for (int i = 0; i < _slots.Count; i++)
            {
                ConveyorSlot s = _slots[i];
                int itemIdx = _unpinnedOrder.Find(s.Item);
                if (itemIdx < 0) continue;
                int copyBlock = s.SlotIndex / baseCount;
                s.BaseX = (copyBlock * baseCount + itemIdx) * SlotPitch;
            }
            LayoutSlots();
        }
    }
}
