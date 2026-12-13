using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using MediaBrush = System.Windows.Media.Brush;
using MediaColor = System.Windows.Media.Color;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    public sealed partial class AiQuotaWidgetWindow
    {
        // ==================== POLLING, 1-SECOND COUNTDOWN & ANIMATION ====================

        public void TriggerPollNow(bool userRequest = false)
        {
            if (_allowClose || _previewOverrideSnapshots != null || (userRequest && _service.IsRefreshing)) return;
            _service.RequestRefresh(_cfg, delegate
            {
                if (!_allowClose) RefreshUiFromSnapshots(DateTime.UtcNow);
            }, delegate
            {
                if (_host != null && !_allowClose) AppDataStore.SaveDeferred(_host.Config, 400);
            }, userRequest);
        }

        internal void UpdatePolling()
        {
            if (_pollTimer != null) _pollTimer.Stop();
            SyncTimersAndLoop();
        }

        private void SyncTimersAndLoop()
        {
            bool active = IsVisible && _cfg.Enabled && !_isFullscreenSuppressed;
            if (active)
            {
                if (_secondTimer == null)
                {
                    _secondTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.0) };
                    _secondTimer.Tick += delegate { if (!RenderPerformance.IsPausedForLock) TickCountdowns(DateTime.UtcNow); };
                }
                if (!_secondTimer.IsEnabled) _secondTimer.Start();

                if (_pollTimer == null)
                {
                    _pollTimer = new DispatcherTimer();
                    _pollTimer.Tick += delegate { if (_cfg.AutoSyncLocalCli && !RenderPerformance.IsPausedForLock) TriggerPollNow(); };
                }
                _pollTimer.Interval = TimeSpan.FromMinutes(Math.Max(1, Math.Min(30, _cfg.RefreshIntervalMinutes)));
                if (!_cfg.AutoSyncLocalCli) _pollTimer.Stop();
                else if (!_pollTimer.IsEnabled) _pollTimer.Start();
            }
            else
            {
                if (_secondTimer != null && _secondTimer.IsEnabled) _secondTimer.Stop();
                if (_pollTimer != null && _pollTimer.IsEnabled) _pollTimer.Stop();
            }
            SyncRenderLoopOnly();
        }

        private void SyncRenderLoopOnly()
        {
            bool need = (_chrome != null) && _chrome.NeedsAnimationTick(IsVisible && _cfg.Enabled, _isFullscreenSuppressed, IsMouseOver);
            if (need && !_renderingHooked)
            {
                _lastFrameSec = _sw.Elapsed.TotalSeconds;
                FrameClock.Request(this, OnRenderTick);
                _renderingHooked = true;
            }
            else if (!need && _renderingHooked)
            {
                FrameClock.Release(this);
                _renderingHooked = false;
            }
        }

        private void OnRenderTick(object sender, EventArgs e)
        {
            if (!IsVisible || _isDragging || RenderPerformance.IsPausedForLock) { SyncRenderLoopOnly(); return; }
            double now = _sw.Elapsed.TotalSeconds;
            double dt;
            if (!RenderPerformance.ShouldRenderFrame(now, ref _lastFrameSec, out dt)) return;
            if (_chrome != null) _chrome.Tick(dt, now, IsMouseOver);
            SyncRenderLoopOnly();
        }

        internal void SetSimulatedPreview(List<AiProviderSnapshot> snapshots, DateTime refNowUtc)
        {
            _previewOverrideSnapshots = snapshots;
            if (snapshots != null && snapshots.Count > 0)
            {
                _cfg.Accounts = new List<AiQuotaAccountConfig>();
                for (int i = 0; i < snapshots.Count; i++)
                {
                    AiProviderSnapshot s = snapshots[i];
                    _cfg.Accounts.Add(new AiQuotaAccountConfig
                    {
                        Id = string.IsNullOrEmpty(s.AccountId) ? ("sim-" + i) : s.AccountId,
                        ProviderKey = s.ProviderKey,
                        Label = s.AccountLabel ?? "",
                        Visible = true
                    });
                }
            }
            RebuildCardsIfNeeded(true);
            ApplyScaledDimensions();
            ApplyTheme(false);
            RefreshUiFromSnapshots(refNowUtc);
        }

        private static string PercentLabel(double value)
        {
            if (value < 0) return "--%";
            if (value > 0 && value < 0.1) return "<0.1%";
            if (value > 99.9 && value < 100) return ">99.9%";
            return value.ToString("0.#", CultureInfo.InvariantCulture) + "%";
        }

        private static string ResetLabel(double used, DateTime? until, bool pending, DateTime now, bool zh, bool unlinked)
        {
            if (pending) return zh ? "到期 · 待同步" : "Awaiting sync";
            if (used < 0) return unlinked ? L.T("aiq_reset_unlinked") : (zh ? "暂无数据" : "No data");
            if (used == 0 && !until.HasValue) return zh ? "满额待用" : "Full";
            return AiQuotaMonitorService.FormatResetSummary(until, now, zh);
        }

        private static void UpdateCountdown(AccountCardUi card, DateTime now, bool zh)
        {
            var s = card.Current;
            if (s == null) return;
            bool offline = s.SourceKind == "unlinked";
            string five = s.WeeklyBlocked ? (zh ? "周限额已用尽" : "Weekly limit reached")
                : ResetLabel(s.FiveHourPercent, s.FiveHourResetUtc, s.FivePending, now, zh, offline);
            string week = ResetLabel(s.SevenDayPercent, s.SevenDayResetUtc, s.WeekPending, now, zh, offline);
            if (card.FiveResetLbl.Text != five) card.FiveResetLbl.Text = five;
            if (card.SevenResetLbl.Text != week) card.SevenResetLbl.Text = week;
        }

        private void TickCountdowns(DateTime now)
        {
            bool expired = now >= _nextBoundary;
            if (expired || now < _lastClock || (_lastClock != DateTime.MinValue && now - _lastClock > TimeSpan.FromMinutes(1)))
            {
                RefreshUiFromSnapshots(now);
                if (_previewOverrideSnapshots == null && _cfg.AutoSyncLocalCli && !_service.IsRefreshing)
                    TriggerPollNow();
                return;
            }
            _lastClock = now;
            if (_cfg.CompactMode) return;
            bool zh = (L.CurrentLanguage ?? "").StartsWith("zh", StringComparison.OrdinalIgnoreCase);
            foreach (var card in _cards) UpdateCountdown(card, now, zh);
        }

        private void RefreshUiFromSnapshots(DateTime nowUtc)
        {
            _nextBoundary = DateTime.MaxValue;
            _lastClock = nowUtc;
            List<AiProviderSnapshot> snaps = _previewOverrideSnapshots ?? _service.GetEffectiveSnapshots(_cfg, nowUtc);
            Dictionary<string, AiProviderSnapshot> byId = new Dictionary<string, AiProviderSnapshot>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < snaps.Count; i++)
            {
                var row = _previewOverrideSnapshots == null ? snaps[i] : AiQuotaMonitorService.ApplyAccountManualAndRollover(snaps[i], null, nowUtc);
                if (!string.IsNullOrEmpty(row.AccountId)) byId[row.AccountId] = row;
                if (row.FiveHourResetUtc < _nextBoundary) _nextBoundary = row.FiveHourResetUtc.Value;
                if (row.SevenDayResetUtc < _nextBoundary) _nextBoundary = row.SevenDayResetUtc.Value;
            }

            bool isZh = (L.CurrentLanguage != null && L.CurrentLanguage.StartsWith("zh", StringComparison.OrdinalIgnoreCase));
            List<string> compactParts = new List<string>();
            double trackW = Math.Max(120.0, BaseWidth - 44.0);

            for (int i = 0; i < _cards.Count; i++)
            {
                AccountCardUi ui = _cards[i];
                AiProviderSnapshot s;
                if (!byId.TryGetValue(ui.AccountId, out s)) continue;

                ui.Current = s;
                UpdateCountdown(ui, nowUtc, isZh);
                string srcTxt;
                MediaColor badgeColor;
                if (s.SourceKind == "live_api") { srcTxt = L.T("aiq_src_api"); badgeColor = MediaColor.FromRgb(42, 226, 174); }
                else if (s.SourceKind == "cached_snapshot") { srcTxt = L.T("aiq_src_cached"); badgeColor = MediaColor.FromRgb(124, 196, 255); }
                else if (s.SourceKind == "local_log") { srcTxt = L.T("aiq_src_log"); badgeColor = MediaColor.FromRgb(94, 194, 255); }
                else if (s.SourceKind == "manual") { srcTxt = L.T("aiq_src_manual"); badgeColor = MediaColor.FromRgb(255, 198, 92); }
                else { srcTxt = L.T("aiq_src_unlinked"); badgeColor = MediaColor.FromRgb(166, 176, 196); }

                if (s.FivePending || s.WeekPending)
                    srcTxt = isZh ? "待同步" : "Pending";
                ui.StatusLbl.Text = srcTxt;
                ui.StatusLbl.Foreground = new SolidColorBrush(_lastIsDark ? badgeColor : MediaColor.FromRgb(40, 52, 76));
                ui.Card.ToolTip = !string.IsNullOrEmpty(s.DetailNote) ? s.DetailNote : L.T("aiq_tip_accounts");

                if (s.ProviderKey == "chatgpt" && s.SourceKind != "unlinked" && s.SourceKind != "manual")
                    ui.Card.ToolTip = (isZh ? "显示 Codex 使用额度，不代表所有 ChatGPT 模型。\n" : "Codex limits only, not all ChatGPT models.\n") + ui.Card.ToolTip;
                if (s.ServerBlocked && !s.WeeklyBlocked)
                    ui.Card.ToolTip = (string)ui.Card.ToolTip + (isZh ? "\n服务端当前已限额" : "\nUsage blocked by provider");
                double rem5 = AiQuotaMonitorService.ComputeRemainingPercent(s.FiveHourPercent);
                ui.FivePctLbl.Text = PercentLabel(rem5);
                double w5 = (ui.FiveTrack.ActualWidth > 20.0) ? ui.FiveTrack.ActualWidth : trackW;
                ui.FiveFill.Tag = Math.Max(0, rem5) / 100;
                ui.FiveFill.Width = w5 * (double)ui.FiveFill.Tag;
                if (ui.LastFive != rem5) ui.FiveFill.Background = BuildRemainingGaugeBrush(ui.BrandColor, rem5);
                ui.LastFive = rem5;

                double rem7 = AiQuotaMonitorService.ComputeRemainingPercent(s.SevenDayPercent);
                ui.SevenPctLbl.Text = PercentLabel(rem7);
                double w7 = (ui.SevenTrack.ActualWidth > 20.0) ? ui.SevenTrack.ActualWidth : trackW;
                ui.SevenFill.Tag = Math.Max(0, rem7) / 100;
                ui.SevenFill.Width = w7 * (double)ui.SevenFill.Tag;
                if (ui.LastSeven != rem7) ui.SevenFill.Background = BuildRemainingGaugeBrush(ui.BrandColor, rem7);
                ui.LastSeven = rem7;

                string shortTag = (s.ProviderKey == AiQuotaMonitorService.KeyClaude) ? "C" : ((s.ProviderKey == AiQuotaMonitorService.KeyGemini) ? "G" : "O");
                if (!string.IsNullOrWhiteSpace(s.AccountLabel) && s.AccountLabel.Trim().Length <= 3) shortTag += s.AccountLabel.Trim();
                compactParts.Add(shortTag + " " + (isZh ? "余" : "") + ui.FivePctLbl.Text);
            }

            if (_compactSummaryTxt != null)
            {
                _compactSummaryTxt.Text = string.Join(" · ", compactParts.ToArray());
                _compactSummaryTxt.ToolTip = _compactSummaryTxt.Text;
            }
        }

        private static MediaBrush BuildRemainingGaugeBrush(MediaColor brand, double remainingPct)
        {
            MediaColor c1, c2;
            if (remainingPct >= 0.0 && remainingPct <= 10.0)
            {
                c1 = MediaColor.FromRgb(255, 118, 64);
                c2 = MediaColor.FromRgb(255, 58, 92);
            }
            else if (remainingPct >= 0.0 && remainingPct <= 28.0)
            {
                c1 = MediaColor.FromRgb(255, 206, 76);
                c2 = MediaColor.FromRgb(255, 134, 58);
            }
            else
            {
                c1 = MediaColor.FromRgb(
                    (byte)Math.Min(255, brand.R + 28),
                    (byte)Math.Min(255, brand.G + 28),
                    (byte)Math.Min(255, brand.B + 28));
                c2 = brand;
            }
            LinearGradientBrush lg = new LinearGradientBrush(c1, c2, new MediaPoint(0, 0.5), new MediaPoint(1, 0.5));
            lg.Freeze();
            return lg;
        }
    }
}
