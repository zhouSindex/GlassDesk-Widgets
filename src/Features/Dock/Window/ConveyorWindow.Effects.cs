using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    public partial class ConveyorWindow
    {
        public bool LaunchBtthEntrance(bool fromLongPress, Action<bool> onFinished)
        {
            if (!IsVisible) return false;
            bool landedTriggered = false;
            if (_frameDecor != null) _frameDecor.SetBtthAwaitingLanding(true);
            bool launched = BtthStageWindow.TryLaunch(
                this,
                delegate
                {
                    double sx, sy;
                    NativeMethods.GetVisualDpiScale(this, out sx, out sy);
                    if (sx <= 0.1) sx = 1.0;
                    if (sy <= 0.1) sy = 1.0;
                    // Visible top-center calyx anchor (D/2, 0) in physical screen pixels (handles negative secondary monitors & reflection!)
                    return new MediaPoint((Left + Width * 0.5) * sx, Top * sy);
                },
                delegate
                {
                    if (_frameDecor == null) return Size.Empty;
                    Size dip = _frameDecor.GetBtthCrownSizeDip();
                    if (dip.IsEmpty) return Size.Empty;
                    double sx, sy;
                    NativeMethods.GetVisualDpiScale(this, out sx, out sy);
                    if (sx <= 0.1) sx = 1.0;
                    if (sy <= 0.1) sy = 1.0;
                    return new Size(dip.Width * sx, dip.Height * sy);
                },
                delegate(double crossfadeAlpha)
                {
                    if (_frameDecor != null) _frameDecor.SetBtthCrossfadeAlpha(crossfadeAlpha);
                },
                delegate(int sessionId)
                {
                    landedTriggered = true;
                    if (_frameDecor != null) _frameDecor.TriggerBtthLandingIgnition();
                    StartBtthLandingQuake();
                    UpdateRenderingLoopState();
                },
                delegate(bool completedOrSkipped)
                {
                    if (!landedTriggered && _frameDecor != null)
                    {
                        _frameDecor.SetBtthSettledFullState();
                    }
                    if (onFinished != null) onFinished(completedOrSkipped);
                },
                fromLongPress);
            if (!launched && _frameDecor != null)
            {
                _frameDecor.SetBtthSettledFullState();
            }
            return launched;
        }

        private List<BlastIconSnapshot> CaptureVisibleIconsForBlast()
        {
            List<BlastIconSnapshot> list = new List<BlastIconSnapshot>();
            if (_trackCanvas == null || _conveyorHost == null || !IsVisible) return list;
            double dpiX = 1.0, dpiY = 1.0;
            PresentationSource src = PresentationSource.FromVisual(this);
            if (src != null && src.CompositionTarget != null)
            {
                dpiX = src.CompositionTarget.TransformToDevice.M11;
                dpiY = src.CompositionTarget.TransformToDevice.M22;
            }
            double viewW = _conveyorHost.ActualWidth;
            double viewH = _conveyorHost.ActualHeight;
            if (viewW < 10 || viewH < 10) return list;

            // Freeze scroll immediately so every icon's return coordinate stays exact!
            _currentSpeed = 0.0;
            _wheelBoost = 0.0;
            _trackCanvas.Opacity = 1.0;

            for (int i = 0; i < _slots.Count; i++)
            {
                ConveyorSlot slot = _slots[i];
                if (slot == null || slot.Root == null || slot.Root.Visibility != Visibility.Visible) continue;
                double sw = slot.Root.ActualWidth > 1 ? slot.Root.ActualWidth : slot.Root.Width;
                double sh = slot.Root.ActualHeight > 1 ? slot.Root.ActualHeight : slot.Root.Height;
                if (double.IsNaN(sw) || double.IsNaN(sh) || sw < 6 || sh < 6) continue;
                double sx = (slot.Translate != null) ? slot.Translate.X : 0.0;
                // Only blast icons actually visible inside the conveyor viewport
                if (sx + sw < 4.0 || sx > viewW - 4.0) continue;

                try
                {
                    MediaPoint screenPx = slot.Root.PointToScreen(new MediaPoint(0, 0));
                    int pw = Math.Max(1, (int)Math.Ceiling(sw * dpiX));
                    int ph = Math.Max(1, (int)Math.Ceiling(sh * dpiY));
                    DrawingVisual dv = new DrawingVisual();
                    using (DrawingContext dc = dv.RenderOpen())
                    {
                        VisualBrush vb = new VisualBrush(slot.Root) { Stretch = Stretch.Fill };
                        dc.DrawRectangle(vb, null, new Rect(0, 0, sw, sh));
                    }
                    RenderTargetBitmap rtb = new RenderTargetBitmap(pw, ph, 96.0 * dpiX, 96.0 * dpiY, PixelFormats.Pbgra32);
                    rtb.Render(dv);
                    rtb.Freeze();
                    list.Add(new BlastIconSnapshot
                    {
                        Image = rtb,
                        ScreenX = screenPx.X / dpiX,
                        ScreenY = screenPx.Y / dpiY,
                        Width = sw,
                        Height = sh
                    });
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "ConveyorWindow"); }
            }

            if (list.Count > 0)
            {
                _easterIconsHidden = true;
                _trackCanvas.Opacity = 0.0;
                _trackCanvas.IsHitTestVisible = false;
            }
            return list;
        }

        private void RestoreIconsAfterBlast()
        {
            _easterIconsHidden = false;
            if (_trackCanvas != null)
            {
                _trackCanvas.Opacity = 1.0;
                _trackCanvas.IsHitTestVisible = true;
            }
            UpdateRenderingLoopState();
        }

        private void SetBtthSelectedSlot(ConveyorSlot selectedSlot)
        {
            if (!(FollowsFestival && FestivalEngine.IsBtthActive()) || selectedSlot == null || selectedSlot.Item == null)
            {
                ClearBtthSelectedSlot();
                return;
            }
            FestivalSettings fset = FestivalEngine.EffectiveSettings;
            bool redM = (fset != null && fset.ReducedFlashMode);
            _btthSelectedItemPath = selectedSlot.Item.StableKey;
            for (int i = 0; i < _pinnedSlots.Count; i++)
            {
                if (_pinnedSlots[i].BtthHover != null)
                {
                    _pinnedSlots[i].BtthHover.SetSelected(_pinnedSlots[i] == selectedSlot, redM);
                }
            }
            for (int i = 0; i < _slots.Count; i++)
            {
                if (_slots[i].BtthHover != null)
                {
                    _slots[i].BtthHover.SetSelected(_slots[i] == selectedSlot, redM);
                }
            }
        }

        private void ClearBtthSelectedSlot()
        {
            _btthSelectedItemPath = null;
            FestivalSettings fset = FestivalEngine.EffectiveSettings;
            bool redM = (fset != null && fset.ReducedFlashMode);
            for (int i = 0; i < _pinnedSlots.Count; i++)
            {
                if (_pinnedSlots[i].BtthHover != null) _pinnedSlots[i].BtthHover.SetSelected(false, redM);
            }
            for (int i = 0; i < _slots.Count; i++)
            {
                if (_slots[i].BtthHover != null) _slots[i].BtthHover.SetSelected(false, redM);
            }
        }
    }
}
