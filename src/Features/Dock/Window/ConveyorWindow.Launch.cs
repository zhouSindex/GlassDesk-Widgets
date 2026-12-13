using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    public partial class ConveyorWindow
    {
        private void LaunchItem(DockItemConfig item)
        {
            LaunchItem(item, null);
        }

        private void LaunchItem(DockItemConfig item, ConveyorSlot clickedSlot)
        {
            if (item == null || !item.CanOperate || string.IsNullOrEmpty(item.StableKey)) return;

            DateTime now = DateTime.UtcNow;
            if (string.Equals(_lastLaunchPath, item.StableKey, StringComparison.OrdinalIgnoreCase) &&
                (now - _lastLaunchTime).TotalMilliseconds < 280)
            {
                return;
            }
            _lastLaunchTime = now;
            _lastLaunchPath = item.StableKey;

            if (_activeWindowPicker != null)
            {
                _activeWindowPicker.CloseSafely();
                _activeWindowPicker = null;
            }

            if (!item.IsFileSystem)
            {
                PlayIconBounce(clickedSlot);
                if (SystemItems.Open(item.Kind)) SetBtthSelectedSlot(clickedSlot);
                else MessageBox.Show(L.T("sys_retry"), item.DisplayName, MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Hold Shift while clicking an icon to always launch a brand-new instance directly
            bool shiftHeld = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            DockLaunchPlan launch;
            List<TrackedAppWindow> runningWins;
            try
            {
                launch=DockLaunchPlan.Read(item);
                runningWins=shiftHeld ? null : launch.Windows(null);
            }
            catch (Exception ex)
            {
                MessageBox.Show(L.F("dlg_open_fail_msg", item.DisplayName, ex.Message), L.T("dlg_launch_fail_title"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (runningWins == null || runningWins.Count == 0)
            {
                PlayIconBounce(clickedSlot);
                if (LaunchProcessDirect(item, launch)) SetBtthSelectedSlot(clickedSlot);
                return;
            }

            if (!string.IsNullOrEmpty(launch.WindowExe))
            {
                // An explicit launcher association wakes the frontmost matching window.
                // A second click must not minimize it or start its wrapper again.
                SetBtthSelectedSlot(clickedSlot);
                PlayIconBounce(clickedSlot);
                ActivateOrRecover(item,runningWins[0]);
                return;
            }

            if (runningWins.Count == 1)
            {
                SetBtthSelectedSlot(clickedSlot);
                HandleSingleWindowToggle(item, runningWins[0], clickedSlot);
                return;
            }

            // Multiple windows (>= 2): pop up our sleek glass mini window preview picker near this icon!
            Rect anchorDip = GetSlotScreenRectDip(clickedSlot);
            BitmapSource appIcon = GetCachedIconPublic(item);
            _activeWindowPicker = new AppWindowPickerPopup(
                item.DisplayName,
                appIcon,
                runningWins,
                anchorDip,
                this,
                delegate(TrackedAppWindow picked)
                {
                    SetBtthSelectedSlot(clickedSlot);
                    HandleSingleWindowToggle(item, picked, clickedSlot);
                },
                delegate
                {
                    PlayIconBounce(clickedSlot);
                    if (LaunchProcessDirect(item)) SetBtthSelectedSlot(clickedSlot);
                },
                delegate
                {
                    MinimizeAllAppWindows(item, runningWins, clickedSlot);
                });
            _activeWindowPicker.Show();
        }

        private bool LaunchProcessDirect(DockItemConfig item, DockLaunchPlan checkedLaunch = null)
        {
            try
            {
                var plan=checkedLaunch??DockLaunchPlan.Read(item);
                if(plan.Start==null)
                {
                    InspectLaunch(item,plan);
                    return false;
                }
                if(plan.Script!=null)
                {
                    bool launched=DockScriptRun.TryStart(plan,delegate(string message)
                    {
                        if(!_allowClose) DesignTokens.ShowToast(message,L.T("dock_launch_check"),delegate
                        {
                            if(!_allowClose) InspectLaunch(item,null);
                        },9000);
                    });
                    DesignTokens.ShowToast(L.F("dock_launch_wait",item.DisplayName),null,null,3000);
                    if(!launched)return false;
                }
                else
                {
                    using(Process started=Process.Start(plan.Start)) { }
                }
                ScheduleRunningDotRefreshSoon(650);
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(L.F("dlg_open_fail_msg", item.DisplayName, ex.Message), L.T("dlg_launch_fail_title"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
        }

        private bool ShouldPlayGenieAnimation()
        {
            if (_config != null && !_config.WindowGenieAnimationEnabled) return false;
            if (RenderPerformance.AllowStaticGlassOnly) return false;
            try { if (!SystemParameters.ClientAreaAnimation) return false; } catch (Exception _swEx) { AppLog.Swallow(_swEx, "ConveyorWindow"); }
            return true;
        }

        private Rect GetSlotScreenRectDip(ConveyorSlot slot)
        {
            double sx, sy;
            NativeMethods.GetVisualDpiScale(this, out sx, out sy);
            if (sx <= 0.1) sx = 1.0;
            if (sy <= 0.1) sy = 1.0;

            if (slot != null && slot.Root != null && slot.Root.IsLoaded)
            {
                try
                {
                    MediaPoint tlPx = slot.Root.PointToScreen(new MediaPoint(0, 0));
                    double w = Math.Max(24.0, slot.Root.ActualWidth > 1 ? slot.Root.ActualWidth : slot.Root.Width);
                    double h = Math.Max(24.0, slot.Root.ActualHeight > 1 ? slot.Root.ActualHeight : slot.Root.Height);
                    return new Rect(tlPx.X / sx, tlPx.Y / sy, w, h);
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "ConveyorWindow"); }
            }
            double cx = Left + Math.Max(40.0, Width * 0.5) - 24.0;
            double cy = Top + Math.Max(20.0, Height * 0.5) - 24.0;
            return new Rect(cx, cy, 48.0, 48.0);
        }

        private void PlayIconBounce(ConveyorSlot slot)
        {
            if (slot == null || slot.IconScale == null) return;
            try
            {
                DoubleAnimationUsingKeyFrames kf = new DoubleAnimationUsingKeyFrames();
                kf.KeyFrames.Add(new EasingDoubleKeyFrame(0.84, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(70))));
                kf.KeyFrames.Add(new EasingDoubleKeyFrame(1.16, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(185))));
                kf.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(280))));
                RenderPerformance.ApplyAnimationFrameRate(kf);
                slot.IconScale.BeginAnimation(ScaleTransform.ScaleXProperty, kf);
                slot.IconScale.BeginAnimation(ScaleTransform.ScaleYProperty, kf);
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "ConveyorWindow"); }
        }

        private void HandleSingleWindowToggle(DockItemConfig item, TrackedAppWindow win, ConveyorSlot slot,
            bool minimizeOnly = false)
        {
            if (win == null) return;
            if (!AppWindowTracker.IsCurrentWindow(win))
            {
                if (!minimizeOnly) ActivateOrRecover(item, win);
                return;
            }
            bool useGenie = ShouldPlayGenieAnimation();
            Rect iconDip = GetSlotScreenRectDip(slot);

            if (win.IsMinimized)
            {
                // Minimized -> reverse Genie pop-out from icon & restore to foreground!
                PlayIconBounce(slot);
                if (useGenie)
                {
                    Rect targetPx = AppWindowTracker.GetWindowTargetBoundsPx(win.Hwnd);
                    BitmapSource bmp = AppWindowTracker.TryGetCachedWindowSnapshot(win.Hwnd);
                    if (bmp == null)
                    {
                        bmp = AppWindowTracker.CreateFallbackCardBitmap(GetCachedIconPublic(item), win.Title, 440, 270);
                    }
                    if (!targetPx.IsEmpty && bmp != null)
                    {
                        DateTime request = _lastLaunchTime;
                        WindowGenieStageWindow.Play(
                            this, bmp, targetPx, iconDip, true,
                            null,
                            delegate
                            {
                                if (request == _lastLaunchTime) ActivateOrRecover(item, win);
                            });
                        return;
                    }
                }
                ActivateOrRecover(item, win);
                return;
            }

            if (win.IsForeground)
            {
                // Active foreground -> smooth Genie suction into icon + clean minimize!
                PlayIconBounce(slot);
                if (useGenie)
                {
                    Rect boundsPx;
                    BitmapSource bmp = AppWindowTracker.CaptureWindowBitmap(win.Hwnd, 1280, out boundsPx);
                    if (bmp != null && !boundsPx.IsEmpty)
                    {
                        AppWindowTracker.CacheWindowSnapshot(win.Hwnd, bmp);
                        WindowGenieStageWindow.Play(
                            this, bmp, boundsPx, iconDip, false,
                            delegate { if (AppWindowTracker.IsCurrentWindow(win)) AppWindowTracker.MinimizeWindowInstant(win.Hwnd); },
                            delegate { ScheduleRunningDotRefreshSoon(160); });
                        return;
                    }
                }
                if (AppWindowTracker.IsCurrentWindow(win)) AppWindowTracker.MinimizeWindowInstant(win.Hwnd);
                ScheduleRunningDotRefreshSoon(160);
                return;
            }

            // Running in background -> activate cleanly to foreground!
            PlayIconBounce(slot);
            ActivateOrRecover(item, win);
        }

        private void ActivateOrRecover(DockItemConfig item, TrackedAppWindow win)
        {
            if (_allowClose) return;
            ScheduleRunningDotRefreshSoon(160);
            if (AppWindowTracker.TryActivateOrRestoreWindow(win)) return;

            // The window picker and restore animation both outlive their snapshots.
            // A focus denial never warrants starting a second instance.
            if (!AppWindowTracker.IsCurrentWindow(win))
            {
                try
                {
                    var plan = DockLaunchPlan.Read(item);
                    var current = plan == null ? null : plan.Windows(null);
                    if (current != null && current.Count == 1 &&
                        AppWindowTracker.TryActivateOrRestoreWindow(current[0])) return;
                    if ((current == null || current.Count == 0) && AppWindowTracker.OwnerExited(win))
                    {
                        LaunchProcessDirect(item);
                        return;
                    }
                }
                catch (Exception ex) { AppLog.Warn("Dock.Recheck", "Cannot recheck active window", ex); }
            }
            DesignTokens.ShowToast(L.T("dock_focus_failed"), null, null, 4500);
        }

        private void MinimizeAllAppWindows(DockItemConfig item, List<TrackedAppWindow> wins, ConveyorSlot slot)
        {
            if (wins == null || wins.Count == 0) return;
            TrackedAppWindow hero = null;
            List<TrackedAppWindow> others = new List<TrackedAppWindow>();
            for (int i = 0; i < wins.Count; i++)
            {
                TrackedAppWindow w = wins[i];
                if (w.IsMinimized || !AppWindowTracker.IsCurrentWindow(w)) continue;
                if (hero == null && w.IsForeground) hero = w;
                else others.Add(w);
            }
            if (hero == null && others.Count > 0)
            {
                hero = others[0];
                others.RemoveAt(0);
            }

            for (int i = 0; i < others.Count; i++)
            {
                if (AppWindowTracker.IsCurrentWindow(others[i])) AppWindowTracker.MinimizeWindowInstant(others[i].Hwnd);
            }
            if (hero != null)
            {
                hero.IsForeground = true;
                HandleSingleWindowToggle(item, hero, slot, true);
            }
            else
            {
                ScheduleRunningDotRefreshSoon(160);
            }
        }

        private void ScheduleRunningDotRefreshSoon(int delayMs)
        {
            AppScheduler.ScheduleOnce("dock_rundot_" + _dockCfg.Id, TimeSpan.FromMilliseconds(delayMs), delegate
            {
                if (_allowClose) return;
                RefreshRunningIndicatorDots();
            });
        }

        private void RefreshRunningIndicatorDots()
        {
            if (_allowClose || !IsVisible) return;
            if (RenderPerformance.IsPausedForLock || (_hwnd != IntPtr.Zero && NativeMethods.IsMonitorOccupiedByFullscreenApp(_hwnd))) return;
            if (_pinnedSlots.Count == 0 && _slots.Count == 0) return;

            try
            {
                var snap = AppWindowTracker.ForIndicators();
                double sc = EffectiveScale;
                double dotWRun = Math.Max(5.0, Math.Round(6.0 * sc));
                double dotWFg = Math.Max(10.0, Math.Round(15.0 * sc));

                // Avoid repeated shortcut matching for duplicate wrapped conveyor slots by memoizing per path
                Dictionary<string, int> stateByPath = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

                Action<List<ConveyorSlot>> applyList = delegate(List<ConveyorSlot> list)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        ConveyorSlot s = list[i];
                        if (s == null || s.RunningDot == null || s.Item == null || !s.Item.IsFileSystem || string.IsNullOrEmpty(s.Item.Path)) continue;
                        int state; // 0 = not running, 1 = running, 2 = foreground
                        string observed=s.Item.LaunchOptions!=null && !string.IsNullOrEmpty(s.Item.LaunchOptions.WindowExe)
                            ? s.Item.LaunchOptions.WindowExe : DockLaunchPlan.EntryOf(s.Item);
                        if (!stateByPath.TryGetValue(observed, out state))
                        {
                            state = snap.State(observed, s.Item.DisplayName);
                            stateByPath[observed] = state;
                        }

                        if (state == 0)
                        {
                            if (s.RunningDot.Visibility != Visibility.Collapsed)
                            {
                                s.RunningDot.Visibility = Visibility.Collapsed;
                            }
                        }
                        else
                        {
                            if (s.RunningDot.Visibility != Visibility.Visible)
                            {
                                s.RunningDot.Visibility = Visibility.Visible;
                            }
                            double wantW = (state == 2) ? dotWFg : dotWRun;
                            if (Math.Abs(s.RunningDot.Width - wantW) > 0.4) s.RunningDot.Width = wantW;
                            SolidColorBrush wantBrush = (state == 2) ? RunningDotFg : RunningDotBg;
                            if (s.RunningDot.Background != wantBrush) s.RunningDot.Background = wantBrush;
                        }
                    }
                };

                applyList(_pinnedSlots);
                applyList(_slots);
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "ConveyorWindow"); }
        }
    }
}
