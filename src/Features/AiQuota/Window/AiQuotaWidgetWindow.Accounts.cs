using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;

namespace GlassDesk
{
    public sealed partial class AiQuotaWidgetWindow
    {
        // ==================== MULTI-ACCOUNT MANAGER & ONE-CLICK OFFICIAL LOGIN DIALOG ====================

        public void OpenCalibrationDialog(string providerOrAccountHint)
        {
            _cfg.EnsureAccountsInitialized();
            string targetId = "";
            if (!string.IsNullOrEmpty(providerOrAccountHint))
            {
                AiQuotaAccountConfig byId = _cfg.FindAccountById(providerOrAccountHint);
                if (byId != null) targetId = byId.Id;
                else
                {
                    for (int i = 0; i < _cfg.Accounts.Count; i++)
                    {
                        if (string.Equals(_cfg.Accounts[i].ProviderKey, providerOrAccountHint, StringComparison.OrdinalIgnoreCase))
                        {
                            targetId = _cfg.Accounts[i].Id;
                            break;
                        }
                    }
                }
            }
            OpenAccountManagerDialog(targetId);
        }

        public void OpenAccountManagerDialog(string initialAccountId)
        {
            _cfg.EnsureAccountsInitialized();

            Window dlg = new Window
            {
                Title = L.T("aiq_mgr_title"),
                Width = 650,
                Height = 492,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ResizeMode = ResizeMode.NoResize,
                Background = new SolidColorBrush(MediaColor.FromRgb(18, 22, 36)),
                Foreground = MediaBrushes.White,
                FontFamily = L.GetUiFontFamily(),
                Topmost = true
            };

            Grid outer = new Grid { Margin = new Thickness(16, 14, 16, 14) };
            outer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(222) });
            outer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            outer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // LEFT PANE: Account list + "+ Add Account" buttons
            Grid leftPane = new Grid();
            leftPane.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            leftPane.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            leftPane.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            TextBlock listHdr = new TextBlock
            {
                Text = L.T("aiq_mgr_list_hdr"),
                FontSize = 13, FontWeight = FontWeights.SemiBold,
                Foreground = MediaBrushes.White, Margin = new Thickness(0, 0, 0, 8)
            };
            Grid.SetRow(listHdr, 0);
            leftPane.Children.Add(listHdr);

            ListBox acctList = new ListBox
            {
                Background = new SolidColorBrush(MediaColor.FromRgb(26, 31, 48)),
                BorderBrush = new SolidColorBrush(MediaColor.FromArgb(75, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Foreground = MediaBrushes.White,
                Padding = new Thickness(3)
            };
            Grid.SetRow(acctList, 1);
            leftPane.Children.Add(acctList);

            StackPanel addBtns = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            TextBlock addLbl = new TextBlock { Text = L.T("aiq_mgr_add_lbl"), FontSize = 10.8, Foreground = new SolidColorBrush(MediaColor.FromRgb(166, 186, 214)), Margin = new Thickness(0, 0, 0, 4) };
            addBtns.Children.Add(addLbl);
            WrapPanel addRow = new WrapPanel();
            Grid.SetRow(addBtns, 2);
            addBtns.Children.Add(addRow);
            leftPane.Children.Add(addBtns);

            Grid.SetColumn(leftPane, 0);
            outer.Children.Add(leftPane);

            // RIGHT PANE: Account detail editor + One-Click Isolated Login + Manual Timer
            ScrollViewer rightScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            StackPanel rightPane = new StackPanel();
            rightScroll.Content = rightPane;
            Grid.SetColumn(rightScroll, 2);
            outer.Children.Add(rightScroll);

            TextBlock detailTitle = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = MediaBrushes.White, Margin = new Thickness(0, 0, 0, 8) };
            rightPane.Children.Add(detailTitle);

            TextBox txtAlias = MakeCalRow(rightPane, L.T("aiq_mgr_alias"), "");
            CheckBox chkVisible = new CheckBox { Content = L.T("aiq_mgr_visible"), Foreground = MediaBrushes.White, Margin = new Thickness(0, 2, 0, 10) };
            rightPane.Children.Add(chkVisible);

            // Official Isolated Login Section
            Border loginCard = new Border
            {
                Background = new SolidColorBrush(MediaColor.FromRgb(26, 34, 54)),
                BorderBrush = new SolidColorBrush(MediaColor.FromArgb(88, 72, 186, 255)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(11, 9, 11, 10),
                Margin = new Thickness(0, 0, 0, 12)
            };
            StackPanel loginSp = new StackPanel();
            TextBlock credStatusTxt = new TextBlock { FontSize = 11.4, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(MediaColor.FromRgb(126, 224, 255)), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 3) };
            TextBlock profPathTxt = new TextBlock { FontSize = 10.0, Foreground = new SolidColorBrush(MediaColor.FromRgb(158, 174, 200)), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
            loginSp.Children.Add(credStatusTxt);
            loginSp.Children.Add(profPathTxt);

            WrapPanel loginActRow = new WrapPanel();
            Button btnLogin = new Button
            {
                Content = L.T("aiq_mgr_btn_login"),
                Padding = new Thickness(12, 6, 12, 6),
                Margin = new Thickness(0, 0, 8, 4),
                Background = new SolidColorBrush(MediaColor.FromRgb(34, 134, 232)),
                Foreground = MediaBrushes.White,
                BorderBrush = new SolidColorBrush(MediaColor.FromRgb(82, 178, 255)),
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand
            };
            Button btnRefreshOne = new Button
            {
                Content = L.T("aiq_mgr_btn_refresh_one"),
                Padding = new Thickness(10, 6, 10, 6),
                Margin = new Thickness(0, 0, 8, 4),
                Cursor = Cursors.Hand
            };
            Button btnDelete = new Button
            {
                Content = L.T("aiq_mgr_btn_delete"),
                Padding = new Thickness(10, 6, 10, 6),
                Margin = new Thickness(0, 0, 0, 4),
                Cursor = Cursors.Hand
            };
            loginActRow.Children.Add(btnLogin);
            loginActRow.Children.Add(btnRefreshOne);
            loginActRow.Children.Add(btnDelete);
            loginSp.Children.Add(loginActRow);
            loginCard.Child = loginSp;
            rightPane.Children.Add(loginCard);

            // Manual Calibration / Web / Antigravity Timer Section
            Border manCard = new Border
            {
                Background = new SolidColorBrush(MediaColor.FromRgb(24, 29, 46)),
                BorderBrush = new SolidColorBrush(MediaColor.FromArgb(62, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(11, 9, 11, 10),
                Margin = new Thickness(0, 0, 0, 12)
            };
            StackPanel manSp = new StackPanel();
            CheckBox chkManual = new CheckBox { Content = L.T("aiq_cal_use_manual"), Foreground = MediaBrushes.White, Margin = new Thickness(0, 0, 0, 6) };
            manSp.Children.Add(chkManual);
            manSp.Children.Add(new TextBlock
            {
                Text = L.T("aiq_cal_desc"),
                FontSize = 10.6, Foreground = new SolidColorBrush(MediaColor.FromRgb(166, 184, 210)),
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8)
            });
            TextBox txt5Pct = MakeCalRow(manSp, L.T("aiq_cal_5h_pct"), "100");
            TextBox txt5Min = MakeCalRow(manSp, L.T("aiq_cal_5h_mins"), "300");
            TextBox txt7Pct = MakeCalRow(manSp, L.T("aiq_cal_7d_pct"), "100");
            TextBox txt7Hrs = MakeCalRow(manSp, L.T("aiq_cal_7d_hrs"), "168");
            Button btnStart5h = new Button { Content = L.T("aiq_cal_start_now"), Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 2, 0, 0), Cursor = Cursors.Hand };
            bool resetFive = false;
            btnStart5h.Click += delegate
            {
                chkManual.IsChecked = true;
                txt5Min.Text = "300";
                resetFive = true;
            };
            manSp.Children.Add(btnStart5h);
            manCard.Child = manSp;
            rightPane.Children.Add(manCard);

            // Footer Save / Close buttons
            StackPanel foot = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            Button btnSave = new Button
            {
                Content = L.T("aiq_btn_save"),
                Width = 92, Height = 30, Margin = new Thickness(0, 0, 8, 0),
                Background = new SolidColorBrush(MediaColor.FromRgb(34, 152, 118)),
                Foreground = MediaBrushes.White, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand
            };
            Button btnClose = new Button { Content = L.T("btn_cancel"), Width = 78, Height = 30, Cursor = Cursors.Hand };
            btnClose.Click += delegate { dlg.Close(); };
            foot.Children.Add(btnSave);
            foot.Children.Add(btnClose);
            rightPane.Children.Add(foot);

            string initial5 = "", initial7 = "";
            AiQuotaAccountConfig currentAcc = null;

            Action<string> repopulateList = null;
            Action loadSelectedIntoForm = delegate
            {
                int idx = acctList.SelectedIndex;
                if (idx < 0 || idx >= _cfg.Accounts.Count) { currentAcc = null; return; }
                currentAcc = _cfg.Accounts[idx];
                string provName = AiQuotaMonitorService.GetDefaultDisplayName(currentAcc.ProviderKey);
                detailTitle.Text = provName + (string.IsNullOrWhiteSpace(currentAcc.Label) ? "" : (" · " + currentAcc.Label.Trim()));
                txtAlias.Text = currentAcc.Label ?? "";
                chkVisible.IsChecked = currentAcc.Visible;

                AiProviderSnapshot cachedSnap = _service.GetCachedSnapshot(currentAcc.Id);
                bool liveOk = (cachedSnap != null && (cachedSnap.SourceKind == "live_api" || cachedSnap.SourceKind == "local_log"));
                bool cachedOk = (cachedSnap != null && cachedSnap.SourceKind == "cached_snapshot") || currentAcc.HasCachedSnapshot;
                bool hasCred = liveOk || cachedOk || AiQuotaMonitorService.HasCredentialsForAccount(currentAcc);
                if (liveOk && cachedSnap != null && !string.IsNullOrEmpty(cachedSnap.DetailNote))
                {
                    credStatusTxt.Text = cachedSnap.DetailNote;
                    credStatusTxt.Foreground = new SolidColorBrush(MediaColor.FromRgb(74, 232, 174));
                }
                else if (cachedOk && cachedSnap != null && !string.IsNullOrEmpty(cachedSnap.DetailNote))
                {
                    credStatusTxt.Text = cachedSnap.DetailNote;
                    credStatusTxt.Foreground = new SolidColorBrush(MediaColor.FromRgb(124, 206, 255));
                }
                else if (cachedSnap != null && !string.IsNullOrEmpty(cachedSnap.DetailNote) && cachedSnap.SourceKind == "unlinked")
                {
                    credStatusTxt.Text = cachedSnap.DetailNote;
                    credStatusTxt.Foreground = new SolidColorBrush(MediaColor.FromRgb(255, 206, 112));
                }
                else
                {
                    credStatusTxt.Text = hasCred ? L.T("aiq_mgr_cred_ok") : L.T("aiq_mgr_cred_missing");
                    credStatusTxt.Foreground = new SolidColorBrush(hasCred ? MediaColor.FromRgb(74, 232, 174) : MediaColor.FromRgb(255, 206, 112));
                }

                if (string.Equals(currentAcc.ProviderKey, AiQuotaMonitorService.KeyGemini, StringComparison.OrdinalIgnoreCase))
                {
                    profPathTxt.Text = !string.IsNullOrEmpty(currentAcc.BoundEmail)
                        ? L.F("aiq_mgr_prof_agy_bound", currentAcc.BoundEmail)
                        : L.T("aiq_mgr_prof_agy_unbound");
                }
                else
                {
                    profPathTxt.Text = currentAcc.IsDefaultProfile
                        ? L.T("aiq_mgr_prof_default")
                        : L.F("aiq_mgr_prof_isolated", currentAcc.ProfileDir);
                }
                btnDelete.IsEnabled = (_cfg.Accounts.Count > 1);

                DateTime nowUtc = DateTime.UtcNow;
                chkManual.IsChecked = currentAcc.UseManualOverride;
                double rem5 = AiQuotaMonitorService.ComputeRemainingPercent(currentAcc.FiveHourPercent);
                txt5Pct.Text = Math.Round(rem5 < 0.0 ? 100.0 : rem5).ToString(CultureInfo.InvariantCulture);
                DateTime? r5 = AiQuotaMonitorService.ParseIsoUtc(currentAcc.FiveHourResetIsoUtc);
                int m5 = (r5.HasValue && r5.Value > nowUtc) ? (int)Math.Round((r5.Value - nowUtc).TotalMinutes) : 300;
                txt5Min.Text = m5.ToString(CultureInfo.InvariantCulture);

                double rem7 = AiQuotaMonitorService.ComputeRemainingPercent(currentAcc.SevenDayPercent);
                txt7Pct.Text = Math.Round(rem7 < 0.0 ? 100.0 : rem7).ToString(CultureInfo.InvariantCulture);
                DateTime? r7 = AiQuotaMonitorService.ParseIsoUtc(currentAcc.SevenDayResetIsoUtc);
                int h7 = (r7.HasValue && r7.Value > nowUtc) ? (int)Math.Round((r7.Value - nowUtc).TotalHours) : 168;
                txt7Hrs.Text = h7.ToString(CultureInfo.InvariantCulture);
                if (currentAcc.UseManualOverride)
                {
                    txt5Pct.Text = (r5 <= nowUtc ? 100 : rem5).ToString("0.#",CultureInfo.InvariantCulture);
                    txt7Pct.Text = (r7 <= nowUtc ? 100 : rem7).ToString("0.#",CultureInfo.InvariantCulture);
                    txt5Min.Text = r5 > nowUtc ? r5.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm") : "";
                    txt7Hrs.Text = r7 > nowUtc ? r7.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm") : "";
                }
                initial5 = txt5Min.Text;
                initial7 = txt7Hrs.Text;
                resetFive = false;
            };

            repopulateList = delegate(string selectId)
            {
                acctList.Items.Clear();
                int selIdx = 0;
                for (int i = 0; i < _cfg.Accounts.Count; i++)
                {
                    AiQuotaAccountConfig a = _cfg.Accounts[i];
                    if (string.Equals(a.Id, selectId, StringComparison.OrdinalIgnoreCase)) selIdx = i;
                    MediaColor bc = GetBrandColor(a.ProviderKey);
                    AiProviderSnapshot rowSnap = _service.GetCachedSnapshot(a.Id);
                    bool rowLive = (rowSnap != null && (rowSnap.SourceKind == "live_api" || rowSnap.SourceKind == "local_log" || rowSnap.SourceKind == "cached_snapshot"));
                    bool linked = a.UseManualOverride || a.HasCachedSnapshot || rowLive || AiQuotaMonitorService.HasCredentialsForAccount(a);

                    StackPanel rowSp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 3, 2, 3) };
                    rowSp.Children.Add(new Border
                    {
                        Width = 8, Height = 8, CornerRadius = new CornerRadius(4),
                        Background = new SolidColorBrush(bc), VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(0, 0, 7, 0)
                    });
                    string mainTxt = AiQuotaMonitorService.GetDefaultDisplayName(a.ProviderKey);
                    if (!string.IsNullOrWhiteSpace(a.Label)) mainTxt += " · " + a.Label.Trim();
                    else if (a.IsDefaultProfile) mainTxt += " (" + L.T("aiq_acct_default_lbl") + ")";
                    if (!a.Visible) mainTxt += " [" + L.T("aiq_mgr_hidden_tag") + "]";
                    rowSp.Children.Add(new TextBlock
                    {
                        Text = mainTxt, FontSize = 11.4,
                        Foreground = a.Visible ? MediaBrushes.White : new SolidColorBrush(MediaColor.FromRgb(136, 146, 166)),
                        VerticalAlignment = VerticalAlignment.Center, MaxWidth = 152, TextTrimming = TextTrimming.CharacterEllipsis
                    });
                    rowSp.Children.Add(new Border
                    {
                        Width = 6, Height = 6, CornerRadius = new CornerRadius(3),
                        Background = new SolidColorBrush(linked ? MediaColor.FromRgb(56, 224, 162) : MediaColor.FromRgb(110, 120, 142)),
                        VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0)
                    });
                    acctList.Items.Add(rowSp);
                }
                if (acctList.Items.Count > 0) acctList.SelectedIndex = Math.Max(0, Math.Min(acctList.Items.Count - 1, selIdx));
            };

            acctList.SelectionChanged += delegate { loadSelectedIntoForm(); };

            // Quick "+ ChatGPT" / "+ Claude" / "+ Gemini" isolated account buttons!
            string[,] addDefs = new string[,]
            {
                { AiQuotaMonitorService.KeyChatGpt, "+ ChatGPT" },
                { AiQuotaMonitorService.KeyClaude,  "+ Claude" },
                { AiQuotaMonitorService.KeyGemini,  "+ Gemini" }
            };
            for (int k = 0; k < 3; k++)
            {
                string pk = addDefs[k, 0];
                string btnTxt = addDefs[k, 1];
                Button ab = new Button
                {
                    Content = btnTxt, Padding = new Thickness(7, 4, 7, 4),
                    Margin = new Thickness(0, 0, 5, 4), FontSize = 11, Cursor = Cursors.Hand
                };
                ab.Click += delegate
                {
                    int sameCnt = 1;
                    for (int m = 0; m < _cfg.Accounts.Count; m++)
                        if (string.Equals(_cfg.Accounts[m].ProviderKey, pk, StringComparison.OrdinalIgnoreCase)) sameCnt++;
                    string defLabel = L.F("aiq_mgr_new_alias_fmt", sameCnt);
                    AiQuotaAccountConfig created = AiQuotaAccountConfig.CreateIsolatedAccount(pk, defLabel, AiQuotaMonitorService.ProfilesRootDir);
                    _cfg.Accounts.Add(created);
                    if (_host != null) AppDataStore.Save(_host.Config);
                    RebuildAndRelayout(true);
                    repopulateList(created.Id);
                };
                addRow.Children.Add(ab);
            }

            Func<bool> saveCurrentForm = delegate
            {
                if (currentAcc == null) return false;
                if (chkManual.IsChecked == true)
                {
                    double rem5, rem7;
                    DateTime nowUtc = DateTime.UtcNow;
                    DateTime? r5Utc = currentAcc.UseManualOverride && !resetFive && initial5 == txt5Min.Text
                        ? AiQuotaMonitorService.ParseIsoUtc(currentAcc.FiveHourResetIsoUtc)
                        : AiQuotaMonitorService.ParseFlexibleResetInput(txt5Min.Text, false, 300.0, nowUtc);
                    DateTime? r7Utc = currentAcc.UseManualOverride && initial7 == txt7Hrs.Text
                        ? AiQuotaMonitorService.ParseIsoUtc(currentAcc.SevenDayResetIsoUtc)
                        : AiQuotaMonitorService.ParseFlexibleResetInput(txt7Hrs.Text, true, 168.0, nowUtc);
                    if (!double.TryParse(txt5Pct.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out rem5) || !(rem5 >= 0 && rem5 <= 100) ||
                        !double.TryParse(txt7Pct.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out rem7) || !(rem7 >= 0 && rem7 <= 100) ||
                        (!string.IsNullOrWhiteSpace(txt5Min.Text) && (!r5Utc.HasValue || r5Utc <= nowUtc || r5Utc > nowUtc.AddHours(5))) ||
                        (!string.IsNullOrWhiteSpace(txt7Hrs.Text) && (!r7Utc.HasValue || r7Utc <= nowUtc || r7Utc > nowUtc.AddDays(7))))
                    {
                        MessageBox.Show((L.CurrentLanguage ?? "").StartsWith("zh") ? "请填写 0–100 的余量。重置时间应在未来 5 小时或 7 天内，未知可留空。" :
                            "Enter 0–100 and a future reset within 5 hours or 7 days. Leave unknown times blank.", L.T("aiq_cal_title"));
                        return false;
                    }
                    if (r5Utc <= nowUtc) r5Utc = null;
                    if (r7Utc <= nowUtc) r7Utc = null;
                    currentAcc.FiveHourPercent = Math.Round(100.0 - rem5, 1);
                    currentAcc.FiveHourResetIsoUtc = r5Utc.HasValue ? r5Utc.Value.ToString("o", CultureInfo.InvariantCulture) : "";
                    currentAcc.SevenDayPercent = Math.Round(100.0 - rem7, 1);
                    currentAcc.SevenDayResetIsoUtc = r7Utc.HasValue ? r7Utc.Value.ToString("o", CultureInfo.InvariantCulture) : "";
                }
                else
                {
                    currentAcc.FiveHourPercent = 0.0;
                    currentAcc.FiveHourResetIsoUtc = "";
                    currentAcc.SevenDayPercent = 0.0;
                    currentAcc.SevenDayResetIsoUtc = "";
                }
                currentAcc.Label = (txtAlias.Text ?? "").Trim();
                currentAcc.Visible = (chkVisible.IsChecked == true);
                currentAcc.UseManualOverride = (chkManual.IsChecked == true);
                if (_host != null) AppDataStore.Save(_host.Config);
                RebuildAndRelayout(true);
                repopulateList(currentAcc.Id);
                return true;
            };

            btnSave.Click += delegate { saveCurrentForm(); };

            btnLogin.Click += delegate
            {
                if (currentAcc == null) return;
                if (!saveCurrentForm()) return;
                AiQuotaAccountConfig target = currentAcc;
                if (string.Equals(target.ProviderKey, AiQuotaMonitorService.KeyGemini, StringComparison.OrdinalIgnoreCase) && !target.IsDefaultProfile)
                {
                    MessageBoxResult confirm = MessageBox.Show(
                        L.T("aiq_mgr_agy_switch_confirm"),
                        L.T("aiq_mgr_title"),
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Information);
                    if (confirm != MessageBoxResult.Yes) return;
                }
                string err;
                bool ok = AiQuotaMonitorService.LaunchOfficialAccountLogin(target, delegate
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                    if (_allowClose || !_cfg.Accounts.Contains(target)) return;
                    _service.RefreshSingleAccountAsync(target, _cfg, true, delegate
                    {
                        try
                        {
                            Dispatcher.BeginInvoke(new Action(delegate
                            {
                                RefreshUiFromSnapshots(DateTime.UtcNow);
                                if (dlg.IsVisible && currentAcc == target) { repopulateList(target.Id); loadSelectedIntoForm(); }
                            }));
                        }
                        catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaWidgetWindow"); }
                    }, delegate
                    {
                        try
                        {
                            if (_host != null) Dispatcher.BeginInvoke(new Action(delegate { AppDataStore.SaveDeferred(_host.Config, 300); }));
                        }
                        catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaWidgetWindow"); }
                    });
                    }));
                }, out err);
                if (!ok && !string.IsNullOrEmpty(err))
                {
                    MessageBox.Show(err, L.T("aiq_mgr_title"), MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            };

            btnRefreshOne.Click += delegate
            {
                if (currentAcc == null) return;
                if (!saveCurrentForm()) return;
                AiQuotaAccountConfig target = currentAcc;
                _service.RefreshSingleAccountAsync(target, _cfg, false, delegate
                {
                    try
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            RefreshUiFromSnapshots(DateTime.UtcNow);
                            if (dlg.IsVisible && currentAcc == target) { repopulateList(target.Id); loadSelectedIntoForm(); }
                        }));
                    }
                    catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaWidgetWindow"); }
                }, delegate
                {
                    try
                    {
                        if (_host != null) Dispatcher.BeginInvoke(new Action(delegate { AppDataStore.SaveDeferred(_host.Config, 300); }));
                    }
                    catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaWidgetWindow"); }
                });
            };

            btnDelete.Click += delegate
            {
                if (currentAcc == null || _cfg.Accounts.Count <= 1) return;
                AiQuotaAccountConfig remTarget = currentAcc;
                _cfg.Accounts.Remove(remTarget);
                if (_host != null) AppDataStore.Save(_host.Config);
                RebuildAndRelayout(true);
                repopulateList(_cfg.Accounts.Count > 0 ? _cfg.Accounts[0].Id : "");
            };

            repopulateList(string.IsNullOrEmpty(initialAccountId) && _cfg.Accounts.Count > 0 ? _cfg.Accounts[0].Id : initialAccountId);
            dlg.Content = outer;
            dlg.ShowDialog();
        }

        private static TextBox MakeCalRow(StackPanel parent, string label, string defVal)
        {
            Grid g = new Grid { Margin = new Thickness(0, 0, 0, 7) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(136) });
            TextBlock tb = new TextBlock { Text = label, FontSize = 11.4, VerticalAlignment = VerticalAlignment.Center, Foreground = MediaBrushes.White };
            Grid.SetColumn(tb, 0);
            g.Children.Add(tb);
            TextBox box = new TextBox { Text = defVal, Padding = new Thickness(6, 3, 6, 3), FontSize = 11.8 };
            Grid.SetColumn(box, 1);
            g.Children.Add(box);
            parent.Children.Add(g);
            return box;
        }
    }
}
