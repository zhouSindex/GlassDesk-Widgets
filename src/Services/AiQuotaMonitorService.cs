using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace GlassDesk
{
    public sealed class AiProviderSnapshot
    {
        public string AccountId;         // Unique account slot id (e.g. "default-chatgpt" or "acc-chatgpt-a1b2c3d4")
        public string AccountLabel;      // Optional nickname (e.g. "主号" | "副号" | "工作号")
        public string ProviderKey;       // "claude" | "gemini" | "chatgpt"
        public string DisplayName;       // "Claude" | "Gemini" | "ChatGPT"
        public double FiveHourPercent;   // Consumed 0..100 (or -1 if unknown/unlinked)
        public DateTime? FiveHourResetUtc;
        public double SevenDayPercent;   // Consumed 0..100 (or -1 if unknown/unlinked)
        public DateTime? SevenDayResetUtc;
        public string SourceKind;        // "live_api" | "local_log" | "manual" | "unlinked"
        public string PlanLabel;
        public string DetailNote;
        public DateTime LastUpdatedUtc;

        public AiProviderSnapshot Clone()
        {
            return new AiProviderSnapshot
            {
                AccountId = AccountId,
                AccountLabel = AccountLabel,
                ProviderKey = ProviderKey,
                DisplayName = DisplayName,
                FiveHourPercent = FiveHourPercent,
                FiveHourResetUtc = FiveHourResetUtc,
                SevenDayPercent = SevenDayPercent,
                SevenDayResetUtc = SevenDayResetUtc,
                SourceKind = SourceKind,
                PlanLabel = PlanLabel,
                DetailNote = DetailNote,
                LastUpdatedUtc = LastUpdatedUtc
            };
        }
    }

    /// <summary>
    /// Zero-dependency, local-first Multi-Account AI Quota Monitor for Claude, Gemini, and ChatGPT (Codex).
    /// Supports:
    /// 1) Strictly isolated multi-account profiles via official CLI environment variables
    ///    (`CODEX_HOME`, `CLAUDE_CONFIG_DIR`, `GEMINI_CLI_HOME`) so multiple accounts coexist without clobbering each other.
    /// 2) One-click official CLI browser OAuth login (auto-installs official npm CLI package if missing, never handles passwords).
    /// 3) Strict 100% honest reporting: ZERO file-count guesswork; unlinked accounts always show --% unless user enables Manual Timer.
    /// </summary>
    public sealed class AiQuotaMonitorService
    {
        public const string KeyClaude = "claude";
        public const string KeyGemini = "gemini";
        public const string KeyChatGpt = "chatgpt";

        private readonly object _lock = new object();
        private readonly Dictionary<string, AiProviderSnapshot> _snapshotsByAccountId = new Dictionary<string, AiProviderSnapshot>(StringComparer.OrdinalIgnoreCase);
        private volatile bool _isRefreshing = false;

        public bool IsRefreshing { get { return _isRefreshing; } }

        public static string ProfilesRootDir
        {
            get
            {
                string dir = Path.Combine(AppDataStore.DataDir, "ai_profiles");
                AppDataStore.EnsureDirectory(dir);
                return dir;
            }
        }

        private static AiProviderSnapshot CreateEmpty(string accountId, string accountLabel, string providerKey)
        {
            return new AiProviderSnapshot
            {
                AccountId = accountId ?? ("default-" + providerKey),
                AccountLabel = accountLabel ?? "",
                ProviderKey = providerKey,
                DisplayName = GetDefaultDisplayName(providerKey),
                FiveHourPercent = -1.0,
                SevenDayPercent = -1.0,
                SourceKind = "unlinked",
                PlanLabel = "",
                DetailNote = "",
                LastUpdatedUtc = DateTime.MinValue
            };
        }

        public static string GetDefaultDisplayName(string providerKey)
        {
            if (string.Equals(providerKey, KeyClaude, StringComparison.OrdinalIgnoreCase)) return "Claude";
            if (string.Equals(providerKey, KeyGemini, StringComparison.OrdinalIgnoreCase)) return "Gemini";
            if (string.Equals(providerKey, KeyChatGpt, StringComparison.OrdinalIgnoreCase)) return "ChatGPT";
            return providerKey ?? "AI";
        }

        public AiProviderSnapshot GetCachedSnapshot(string accountId)
        {
            if (string.IsNullOrEmpty(accountId)) return null;
            lock (_lock)
            {
                AiProviderSnapshot s;
                return _snapshotsByAccountId.TryGetValue(accountId, out s) ? s.Clone() : null;
            }
        }

        public List<AiProviderSnapshot> GetEffectiveSnapshots(AiQuotaWidgetSettings cfg, DateTime nowUtc)
        {
            List<AiProviderSnapshot> list = new List<AiProviderSnapshot>();
            if (cfg == null) cfg = AiQuotaWidgetSettings.CreateDefault();
            cfg.EnsureAccountsInitialized();

            lock (_lock)
            {
                for (int i = 0; i < cfg.Accounts.Count; i++)
                {
                    AiQuotaAccountConfig acc = cfg.Accounts[i];
                    if (acc == null) continue;
                    AiProviderSnapshot live;
                    if (!_snapshotsByAccountId.TryGetValue(acc.Id, out live))
                    {
                        live = acc.HasCachedSnapshot
                            ? BuildCachedSnapshot(acc, nowUtc)
                            : CreateEmpty(acc.Id, acc.Label, acc.ProviderKey);
                    }
                    list.Add(ApplyAccountManualAndRollover(live, acc, nowUtc));
                }
            }
            return list;
        }

        /// <summary>
        /// Pure deterministic combiner applying manual web/Antigravity timer overrides ONLY when UseManualOverride is true,
        /// and automatically resetting expired rolling windows to 0% used (100% remaining). Directly unit-testable!
        /// </summary>
        public static AiProviderSnapshot ApplyAccountManualAndRollover(AiProviderSnapshot liveSnap, AiQuotaAccountConfig acc, DateTime nowUtc)
        {
            string pk = (acc != null) ? AiQuotaAccountConfig.NormalizeProviderKey(acc.ProviderKey) : (liveSnap != null ? liveSnap.ProviderKey : KeyClaude);
            string id = (acc != null && !string.IsNullOrEmpty(acc.Id)) ? acc.Id : (liveSnap != null ? liveSnap.AccountId : ("default-" + pk));
            string lbl = (acc != null) ? (acc.Label ?? "") : (liveSnap != null ? (liveSnap.AccountLabel ?? "") : "");

            AiProviderSnapshot res = (liveSnap != null) ? liveSnap.Clone() : CreateEmpty(id, lbl, pk);
            res.AccountId = id;
            res.AccountLabel = lbl;
            res.ProviderKey = pk;
            res.DisplayName = GetDefaultDisplayName(pk);

            if (acc != null && acc.UseManualOverride)
            {
                res.SourceKind = "manual";
                res.FiveHourPercent = Math.Max(0.0, Math.Min(100.0, acc.FiveHourPercent));
                res.SevenDayPercent = Math.Max(0.0, Math.Min(100.0, acc.SevenDayPercent));
                res.FiveHourResetUtc = ParseIsoUtc(acc.FiveHourResetIsoUtc);
                res.SevenDayResetUtc = ParseIsoUtc(acc.SevenDayResetIsoUtc);
                res.DetailNote = "当前使用手动计时校准（双击卡片可修改或取消勾选恢复自动检测）。";
            }

            // Automatic rolling window rollover: once reset timestamp passes, window resets cleanly to 0% used (100% remaining)!
            if (res.FiveHourResetUtc.HasValue && res.FiveHourResetUtc.Value <= nowUtc)
            {
                res.FiveHourPercent = 0.0;
                res.FiveHourResetUtc = null;
            }
            if (res.SevenDayResetUtc.HasValue && res.SevenDayResetUtc.Value <= nowUtc)
            {
                res.SevenDayPercent = 0.0;
                res.SevenDayResetUtc = null;
            }
            return res;
        }

        /// <summary>
        /// Backward-compatible wrapper retained for unit tests &amp; legacy calibration callers.
        /// Strictly requires UseManualOverride == true; NEVER leaks stale timestamps onto unlinked providers!
        /// </summary>
        public static AiProviderSnapshot ApplyManualAndRollover(AiProviderSnapshot liveSnap, AiProviderCalibration cal, DateTime nowUtc)
        {
            AiQuotaAccountConfig tempAcc = null;
            if (cal != null)
            {
                tempAcc = new AiQuotaAccountConfig
                {
                    Id = "legacy-" + cal.ProviderKey,
                    ProviderKey = cal.ProviderKey,
                    Label = cal.PlanLabel ?? "",
                    UseManualOverride = cal.UseManualOverride,
                    FiveHourPercent = cal.FiveHourPercent,
                    FiveHourResetIsoUtc = cal.FiveHourResetIsoUtc,
                    SevenDayPercent = cal.SevenDayPercent,
                    SevenDayResetIsoUtc = cal.SevenDayResetIsoUtc
                };
            }
            return ApplyAccountManualAndRollover(liveSnap, tempAcc, nowUtc);
        }

        public static AiProviderSnapshot BuildCachedSnapshot(AiQuotaAccountConfig acc, DateTime nowUtc)
        {
            if (acc == null || !acc.HasCachedSnapshot) return null;
            AiProviderSnapshot s = CreateEmpty(acc.Id, acc.Label, acc.ProviderKey);
            s.SourceKind = "cached_snapshot";
            s.PlanLabel = !string.IsNullOrEmpty(acc.CachedPlanLabel) ? acc.CachedPlanLabel : "Antigravity";
            s.FiveHourPercent = acc.CachedFiveHourPercent;
            s.FiveHourResetUtc = ParseIsoUtc(acc.CachedFiveHourResetIsoUtc);
            s.SevenDayPercent = acc.CachedSevenDayPercent;
            s.SevenDayResetUtc = ParseIsoUtc(acc.CachedSevenDayResetIsoUtc);
            s.LastUpdatedUtc = ParseIsoUtc(acc.CachedSyncedIsoUtc) ?? nowUtc;
            string who = !string.IsNullOrEmpty(acc.BoundEmail) ? (" (" + acc.BoundEmail + ")") : "";
            s.DetailNote = "已保留上次官方同步快照" + who + "，正在精准倒计时至恢复；当 Antigravity 切回此账号时自动实时刷新。";
            return s;
        }

        private static AiQuotaAccountConfig CloneWorkCopy(AiQuotaAccountConfig a)
        {
            return new AiQuotaAccountConfig
            {
                Id = a.Id,
                ProviderKey = a.ProviderKey,
                Label = a.Label,
                ProfileDir = a.ProfileDir,
                Visible = a.Visible,
                UseManualOverride = a.UseManualOverride,
                BoundEmail = a.BoundEmail ?? "",
                HasCachedSnapshot = a.HasCachedSnapshot,
                CachedFiveHourPercent = a.CachedFiveHourPercent,
                CachedFiveHourResetIsoUtc = a.CachedFiveHourResetIsoUtc ?? "",
                CachedSevenDayPercent = a.CachedSevenDayPercent,
                CachedSevenDayResetIsoUtc = a.CachedSevenDayResetIsoUtc ?? "",
                CachedSyncedIsoUtc = a.CachedSyncedIsoUtc ?? "",
                CachedPlanLabel = a.CachedPlanLabel ?? ""
            };
        }

        private static void CopyCacheFieldsBack(AiQuotaAccountConfig src, AiQuotaAccountConfig dst)
        {
            if (src == null || dst == null) return;
            dst.BoundEmail = src.BoundEmail ?? "";
            dst.HasCachedSnapshot = src.HasCachedSnapshot;
            dst.CachedFiveHourPercent = src.CachedFiveHourPercent;
            dst.CachedFiveHourResetIsoUtc = src.CachedFiveHourResetIsoUtc ?? "";
            dst.CachedSevenDayPercent = src.CachedSevenDayPercent;
            dst.CachedSevenDayResetIsoUtc = src.CachedSevenDayResetIsoUtc ?? "";
            dst.CachedSyncedIsoUtc = src.CachedSyncedIsoUtc ?? "";
            dst.CachedPlanLabel = src.CachedPlanLabel ?? "";
        }

        public void RefreshAllAsync(AiQuotaWidgetSettings cfg, Action onCompleted)
        {
            RefreshAllAsync(cfg, onCompleted, null);
        }

        public void RefreshAllAsync(AiQuotaWidgetSettings cfg, Action onCompleted, Action onConfigMutated)
        {
            if (_isRefreshing) return;
            _isRefreshing = true;
            if (cfg == null) cfg = AiQuotaWidgetSettings.CreateDefault();
            cfg.EnsureAccountsInitialized();
            bool autoCli = cfg.AutoSyncLocalCli;

            // Snapshot account list safely on caller thread before entering ThreadPool
            List<AiQuotaAccountConfig> workList = new List<AiQuotaAccountConfig>(cfg.Accounts.Count);
            bool hasGemini = false;
            for (int i = 0; i < cfg.Accounts.Count; i++)
            {
                AiQuotaAccountConfig a = cfg.Accounts[i];
                if (a == null) continue;
                if (AiQuotaAccountConfig.NormalizeProviderKey(a.ProviderKey) == KeyGemini) hasGemini = true;
                workList.Add(CloneWorkCopy(a));
            }

            ThreadPool.QueueUserWorkItem(delegate
            {
                bool anyMutated = false;
                try
                {
                    if (autoCli)
                    {
                        string activeAgyEmail = "";
                        AiProviderSnapshot activeAgySnap = null;
                        string agyPath = null;
                        if (hasGemini)
                        {
                            ProbeActiveAntigravitySession(out activeAgyEmail, out activeAgySnap, out agyPath);
                        }

                        DateTime nowUtc = DateTime.UtcNow;
                        for (int i = 0; i < workList.Count; i++)
                        {
                            AiQuotaAccountConfig acc = workList[i];
                            AiProviderSnapshot snap;
                            if (AiQuotaAccountConfig.NormalizeProviderKey(acc.ProviderKey) == KeyGemini)
                            {
                                bool mutated;
                                snap = ProbeGeminiWithSharedAgy(acc, workList, activeAgyEmail, activeAgySnap, agyPath, false, nowUtc, out mutated);
                                if (mutated) anyMutated = true;
                            }
                            else
                            {
                                snap = ProbeAccount(acc);
                            }
                            if (snap != null)
                            {
                                lock (_lock) { _snapshotsByAccountId[acc.Id] = snap; }
                            }
                        }

                        if (anyMutated && cfg != null && cfg.Accounts != null)
                        {
                            for (int i = 0; i < workList.Count; i++)
                            {
                                AiQuotaAccountConfig liveCfgAcc = cfg.FindAccountById(workList[i].Id);
                                if (liveCfgAcc != null) CopyCacheFieldsBack(workList[i], liveCfgAcc);
                            }
                        }
                    }
                }
                catch (Exception _swEx)
                {
                    AppLog.Swallow(_swEx, "AiQuotaMonitorService");
                }
                finally
                {
                    _isRefreshing = false;
                    if (anyMutated && onConfigMutated != null)
                    {
                        try { onConfigMutated(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaMonitorService"); }
                    }
                    if (onCompleted != null)
                    {
                        try { onCompleted(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaMonitorService"); }
                    }
                }
            });
        }

        public void RefreshSingleAccountAsync(AiQuotaAccountConfig acc, Action onCompleted)
        {
            RefreshSingleAccountAsync(acc, null, false, onCompleted, null);
        }

        public void RefreshSingleAccountAsync(AiQuotaAccountConfig acc, AiQuotaWidgetSettings cfg, bool allowRebind, Action onCompleted, Action onConfigMutated)
        {
            if (acc == null) return;
            AiQuotaAccountConfig copy = CloneWorkCopy(acc);
            List<AiQuotaAccountConfig> peerList = new List<AiQuotaAccountConfig>();
            if (cfg != null && cfg.Accounts != null)
            {
                for (int i = 0; i < cfg.Accounts.Count; i++)
                {
                    if (cfg.Accounts[i] == null) continue;
                    peerList.Add(string.Equals(cfg.Accounts[i].Id, copy.Id, StringComparison.OrdinalIgnoreCase)
                        ? copy
                        : CloneWorkCopy(cfg.Accounts[i]));
                }
            }
            else
            {
                peerList.Add(copy);
            }

            ThreadPool.QueueUserWorkItem(delegate
            {
                bool mutated = false;
                try
                {
                    AiProviderSnapshot snap;
                    if (AiQuotaAccountConfig.NormalizeProviderKey(copy.ProviderKey) == KeyGemini)
                    {
                        string activeAgyEmail, agyPath;
                        AiProviderSnapshot activeAgySnap;
                        ProbeActiveAntigravitySession(out activeAgyEmail, out activeAgySnap, out agyPath);
                        snap = ProbeGeminiWithSharedAgy(copy, peerList, activeAgyEmail, activeAgySnap, agyPath, allowRebind, DateTime.UtcNow, out mutated);
                        if (mutated && cfg != null && cfg.Accounts != null)
                        {
                            for (int i = 0; i < peerList.Count; i++)
                            {
                                AiQuotaAccountConfig liveCfgAcc = cfg.FindAccountById(peerList[i].Id);
                                if (liveCfgAcc != null) CopyCacheFieldsBack(peerList[i], liveCfgAcc);
                            }
                        }
                        else if (mutated)
                        {
                            CopyCacheFieldsBack(copy, acc);
                        }
                    }
                    else
                    {
                        snap = ProbeAccount(copy);
                    }
                    if (snap != null)
                    {
                        lock (_lock) { _snapshotsByAccountId[copy.Id] = snap; }
                    }
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaMonitorService"); }
                finally
                {
                    if (mutated && onConfigMutated != null)
                    {
                        try { onConfigMutated(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaMonitorService"); }
                    }
                    if (onCompleted != null)
                    {
                        try { onCompleted(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaMonitorService"); }
                    }
                }
            });
        }

        // ==================== ONE-CLICK ISOLATED OFFICIAL CLI LOGIN LAUNCHER ====================

        public static bool HasCredentialsForAccount(AiQuotaAccountConfig acc)
        {
            if (acc == null) return false;
            string pk = AiQuotaAccountConfig.NormalizeProviderKey(acc.ProviderKey);
            if (pk == KeyClaude) return !string.IsNullOrEmpty(ReadClaudeAccessToken(acc.ProfileDir));
            if (pk == KeyGemini)
            {
                if (acc.HasCachedSnapshot || !string.IsNullOrEmpty(acc.BoundEmail)) return true;
                if (string.IsNullOrEmpty(acc.ProfileDir) && !string.IsNullOrEmpty(FindAgyExecutable())) return true;
                return !string.IsNullOrEmpty(ReadGeminiAccessToken(acc.ProfileDir));
            }
            string tok, aid;
            ReadCodexCredentials(acc.ProfileDir, out tok, out aid);
            return !string.IsNullOrEmpty(tok);
        }

        public static string FindAgyExecutable()
        {
            try
            {
                string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) ?? "";
                if (!string.IsNullOrEmpty(localApp))
                {
                    string p1 = Path.Combine(localApp, "agy", "bin", "agy.exe");
                    if (File.Exists(p1)) return p1;
                }
                string home = GetHomeDir();
                if (!string.IsNullOrEmpty(home))
                {
                    string p2 = Path.Combine(home, ".local", "bin", "agy.exe");
                    if (File.Exists(p2)) return p2;
                }
                string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
                string[] dirs = pathEnv.Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < dirs.Length; i++)
                {
                    string d = dirs[i].Trim().Trim('"');
                    if (string.IsNullOrEmpty(d)) continue;
                    string candExe = Path.Combine(d, "agy.exe");
                    if (File.Exists(candExe)) return candExe;
                    string candCmd = Path.Combine(d, "agy.cmd");
                    if (File.Exists(candCmd)) return candCmd;
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaMonitorService"); }
            return null;
        }

        private static bool TryRunProcessStdout(string fileName, string arguments, int timeoutMs, out string stdout)
        {
            stdout = "";
            if (string.IsNullOrEmpty(fileName)) return false;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments ?? "",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                };
                StringBuilder outSb = new StringBuilder();
                using (Process proc = new Process())
                {
                    proc.StartInfo = psi;
                    proc.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
                    {
                        if (e.Data != null) outSb.AppendLine(e.Data);
                    };
                    proc.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
                    {
                        // Drain stderr asynchronously to prevent pipe deadlocks
                    };
                    if (!proc.Start()) return false;
                    proc.BeginOutputReadLine();
                    proc.BeginErrorReadLine();
                    if (!proc.WaitForExit(timeoutMs))
                    {
                        try { proc.Kill(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaMonitorService"); }
                        return false;
                    }
                    proc.WaitForExit();
                    stdout = outSb.ToString().Trim();
                    return proc.ExitCode == 0 && !string.IsNullOrEmpty(stdout);
                }
            }
            catch (Exception _swEx)
            {
                AppLog.Swallow(_swEx, "AiQuotaMonitorService");
                return false;
            }
        }

        /// <summary>
        /// Builds the safe PowerShell script launching the official CLI login flow inside an isolated profile directory
        /// (`CODEX_HOME`, `CLAUDE_CONFIG_DIR`, or `GEMINI_CLI_HOME`), or official Antigravity CLI (`agy login`) for personal Gemini.
        /// Directly unit-testable!
        /// </summary>
        public static string BuildIsolatedLoginPowerShellScript(string providerKey, string profileDir, string accountLabel)
        {
            string pk = AiQuotaAccountConfig.NormalizeProviderKey(providerKey);
            string safeDir = (profileDir ?? "").Replace("'", "''");
            string safeLbl = (string.IsNullOrWhiteSpace(accountLabel) ? GetDefaultDisplayName(pk) : accountLabel).Replace("'", "''");

            // Personal Gemini accounts now use Google's official Antigravity CLI (`agy login` + `agy usage --json`)
            // because Google retired personal accounts on legacy @google/gemini-cli (UNSUPPORTED_CLIENT).
            // For extra Gemini slots (!empty profileDir), switch Antigravity login cleanly so GlassDesk binds
            // that slot's Google email and caches its exact real 0%/remaining % + reset countdown!
            if (pk == KeyGemini)
            {
                bool isExtraSlot = !string.IsNullOrEmpty(safeDir);
                StringBuilder gsb = new StringBuilder();
                gsb.AppendLine("$Host.UI.RawUI.WindowTitle = 'GlassDesk · " + safeLbl + " 官方登录 (Antigravity CLI)'");
                gsb.AppendLine("Write-Host '======================================================' -ForegroundColor Cyan");
                gsb.AppendLine("Write-Host '  GlassDesk · Gemini / Antigravity 官方登录 · " + safeLbl + "' -ForegroundColor White");
                if (isExtraSlot)
                {
                    gsb.AppendLine("Write-Host '  提示：Antigravity 本机共用同一登录态，将先切换登录此副号以抓取精确余量与恢复时间。' -ForegroundColor Yellow");
                    gsb.AppendLine("Write-Host '  同步完成后 GlassDesk 会永久记住该副号的倒计时，之后您可随时切回主号！' -ForegroundColor Yellow");
                }
                else
                {
                    gsb.AppendLine("Write-Host '  谷歌个人账号现由官方 Antigravity CLI (agy) 提供实时 5h/7d 额度。' -ForegroundColor Yellow");
                    gsb.AppendLine("Write-Host '  登录完成后将自动检测实时余量并同步回桌面组件。' -ForegroundColor Yellow");
                }
                gsb.AppendLine("Write-Host '======================================================' -ForegroundColor Cyan");
                gsb.AppendLine("$agyExe = Join-Path $env:LOCALAPPDATA 'agy\\bin\\agy.exe'");
                gsb.AppendLine("if (-not (Test-Path $agyExe)) {");
                gsb.AppendLine("  $cmd = Get-Command agy -ErrorAction SilentlyContinue");
                gsb.AppendLine("  if ($cmd) { $agyExe = $cmd.Source }");
                gsb.AppendLine("}");
                gsb.AppendLine("if (-not (Test-Path $agyExe)) {");
                gsb.AppendLine("  Write-Host '未检测到 Antigravity CLI (agy)，正在通过谷歌官方脚本自动安装...' -ForegroundColor Green");
                gsb.AppendLine("  irm https://antigravity.google/cli/install.ps1 | iex");
                gsb.AppendLine("  $agyExe = Join-Path $env:LOCALAPPDATA 'agy\\bin\\agy.exe'");
                gsb.AppendLine("}");
                gsb.AppendLine("if (-not (Test-Path $agyExe)) {");
                gsb.AppendLine("  Write-Host '安装 agy 失败，请检查网络或代理后重试 (https://antigravity.google)。' -ForegroundColor Red");
                gsb.AppendLine("  Read-Host '按回车键关闭'");
                gsb.AppendLine("  exit 1");
                gsb.AppendLine("}");
                if (isExtraSlot)
                {
                    gsb.AppendLine("Write-Host '正在清除当前会话以便登录副号: agy logout ...' -ForegroundColor DarkYellow");
                    gsb.AppendLine("& $agyExe logout 2>$null | Out-Null");
                }
                gsb.AppendLine("Write-Host '正在启动官方浏览器授权登录: agy login ...' -ForegroundColor Cyan");
                gsb.AppendLine("& $agyExe login");
                gsb.AppendLine("Write-Host ''");
                gsb.AppendLine("& $agyExe login --status");
                gsb.AppendLine("Write-Host '正在读取当前实时余量 (agy usage):' -ForegroundColor Green");
                gsb.AppendLine("& $agyExe usage");
                gsb.AppendLine("Write-Host ''");
                gsb.AppendLine("Write-Host '完成！GlassDesk 桌面组件将立即记录此账号余量与恢复倒计时。' -ForegroundColor Green");
                gsb.AppendLine("Start-Sleep -Seconds 2");
                return gsb.ToString();
            }

            string envVar, cliCmd, npmPkg, loginCmd, hint;
            if (pk == KeyChatGpt)
            {
                envVar = "CODEX_HOME";
                cliCmd = "codex";
                npmPkg = "@openai/codex";
                loginCmd = "codex login";
                hint = "请在弹出的浏览器中登录您的 ChatGPT 账号，授权成功后关闭此窗口即可。";
            }
            else
            {
                envVar = "CLAUDE_CONFIG_DIR";
                cliCmd = "claude";
                npmPkg = "@anthropic-ai/claude-code";
                loginCmd = "claude";
                hint = "请在启动后按提示完成 Claude 登录（或输入 /login），成功后按 Ctrl+C 或关闭此窗口即可。";
            }

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("$Host.UI.RawUI.WindowTitle = 'GlassDesk · " + safeLbl + " 官方登录'");
            sb.AppendLine("Write-Host '======================================================' -ForegroundColor Cyan");
            sb.AppendLine("Write-Host '  GlassDesk 多账号隔离官方登录 · " + safeLbl + "' -ForegroundColor White");
            sb.AppendLine("Write-Host '  " + hint + "' -ForegroundColor Yellow");
            if (!string.IsNullOrEmpty(safeDir))
            {
                sb.AppendLine("New-Item -ItemType Directory -Force -Path '" + safeDir + "' | Out-Null");
                sb.AppendLine("$env:" + envVar + " = '" + safeDir + "'");
                sb.AppendLine("Write-Host ('  隔离凭据目录 (' + '" + envVar + "' + '): " + safeDir + "') -ForegroundColor DarkGray");
            }
            sb.AppendLine("Write-Host '======================================================' -ForegroundColor Cyan");
            sb.AppendLine("if (-not (Get-Command " + cliCmd + " -ErrorAction SilentlyContinue)) {");
            sb.AppendLine("  if (Get-Command npm -ErrorAction SilentlyContinue) {");
            sb.AppendLine("    Write-Host '未检测到 " + cliCmd + " CLI，正在通过官方 npm 自动安装 " + npmPkg + " ...' -ForegroundColor Green");
            sb.AppendLine("    npm install -g " + npmPkg);
            sb.AppendLine("  } else {");
            sb.AppendLine("    Write-Host '未检测到 Node.js / npm，请先安装 Node.js (https://nodejs.org) 后重试。' -ForegroundColor Red");
            sb.AppendLine("    Read-Host '按回车键关闭'");
            sb.AppendLine("    exit 1");
            sb.AppendLine("  }");
            sb.AppendLine("}");
            sb.AppendLine("Write-Host '正在启动官方登录流程: " + loginCmd + " ...' -ForegroundColor Cyan");
            sb.AppendLine(loginCmd);
            sb.AppendLine("Write-Host ''");
            sb.AppendLine("Write-Host '登录流程已结束，GlassDesk 将自动刷新您的余量！' -ForegroundColor Green");
            sb.AppendLine("Start-Sleep -Seconds 2");
            return sb.ToString();
        }

        public static bool LaunchOfficialAccountLogin(AiQuotaAccountConfig acc, Action onProcessExited, out string errorMsg)
        {
            errorMsg = "";
            if (acc == null) { errorMsg = "Account is null"; return false; }
            try
            {
                if (!string.IsNullOrEmpty(acc.ProfileDir))
                {
                    AppDataStore.EnsureDirectory(acc.ProfileDir);
                }
                string scriptText = BuildIsolatedLoginPowerShellScript(acc.ProviderKey, acc.ProfileDir, acc.Label);
                string scriptPath = Path.Combine(Path.GetTempPath(), "glassdesk_login_" + acc.Id + ".ps1");
                File.WriteAllText(scriptPath, scriptText, new UTF8Encoding(true)); // UTF-8 BOM for Windows PowerShell 5.1 CJK safety!

                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = "-NoLogo -ExecutionPolicy Bypass -File \"" + scriptPath + "\"",
                    UseShellExecute = true
                };
                Process proc = Process.Start(psi);
                if (proc != null)
                {
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        try
                        {
                            proc.WaitForExit();
                            try { File.Delete(scriptPath); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaMonitorService"); }
                        }
                        catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaMonitorService"); }
                        finally
                        {
                            if (onProcessExited != null)
                            {
                                try { onProcessExited(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaMonitorService"); }
                            }
                        }
                    });
                }
                return true;
            }
            catch (Exception ex)
            {
                AppLog.Swallow(ex, "AiQuotaMonitorService");
                errorMsg = ex.Message;
                return false;
            }
        }

        // ==================== STRICT ISOLATED PROVIDER PROBERS ====================

        public static AiProviderSnapshot ProbeAccount(AiQuotaAccountConfig acc)
        {
            if (acc == null) return null;
            string pk = AiQuotaAccountConfig.NormalizeProviderKey(acc.ProviderKey);
            AiProviderSnapshot snap;
            if (pk == KeyChatGpt) snap = ProbeChatGpt(acc.Id, acc.Label, acc.ProfileDir);
            else if (pk == KeyGemini) snap = ProbeGemini(acc.Id, acc.Label, acc.ProfileDir);
            else snap = ProbeClaude(acc.Id, acc.Label, acc.ProfileDir);

            if (snap != null)
            {
                snap.AccountId = acc.Id;
                snap.AccountLabel = acc.Label ?? "";
            }
            return snap;
        }

        private static AiProviderSnapshot ProbeClaude(string accId, string accLabel, string profileDir)
        {
            AiProviderSnapshot snap = CreateEmpty(accId, accLabel, KeyClaude);
            DateTime nowUtc = DateTime.UtcNow;
            bool isIsolated = !string.IsNullOrEmpty(profileDir);

            string token = ReadClaudeAccessToken(profileDir);
            if (!string.IsNullOrEmpty(token))
            {
                string body;
                if (TryHttpJson("GET", "https://api.anthropic.com/api/oauth/usage", token, null, "oauth-2025-04-20", out body))
                {
                    AiProviderSnapshot parsed = ParseAnthropicUsageJson(body, nowUtc);
                    if (parsed != null)
                    {
                        parsed.AccountId = accId;
                        parsed.AccountLabel = accLabel;
                        parsed.DetailNote = isIsolated
                            ? "已通过独立隔离账号直连 Claude 官方额度接口。"
                            : "已通过本机 Claude Code OAuth 直连官方额度接口。";
                        return parsed;
                    }
                }
            }

            // Only check global Claude Desktop plan-usage-history.json for the default (non-isolated) account!
            if (!isIsolated)
            {
                string planHistPath;
                bool planHistFoundButEmpty;
                AiProviderSnapshot fromPlanHist = ReadClaudePlanUsageHistory(nowUtc, out planHistPath, out planHistFoundButEmpty);
                if (fromPlanHist != null)
                {
                    fromPlanHist.AccountId = accId;
                    fromPlanHist.AccountLabel = accLabel;
                    return fromPlanHist;
                }
                if (planHistFoundButEmpty)
                {
                    snap.DetailNote = "未连接：检测到桌面版记录 (" + planHistPath + ") 但无 5h/7d 统计；双击卡片点「一键官方登录」即可直连。";
                    return snap;
                }
            }

            snap.DetailNote = string.IsNullOrEmpty(token)
                ? "未连接：双击卡片点击「一键官方登录」即可绑定此 Claude 账号，或勾选手动计时。"
                : "Claude OAuth 接口暂未返回额度（请检查网络/代理或重新登录）。";
            return snap;
        }

        private static AiProviderSnapshot ProbeChatGpt(string accId, string accLabel, string profileDir)
        {
            AiProviderSnapshot snap = CreateEmpty(accId, accLabel, KeyChatGpt);
            DateTime nowUtc = DateTime.UtcNow;
            bool isIsolated = !string.IsNullOrEmpty(profileDir);

            string token, accountId;
            ReadCodexCredentials(profileDir, out token, out accountId);
            if (!string.IsNullOrEmpty(token))
            {
                string body;
                if (TryHttpJson("GET", "https://chatgpt.com/backend-api/wham/usage", token, accountId, null, out body))
                {
                    AiProviderSnapshot parsed = ParseChatGptUsageJson(body, nowUtc);
                    if (parsed != null)
                    {
                        parsed.AccountId = accId;
                        parsed.AccountLabel = accLabel;
                        parsed.DetailNote = isIsolated
                            ? "已通过独立隔离账号直连 ChatGPT 官方额度接口。"
                            : "已通过本机 Codex OAuth 直连官方额度接口。";
                        return parsed;
                    }
                }
            }

            AiProviderSnapshot fromSession = ReadLatestCodexSessionRateLimits(profileDir, nowUtc);
            if (fromSession != null)
            {
                fromSession.AccountId = accId;
                fromSession.AccountLabel = accLabel;
                return fromSession;
            }

            snap.DetailNote = string.IsNullOrEmpty(token)
                ? "未连接：双击卡片点击「一键官方登录」即可绑定此 ChatGPT 账号，互不覆盖主号。"
                : "ChatGPT 额度接口暂未返回数据（请检查网络/代理或重新登录）。";
            return snap;
        }

        public static string ParseAgyLoginStatusEmail(string stdout)
        {
            if (string.IsNullOrWhiteSpace(stdout)) return "";
            Match m = Regex.Match(stdout, @"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}");
            return m.Success ? m.Value.Trim().ToLowerInvariant() : "";
        }

        private static void ProbeActiveAntigravitySession(out string activeEmail, out AiProviderSnapshot activeSnap, out string agyPath)
        {
            activeEmail = "";
            activeSnap = null;
            agyPath = FindAgyExecutable();
            if (string.IsNullOrEmpty(agyPath)) return;

            string statusOut;
            if (TryRunProcessStdout(agyPath, "login --status", 8000, out statusOut))
            {
                activeEmail = ParseAgyLoginStatusEmail(statusOut);
            }
            string agyJson;
            if (TryRunProcessStdout(agyPath, "usage --json", 12000, out agyJson))
            {
                activeSnap = ParseAgyUsageJson(agyJson, DateTime.UtcNow);
            }
        }

        /// <summary>
        /// Pure deterministic email-matched Antigravity multi-account resolver!
        /// - Live-syncs the slot matching `activeEmail` (updating its BoundEmail &amp; persisted Cached* snapshot).
        /// - Preserves persisted official snapshots (`cached_snapshot`) for inactive accounts so exhausted 0% accounts
        ///   keep ticking down to their exact Google reset time even after switching back to another Google account!
        /// Directly unit-testable!
        /// </summary>
        public static AiProviderSnapshot ResolveGeminiAccountWithAntigravity(
            AiQuotaAccountConfig acc,
            IList<AiQuotaAccountConfig> allAccounts,
            string activeEmail,
            AiProviderSnapshot activeSnap,
            bool allowRebind,
            DateTime nowUtc,
            out bool configMutated)
        {
            configMutated = false;
            if (acc == null) return null;

            string normActive = (activeEmail ?? "").Trim().ToLowerInvariant();
            string accBound = (acc.BoundEmail ?? "").Trim().ToLowerInvariant();

            if (activeSnap != null)
            {
                bool shouldLiveSync = false;
                if (allowRebind)
                {
                    shouldLiveSync = true;
                }
                else if (!string.IsNullOrEmpty(normActive))
                {
                    // Check if ANY Gemini slot already explicitly owns normActive
                    string ownerId = "";
                    if (allAccounts != null)
                    {
                        for (int i = 0; i < allAccounts.Count; i++)
                        {
                            AiQuotaAccountConfig p = allAccounts[i];
                            if (p == null || AiQuotaAccountConfig.NormalizeProviderKey(p.ProviderKey) != KeyGemini) continue;
                            if (string.Equals((p.BoundEmail ?? "").Trim(), normActive, StringComparison.OrdinalIgnoreCase))
                            {
                                ownerId = p.Id;
                                break;
                            }
                        }
                    }

                    if (!string.IsNullOrEmpty(ownerId))
                    {
                        shouldLiveSync = string.Equals(acc.Id, ownerId, StringComparison.OrdinalIgnoreCase);
                    }
                    else if (string.IsNullOrEmpty(accBound))
                    {
                        // Nobody owns normActive yet: let the first unbound default Gemini slot claim it first,
                        // otherwise the first unbound Gemini slot.
                        string claimId = "";
                        if (allAccounts != null)
                        {
                            for (int i = 0; i < allAccounts.Count; i++)
                            {
                                AiQuotaAccountConfig p = allAccounts[i];
                                if (p == null || AiQuotaAccountConfig.NormalizeProviderKey(p.ProviderKey) != KeyGemini) continue;
                                if (string.IsNullOrEmpty((p.BoundEmail ?? "").Trim()) && p.IsDefaultProfile) { claimId = p.Id; break; }
                            }
                            if (string.IsNullOrEmpty(claimId))
                            {
                                for (int i = 0; i < allAccounts.Count; i++)
                                {
                                    AiQuotaAccountConfig p = allAccounts[i];
                                    if (p == null || AiQuotaAccountConfig.NormalizeProviderKey(p.ProviderKey) != KeyGemini) continue;
                                    if (string.IsNullOrEmpty((p.BoundEmail ?? "").Trim())) { claimId = p.Id; break; }
                                }
                            }
                        }
                        shouldLiveSync = string.IsNullOrEmpty(claimId) || string.Equals(acc.Id, claimId, StringComparison.OrdinalIgnoreCase);
                    }
                }
                else if (acc.IsDefaultProfile)
                {
                    // If `agy login --status` returned no email string, default Gemini slot still gets live agy usage
                    shouldLiveSync = true;
                }

                if (shouldLiveSync)
                {
                    if (!string.IsNullOrEmpty(normActive))
                    {
                        // Ensure no duplicate BoundEmail stays on a sibling Gemini slot after an explicit rebind
                        if (allowRebind && allAccounts != null)
                        {
                            for (int i = 0; i < allAccounts.Count; i++)
                            {
                                AiQuotaAccountConfig p = allAccounts[i];
                                if (p == null || string.Equals(p.Id, acc.Id, StringComparison.OrdinalIgnoreCase)) continue;
                                if (AiQuotaAccountConfig.NormalizeProviderKey(p.ProviderKey) == KeyGemini
                                    && string.Equals((p.BoundEmail ?? "").Trim(), normActive, StringComparison.OrdinalIgnoreCase))
                                {
                                    p.BoundEmail = "";
                                }
                            }
                        }
                        acc.BoundEmail = normActive;
                    }
                    acc.HasCachedSnapshot = true;
                    acc.CachedFiveHourPercent = activeSnap.FiveHourPercent;
                    acc.CachedFiveHourResetIsoUtc = activeSnap.FiveHourResetUtc.HasValue
                        ? activeSnap.FiveHourResetUtc.Value.ToString("o", CultureInfo.InvariantCulture) : "";
                    acc.CachedSevenDayPercent = activeSnap.SevenDayPercent;
                    acc.CachedSevenDayResetIsoUtc = activeSnap.SevenDayResetUtc.HasValue
                        ? activeSnap.SevenDayResetUtc.Value.ToString("o", CultureInfo.InvariantCulture) : "";
                    acc.CachedSyncedIsoUtc = nowUtc.ToString("o", CultureInfo.InvariantCulture);
                    acc.CachedPlanLabel = string.IsNullOrEmpty(activeSnap.PlanLabel) ? "Antigravity" : activeSnap.PlanLabel;
                    configMutated = true;

                    AiProviderSnapshot liveCopy = activeSnap.Clone();
                    liveCopy.AccountId = acc.Id;
                    liveCopy.AccountLabel = acc.Label ?? "";
                    liveCopy.DetailNote = "已通过 Antigravity CLI 实时同步" + (!string.IsNullOrEmpty(normActive) ? (" (" + normActive + ")") : "") + "。";
                    return liveCopy;
                }
            }

            // Inactive account with a previously recorded official Antigravity snapshot -> keep counting down!
            if (acc.HasCachedSnapshot)
            {
                return BuildCachedSnapshot(acc, nowUtc);
            }
            return null;
        }

        private static AiProviderSnapshot ProbeGeminiWithSharedAgy(
            AiQuotaAccountConfig acc,
            IList<AiQuotaAccountConfig> allAccounts,
            string activeEmail,
            AiProviderSnapshot activeSnap,
            string agyPath,
            bool allowRebind,
            DateTime nowUtc,
            out bool configMutated)
        {
            AiProviderSnapshot fromAgy = ResolveGeminiAccountWithAntigravity(acc, allAccounts, activeEmail, activeSnap, allowRebind, nowUtc, out configMutated);
            if (fromAgy != null) return fromAgy;

            // Fallback: enterprise/GCP Gemini CLI OAuth -> loadCodeAssist -> retrieveUserQuota({"project":...})
            AiProviderSnapshot snap = CreateEmpty(acc.Id, acc.Label, KeyGemini);
            string profileDir = acc.ProfileDir ?? "";
            bool isIsolated = !string.IsNullOrEmpty(profileDir);
            string token = ReadGeminiAccessToken(profileDir);
            string ineligibleReason = "";
            if (!string.IsNullOrEmpty(token))
            {
                string envProj = Environment.GetEnvironmentVariable("GOOGLE_CLOUD_PROJECT")
                    ?? Environment.GetEnvironmentVariable("GOOGLE_CLOUD_PROJECT_ID")
                    ?? "";
                string loadBody = string.IsNullOrEmpty(envProj)
                    ? "{\"metadata\":{\"ideType\":\"IDE_UNSPECIFIED\",\"platform\":\"PLATFORM_UNSPECIFIED\",\"pluginType\":\"GEMINI\"}}"
                    : ("{\"cloudaicompanionProject\":\"" + EscapeJsonString(envProj) + "\",\"metadata\":{\"ideType\":\"IDE_UNSPECIFIED\",\"platform\":\"PLATFORM_UNSPECIFIED\",\"pluginType\":\"GEMINI\",\"duetProject\":\"" + EscapeJsonString(envProj) + "\"}}");

                string resolvedProject = envProj;
                string loadResp;
                if (TryHttpJson("POST", "https://cloudcode-pa.googleapis.com/v1internal:loadCodeAssist", token, null, null, loadBody, out loadResp))
                {
                    string apiProj, inelig;
                    ParseGeminiLoadCodeAssistJson(loadResp, out apiProj, out inelig);
                    if (!string.IsNullOrEmpty(apiProj)) resolvedProject = apiProj;
                    if (!string.IsNullOrEmpty(inelig)) ineligibleReason = inelig;
                }

                if (!string.IsNullOrEmpty(resolvedProject))
                {
                    string quotaBody = "{\"project\":\"" + EscapeJsonString(resolvedProject) + "\"}";
                    string body;
                    if (TryHttpJson("POST", "https://cloudcode-pa.googleapis.com/v1internal:retrieveUserQuota", token, null, null, quotaBody, out body))
                    {
                        AiProviderSnapshot parsed = ParseGeminiQuotaJson(body, nowUtc);
                        if (parsed != null)
                        {
                            parsed.AccountId = acc.Id;
                            parsed.AccountLabel = acc.Label ?? "";
                            parsed.DetailNote = isIsolated
                                ? "已通过独立隔离账号直连 Gemini 企业额度接口。"
                                : "已通过本机 Gemini CLI 企业项目直连官方额度接口。";
                            return parsed;
                        }
                    }
                }
            }

            if (!string.IsNullOrEmpty(activeEmail) && isIsolated)
            {
                snap.DetailNote = "当前本机 Antigravity 登录的是 " + activeEmail + "。点击「一键官方登录」切到此副号同步一次即可永久记下它的余量（含 0%）与精确恢复倒计时，切回主号后仍会持续倒计时；也可直接在下方勾选手动计时。";
            }
            else if (ineligibleReason.IndexOf("UNSUPPORTED_CLIENT", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                snap.DetailNote = "谷歌已停用旧版 gemini-cli 个人额度接口；请双击卡片点击「一键官方登录」使用 Antigravity CLI (agy) 实时同步。";
            }
            else if (!string.IsNullOrEmpty(agyPath))
            {
                snap.DetailNote = "已检测到 Antigravity CLI (agy)，但暂未获取到额度；请双击卡片点击「一键官方登录」完成 Google 授权（或检查代理网络）。";
            }
            else
            {
                snap.DetailNote = "未连接：双击卡片点击「一键官方登录」自动安装并登录 Antigravity CLI (agy) 即可实时同步 Gemini 余量。";
            }
            return snap;
        }

        private static AiProviderSnapshot ProbeGemini(string accId, string accLabel, string profileDir)
        {
            AiQuotaAccountConfig temp = new AiQuotaAccountConfig
            {
                Id = accId ?? "default-gemini",
                ProviderKey = KeyGemini,
                Label = accLabel ?? "",
                ProfileDir = profileDir ?? ""
            };
            string activeEmail, agyPath;
            AiProviderSnapshot activeSnap;
            ProbeActiveAntigravitySession(out activeEmail, out activeSnap, out agyPath);
            bool mutated;
            List<AiQuotaAccountConfig> single = new List<AiQuotaAccountConfig>();
            single.Add(temp);
            return ProbeGeminiWithSharedAgy(temp, single, activeEmail, activeSnap, agyPath, false, DateTime.UtcNow, out mutated);
        }

        private static string EscapeJsonString(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", "");
        }

        // ==================== STRICT ISOLATED LOCAL CREDENTIAL READERS ====================

        private static string GetHomeDir()
        {
            try { return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) ?? ""; }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaMonitorService"); return ""; }
        }

        private static string ReadClaudeAccessToken(string profileDir)
        {
            List<string> paths = new List<string>();
            if (!string.IsNullOrEmpty(profileDir))
            {
                // Strictly isolated to this account's own CLAUDE_CONFIG_DIR!
                paths.Add(Path.Combine(profileDir, ".credentials.json"));
                paths.Add(Path.Combine(profileDir, "credentials.json"));
            }
            else
            {
                string home = GetHomeDir();
                string appData = "";
                try { appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) ?? ""; }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaMonitorService"); }
                string envDir = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") ?? "";
                if (!string.IsNullOrEmpty(envDir))
                {
                    paths.Add(Path.Combine(envDir, ".credentials.json"));
                    paths.Add(Path.Combine(envDir, "credentials.json"));
                }
                paths.Add(Path.Combine(home, ".claude", ".credentials.json"));
                paths.Add(Path.Combine(home, ".claude", "credentials.json"));
                paths.Add(Path.Combine(appData, "claude", "credentials.json"));
                paths.Add(@"D:\Claude\.credentials.json");
                paths.Add(@"D:\Claude\credentials.json");
                paths.Add(@"D:\Claude\data\.credentials.json");
            }

            for (int i = 0; i < paths.Count; i++)
            {
                if (!File.Exists(paths[i])) continue;
                try
                {
                    string json = File.ReadAllText(paths[i], Encoding.UTF8);
                    Dictionary<string, object> d = MiniJson.Parse(json) as Dictionary<string, object>;
                    if (d == null) continue;
                    Dictionary<string, object> oauth = GetDict(d, "claudeAiOauth");
                    string tok = GetStr(oauth, "accessToken");
                    if (string.IsNullOrEmpty(tok)) tok = GetStr(oauth, "access_token");
                    if (string.IsNullOrEmpty(tok)) tok = GetStr(d, "accessToken");
                    if (string.IsNullOrEmpty(tok)) tok = GetStr(d, "access_token");
                    if (!string.IsNullOrEmpty(tok)) return tok;
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaMonitorService"); }
            }
            return null;
        }

        private static AiProviderSnapshot ReadClaudePlanUsageHistory(DateTime nowUtc, out string foundPath, out bool foundEmpty)
        {
            foundPath = "";
            foundEmpty = false;
            string appData = "";
            try { appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) ?? ""; }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaMonitorService"); }

            string[] candidates = new string[]
            {
                @"D:\Claude\data\plan-usage-history.json",
                Path.Combine(appData, "Claude", "plan-usage-history.json"),
                @"D:\Claude\plan-usage-history.json"
            };

            List<string> existing = new List<string>();
            for (int i = 0; i < candidates.Length; i++)
            {
                if (File.Exists(candidates[i])) existing.Add(candidates[i]);
            }
            if (existing.Count == 0) return null;

            existing.Sort(delegate(string a, string b)
            {
                return File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a));
            });

            foundPath = existing[0];
            for (int i = 0; i < existing.Count; i++)
            {
                try
                {
                    string json = File.ReadAllText(existing[i], Encoding.UTF8);
                    AiProviderSnapshot parsed = ParseClaudePlanUsageHistoryJson(json, nowUtc);
                    if (parsed != null)
                    {
                        parsed.DetailNote = "已从本机 Claude Desktop 历史文件同步 (" + existing[i] + ")。";
                        return parsed;
                    }
                    foundEmpty = true;
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaMonitorService"); }
            }
            return null;
        }

        public static AiProviderSnapshot ParseClaudePlanUsageHistoryJson(string json, DateTime nowUtc)
        {
            if (string.IsNullOrEmpty(json)) return null;
            Dictionary<string, object> root = MiniJson.Parse(json) as Dictionary<string, object>;
            if (root == null) return null;
            List<object> samples = root.ContainsKey("samples") ? (root["samples"] as List<object>) : null;
            if (samples == null || samples.Count == 0) return null;

            for (int i = samples.Count - 1; i >= 0; i--)
            {
                Dictionary<string, object> smp = samples[i] as Dictionary<string, object>;
                if (smp == null) continue;
                Dictionary<string, object> u = GetDict(smp, "u");
                if (u == null || u.Count == 0) continue;
                Dictionary<string, object> d5 = GetDict(u, "five_hour");
                Dictionary<string, object> d7 = GetDict(u, "seven_day");
                if (d5 == null && d7 == null) continue;

                AiProviderSnapshot s = CreateEmpty("default-claude", "", KeyClaude);
                s.SourceKind = "local_log";
                s.PlanLabel = "Claude Desktop";
                s.LastUpdatedUtc = nowUtc;
                if (d5 != null)
                {
                    s.FiveHourPercent = NormalizePercent(GetDouble(d5, "utilization", -1.0));
                    s.FiveHourResetUtc = ParseTimestampOrSeconds(d5, nowUtc);
                }
                if (d7 != null)
                {
                    s.SevenDayPercent = NormalizePercent(GetDouble(d7, "utilization", -1.0));
                    s.SevenDayResetUtc = ParseTimestampOrSeconds(d7, nowUtc);
                }
                return s;
            }
            return null;
        }

        private static void ReadCodexCredentials(string profileDir, out string accessToken, out string accountId)
        {
            accessToken = null;
            accountId = null;
            List<string> paths = new List<string>();
            if (!string.IsNullOrEmpty(profileDir))
            {
                // Strictly isolated to this account's own CODEX_HOME!
                paths.Add(Path.Combine(profileDir, "auth.json"));
            }
            else
            {
                string envDir = Environment.GetEnvironmentVariable("CODEX_HOME") ?? "";
                if (!string.IsNullOrEmpty(envDir)) paths.Add(Path.Combine(envDir, "auth.json"));
                paths.Add(Path.Combine(GetHomeDir(), ".codex", "auth.json"));
                paths.Add(@"D:\Codex\auth.json");
                paths.Add(@"D:\Tools\codex\auth.json");
            }

            for (int i = 0; i < paths.Count; i++)
            {
                if (!File.Exists(paths[i])) continue;
                try
                {
                    string json = File.ReadAllText(paths[i], Encoding.UTF8);
                    Dictionary<string, object> d = MiniJson.Parse(json) as Dictionary<string, object>;
                    if (d == null) continue;
                    Dictionary<string, object> toks = GetDict(d, "tokens");
                    accessToken = GetStr(toks, "access_token");
                    accountId = GetStr(toks, "account_id");
                    if (string.IsNullOrEmpty(accessToken)) accessToken = GetStr(d, "access_token");
                    if (!string.IsNullOrEmpty(accessToken)) return;
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaMonitorService"); }
            }
        }

        private static string ReadGeminiAccessToken(string profileDir)
        {
            List<string> paths = new List<string>();
            if (!string.IsNullOrEmpty(profileDir))
            {
                // GEMINI_CLI_HOME creates a `.gemini` folder inside it (and also check root directly)
                paths.Add(Path.Combine(profileDir, ".gemini", "oauth_creds.json"));
                paths.Add(Path.Combine(profileDir, "oauth_creds.json"));
            }
            else
            {
                string home = GetHomeDir();
                string envDir = Environment.GetEnvironmentVariable("GEMINI_CLI_HOME") ?? "";
                if (!string.IsNullOrEmpty(envDir))
                {
                    paths.Add(Path.Combine(envDir, ".gemini", "oauth_creds.json"));
                    paths.Add(Path.Combine(envDir, "oauth_creds.json"));
                }
                paths.Add(Path.Combine(home, ".gemini", "oauth_creds.json"));
                paths.Add(Path.Combine(home, ".config", "gemini", "oauth_creds.json"));
                paths.Add(@"D:\Gemini\.gemini\oauth_creds.json");
                paths.Add(@"D:\Gemini\oauth_creds.json");
                paths.Add(@"D:\Apps\Gemini\oauth_creds.json");
                paths.Add(@"D:\Tools\gemini\oauth_creds.json");
            }

            for (int i = 0; i < paths.Count; i++)
            {
                if (!File.Exists(paths[i])) continue;
                try
                {
                    string json = File.ReadAllText(paths[i], Encoding.UTF8);
                    Dictionary<string, object> d = MiniJson.Parse(json) as Dictionary<string, object>;
                    if (d == null) continue;
                    string tok = GetStr(d, "access_token");
                    if (string.IsNullOrEmpty(tok)) tok = GetStr(d, "accessToken");
                    if (!string.IsNullOrEmpty(tok)) return tok;
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaMonitorService"); }
            }
            return null;
        }

        private static AiProviderSnapshot ReadLatestCodexSessionRateLimits(string profileDir, DateTime nowUtc)
        {
            List<string> roots = new List<string>();
            if (!string.IsNullOrEmpty(profileDir))
            {
                roots.Add(Path.Combine(profileDir, "sessions"));
            }
            else
            {
                string envDir = Environment.GetEnvironmentVariable("CODEX_HOME") ?? "";
                if (!string.IsNullOrEmpty(envDir)) roots.Add(Path.Combine(envDir, "sessions"));
                roots.Add(Path.Combine(GetHomeDir(), ".codex", "sessions"));
                roots.Add(@"D:\Codex\sessions");
            }

            List<string> all = new List<string>();
            for (int r = 0; r < roots.Count; r++)
            {
                if (Directory.Exists(roots[r]))
                {
                    all.AddRange(SafeEnumFiles(roots[r], "*.jsonl", 5));
                }
            }
            if (all.Count == 0) return null;
            try
            {
                List<KeyValuePair<DateTime, string>> recent = new List<KeyValuePair<DateTime, string>>(all.Count);
                for (int i = 0; i < all.Count; i++)
                {
                    DateTime wt = File.GetLastWriteTimeUtc(all[i]);
                    if ((nowUtc - wt).TotalDays <= 7.5)
                    {
                        recent.Add(new KeyValuePair<DateTime, string>(wt, all[i]));
                    }
                }
                if (recent.Count == 0) return null;
                recent.Sort(delegate(KeyValuePair<DateTime, string> a, KeyValuePair<DateTime, string> b)
                {
                    return b.Key.CompareTo(a.Key);
                });

                int checkedCount = Math.Min(6, recent.Count);
                for (int fIdx = 0; fIdx < checkedCount; fIdx++)
                {
                    string tail = ReadFileTailUtf8(recent[fIdx].Value, 262144);
                    string[] lines = tail.Split(new char[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int i = lines.Length - 1; i >= 0; i--)
                    {
                        if (lines[i].IndexOf("rate_limits", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        AiProviderSnapshot parsed = ParseCodexSessionRateLimitJson(lines[i], nowUtc);
                        if (parsed != null)
                        {
                            parsed.DetailNote = "已从 Codex 会话日志同步官方 rate_limits。";
                            return parsed;
                        }
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaMonitorService"); }
            return null;
        }

        // ==================== PURE UNIT-TESTABLE JSON PARSERS ====================

        public static AiProviderSnapshot ParseAnthropicUsageJson(string json, DateTime nowUtc)
        {
            if (string.IsNullOrEmpty(json)) return null;
            Dictionary<string, object> root = MiniJson.Parse(json) as Dictionary<string, object>;
            if (root == null) return null;

            Dictionary<string, object> d5 = GetDict(root, "five_hour");
            Dictionary<string, object> d7 = GetDict(root, "seven_day");
            if (d5 == null && d7 == null) return null;

            AiProviderSnapshot s = CreateEmpty("default-claude", "", KeyClaude);
            s.SourceKind = "live_api";
            s.PlanLabel = "OAuth";
            s.LastUpdatedUtc = nowUtc;

            if (d5 != null)
            {
                s.FiveHourPercent = NormalizePercent(GetDouble(d5, "utilization", -1.0));
                s.FiveHourResetUtc = ParseIsoUtc(GetStr(d5, "resets_at"));
            }
            if (d7 != null)
            {
                s.SevenDayPercent = NormalizePercent(GetDouble(d7, "utilization", -1.0));
                s.SevenDayResetUtc = ParseIsoUtc(GetStr(d7, "resets_at"));
            }
            return s;
        }

        public static AiProviderSnapshot ParseChatGptUsageJson(string json, DateTime nowUtc)
        {
            if (string.IsNullOrEmpty(json)) return null;
            Dictionary<string, object> root = MiniJson.Parse(json) as Dictionary<string, object>;
            if (root == null) return null;

            Dictionary<string, object> rl = GetDict(root, "rate_limit") ?? root;
            Dictionary<string, object> w1 = GetDict(rl, "primary_window");
            Dictionary<string, object> w2 = GetDict(rl, "secondary_window");
            if (w1 == null && w2 == null) return null;

            AiProviderSnapshot s = CreateEmpty("default-chatgpt", "", KeyChatGpt);
            s.SourceKind = "live_api";
            s.PlanLabel = GetStr(root, "plan_type") ?? "Codex";
            s.LastUpdatedUtc = nowUtc;

            AssignWindowByDuration(s, w1, nowUtc, true);
            AssignWindowByDuration(s, w2, nowUtc, false);
            return s;
        }

        public static AiProviderSnapshot ParseCodexSessionRateLimitJson(string jsonLine, DateTime nowUtc)
        {
            if (string.IsNullOrEmpty(jsonLine)) return null;
            Dictionary<string, object> root = MiniJson.Parse(jsonLine) as Dictionary<string, object>;
            if (root == null) return null;

            Dictionary<string, object> payload = GetDict(root, "payload") ?? root;
            Dictionary<string, object> rl = GetDict(payload, "rate_limits") ?? GetDict(root, "rate_limits");
            if (rl == null) return null;

            Dictionary<string, object> p = GetDict(rl, "primary");
            Dictionary<string, object> sec = GetDict(rl, "secondary");
            if (p == null && sec == null) return null;

            AiProviderSnapshot s = CreateEmpty("default-chatgpt", "", KeyChatGpt);
            s.SourceKind = "local_log";
            s.PlanLabel = "Codex CLI";
            s.LastUpdatedUtc = nowUtc;

            if (p != null)
            {
                s.FiveHourPercent = NormalizePercent(GetDouble(p, "used_percent", GetDouble(p, "utilization", -1.0)));
                s.FiveHourResetUtc = ParseTimestampOrSeconds(p, nowUtc);
            }
            if (sec != null)
            {
                s.SevenDayPercent = NormalizePercent(GetDouble(sec, "used_percent", GetDouble(sec, "utilization", -1.0)));
                s.SevenDayResetUtc = ParseTimestampOrSeconds(sec, nowUtc);
            }
            return s;
        }

        public static void ParseGeminiLoadCodeAssistJson(string json, out string projectId, out string ineligibleReason)
        {
            projectId = "";
            ineligibleReason = "";
            if (string.IsNullOrEmpty(json)) return;
            Dictionary<string, object> root = MiniJson.Parse(json) as Dictionary<string, object>;
            if (root == null) return;

            string proj = GetStr(root, "cloudaicompanionProject");
            if (!string.IsNullOrEmpty(proj)) projectId = proj.Trim();

            List<object> inelig = root.ContainsKey("ineligibleTiers") ? (root["ineligibleTiers"] as List<object>) : null;
            if (inelig != null && inelig.Count > 0)
            {
                for (int i = 0; i < inelig.Count; i++)
                {
                    Dictionary<string, object> tier = inelig[i] as Dictionary<string, object>;
                    if (tier == null) continue;
                    string code = GetStr(tier, "reasonCode") ?? "";
                    string msg = GetStr(tier, "reasonMessage") ?? "";
                    if (!string.IsNullOrEmpty(code) || !string.IsNullOrEmpty(msg))
                    {
                        ineligibleReason = string.IsNullOrEmpty(code) ? msg : (code + ": " + msg);
                        break;
                    }
                }
            }
        }

        /// <summary>
        /// Parses official Google Antigravity CLI (`agy usage --json`) output into a live Gemini quota snapshot.
        /// Supports `command.data.groups[].buckets[]`, `response.groups[]`, and top-level `groups[]` / `modelGroups[]`.
        /// Directly unit-testable!
        /// </summary>
        public static AiProviderSnapshot ParseAgyUsageJson(string json, DateTime nowUtc)
        {
            if (string.IsNullOrEmpty(json)) return null;
            // Some CLI builds may emit a prefix line before the JSON object; trim to first '{'
            int braceIdx = json.IndexOf('{');
            if (braceIdx > 0) json = json.Substring(braceIdx);

            Dictionary<string, object> root = MiniJson.Parse(json) as Dictionary<string, object>;
            if (root == null) return null;

            List<object> groups = null;
            Dictionary<string, object> cmd = GetDict(root, "command");
            Dictionary<string, object> data = GetDict(cmd, "data");
            if (data != null && data.ContainsKey("groups")) groups = data["groups"] as List<object>;
            if (groups == null)
            {
                Dictionary<string, object> resp = GetDict(root, "response");
                if (resp != null && resp.ContainsKey("groups")) groups = resp["groups"] as List<object>;
            }
            if (groups == null && root.ContainsKey("groups")) groups = root["groups"] as List<object>;
            if (groups == null && root.ContainsKey("modelGroups")) groups = root["modelGroups"] as List<object>;
            if (groups == null || groups.Count == 0) return null;

            // Prefer the Gemini model group; fall back to first group containing buckets
            Dictionary<string, object> targetGroup = null;
            Dictionary<string, object> firstWithBuckets = null;
            for (int i = 0; i < groups.Count; i++)
            {
                Dictionary<string, object> g = groups[i] as Dictionary<string, object>;
                if (g == null) continue;
                List<object> bList = g.ContainsKey("buckets") ? (g["buckets"] as List<object>) : null;
                if (bList == null || bList.Count == 0) continue;
                if (firstWithBuckets == null) firstWithBuckets = g;
                string gName = (GetStr(g, "name") ?? GetStr(g, "displayName") ?? "");
                if (gName.IndexOf("gemini", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    targetGroup = g;
                    break;
                }
            }
            if (targetGroup == null) targetGroup = firstWithBuckets;
            if (targetGroup == null) return null;

            List<object> buckets = targetGroup["buckets"] as List<object>;
            if (buckets == null || buckets.Count == 0) return null;

            double fiveUsed = -1.0;
            DateTime? fiveReset = null;
            double sevenUsed = -1.0;
            DateTime? sevenReset = null;

            for (int i = 0; i < buckets.Count; i++)
            {
                Dictionary<string, object> b = buckets[i] as Dictionary<string, object>;
                if (b == null) continue;

                DateTime? rt = ParseIsoUtc(GetStr(b, "reset_time") ?? GetStr(b, "resetTime"));
                if (rt.HasValue && rt.Value.Year <= 1971) rt = null; // Ignore untouched 1970-01-01 epoch sentinel

                double rem = GetDouble(b, "remaining_fraction", GetDouble(b, "remainingFraction", -1.0));
                if (rem < 0.0)
                {
                    // Go's `encoding/json` `omitempty` omits `remaining_fraction` when it equals 0.0 (exhausted bucket)!
                    // If a real future reset_time (or exhausted description) is present, accurately treat it as 0% remaining.
                    string bDesc = (GetStr(b, "description") ?? "").ToLowerInvariant();
                    if (rt.HasValue || bDesc.IndexOf("exhaust", StringComparison.Ordinal) >= 0 || bDesc.IndexOf("limit", StringComparison.Ordinal) >= 0 || bDesc.IndexOf("0%", StringComparison.Ordinal) >= 0)
                    {
                        rem = 0.0;
                    }
                    else
                    {
                        continue;
                    }
                }
                double usedPct = Math.Round(Math.Max(0.0, Math.Min(100.0, (1.0 - rem) * 100.0)), 1);

                string win = (GetStr(b, "window") ?? "").ToLowerInvariant();
                string bid = (GetStr(b, "id") ?? GetStr(b, "bucketId") ?? "").ToLowerInvariant();
                string bname = (GetStr(b, "name") ?? GetStr(b, "displayName") ?? "").ToLowerInvariant();

                bool isWeekly = (win.IndexOf("week", StringComparison.Ordinal) >= 0 || win == "7d"
                    || bid.IndexOf("week", StringComparison.Ordinal) >= 0 || bname.IndexOf("week", StringComparison.Ordinal) >= 0);
                bool isFiveHour = (!isWeekly) && (win.IndexOf("5h", StringComparison.Ordinal) >= 0 || win.IndexOf("five", StringComparison.Ordinal) >= 0
                    || bid.IndexOf("5h", StringComparison.Ordinal) >= 0 || bname.IndexOf("five", StringComparison.Ordinal) >= 0);

                if (isWeekly)
                {
                    sevenUsed = usedPct;
                    sevenReset = rt;
                }
                else if (isFiveHour)
                {
                    fiveUsed = usedPct;
                    fiveReset = rt;
                }
                else
                {
                    double hrs = rt.HasValue ? (rt.Value - nowUtc).TotalHours : 5.0;
                    if (hrs > 26.0) { sevenUsed = usedPct; sevenReset = rt; }
                    else { fiveUsed = usedPct; fiveReset = rt; }
                }
            }

            // Secondary TSV fallback from `response` string (e.g. "Gemini Models\tWeekly Limit Remaining\t0%\t2026-12-15T13:18:00Z")
            string respText = GetStr(root, "response");
            if (!string.IsNullOrEmpty(respText) && (fiveUsed < 0.0 || sevenUsed < 0.0))
            {
                string[] tsvLines = respText.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < tsvLines.Length; i++)
                {
                    string[] cols = tsvLines[i].Split('\t');
                    if (cols.Length < 3) continue;
                    if (cols[0].IndexOf("gemini", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    string pctStr = cols[2].Trim().TrimEnd('%');
                    double remPct;
                    if (!double.TryParse(pctStr, NumberStyles.Float, CultureInfo.InvariantCulture, out remPct)) continue;
                    double usedPct = Math.Round(Math.Max(0.0, Math.Min(100.0, 100.0 - remPct)), 1);
                    DateTime? rt = (cols.Length >= 4) ? ParseIsoUtc(cols[3].Trim()) : null;
                    if (rt.HasValue && rt.Value.Year <= 1971) rt = null;
                    if (cols[1].IndexOf("week", StringComparison.OrdinalIgnoreCase) >= 0 && sevenUsed < 0.0)
                    {
                        sevenUsed = usedPct;
                        sevenReset = rt;
                    }
                    else if (cols[1].IndexOf("five", StringComparison.OrdinalIgnoreCase) >= 0 && fiveUsed < 0.0)
                    {
                        fiveUsed = usedPct;
                        fiveReset = rt;
                    }
                }
            }

            if (fiveUsed < 0.0 && sevenUsed < 0.0) return null;

            AiProviderSnapshot snap = CreateEmpty("default-gemini", "", KeyGemini);
            snap.SourceKind = "live_api";
            snap.PlanLabel = "Antigravity";
            snap.LastUpdatedUtc = nowUtc;
            snap.FiveHourPercent = (fiveUsed >= 0.0) ? fiveUsed : sevenUsed;
            snap.FiveHourResetUtc = (fiveUsed >= 0.0) ? fiveReset : sevenReset;
            snap.SevenDayPercent = (sevenUsed >= 0.0) ? sevenUsed : fiveUsed;
            snap.SevenDayResetUtc = (sevenUsed >= 0.0) ? sevenReset : fiveReset;
            string groupLabel = GetStr(targetGroup, "name") ?? GetStr(targetGroup, "displayName") ?? "Gemini Models";
            snap.DetailNote = "已通过 Antigravity CLI (agy usage --json · " + groupLabel + ") 实时同步 Gemini 官方余量。";
            return snap;
        }

        public static AiProviderSnapshot ParseGeminiQuotaJson(string json, DateTime nowUtc)
        {
            if (string.IsNullOrEmpty(json)) return null;
            Dictionary<string, object> root = MiniJson.Parse(json) as Dictionary<string, object>;
            if (root == null) return null;

            List<object> buckets = root.ContainsKey("buckets") ? (root["buckets"] as List<object>) : null;
            if (buckets == null || buckets.Count == 0) return null;

            AiProviderSnapshot s = CreateEmpty("default-gemini", "", KeyGemini);
            s.SourceKind = "live_api";
            s.PlanLabel = "Gemini CLI";
            s.LastUpdatedUtc = nowUtc;

            double maxShortUsed = -1.0;
            DateTime? shortReset = null;
            double maxLongUsed = -1.0;
            DateTime? longReset = null;

            for (int i = 0; i < buckets.Count; i++)
            {
                Dictionary<string, object> b = buckets[i] as Dictionary<string, object>;
                if (b == null) continue;
                double rem = GetDouble(b, "remainingFraction", -1.0);
                if (rem < 0.0) continue;
                double usedPct = Math.Max(0.0, Math.Min(100.0, (1.0 - rem) * 100.0));
                DateTime? rt = ParseIsoUtc(GetStr(b, "resetTime"));
                double hrsLeft = rt.HasValue ? (rt.Value - nowUtc).TotalHours : 5.0;

                if (hrsLeft <= 26.0)
                {
                    if (usedPct > maxShortUsed) { maxShortUsed = usedPct; shortReset = rt; }
                }
                else
                {
                    if (usedPct > maxLongUsed) { maxLongUsed = usedPct; longReset = rt; }
                }
            }

            if (maxShortUsed < 0.0 && maxLongUsed < 0.0) return null;
            s.FiveHourPercent = (maxShortUsed >= 0.0) ? Math.Round(maxShortUsed, 1) : Math.Round(maxLongUsed, 1);
            s.FiveHourResetUtc = shortReset ?? longReset;
            s.SevenDayPercent = (maxLongUsed >= 0.0) ? Math.Round(maxLongUsed, 1) : s.FiveHourPercent;
            s.SevenDayResetUtc = longReset ?? shortReset;
            return s;
        }

        private static void AssignWindowByDuration(AiProviderSnapshot s, Dictionary<string, object> win, DateTime nowUtc, bool defaultFiveHour)
        {
            if (win == null) return;
            double pct = NormalizePercent(GetDouble(win, "used_percent", GetDouble(win, "utilization", -1.0)));
            DateTime? resetUtc = ParseTimestampOrSeconds(win, nowUtc);
            double secs = GetDouble(win, "limit_window_seconds", 0.0);
            bool isWeekly = (secs >= 86400.0 * 2.0) || (!defaultFiveHour && secs <= 0.0);
            if (isWeekly)
            {
                s.SevenDayPercent = pct;
                s.SevenDayResetUtc = resetUtc;
            }
            else
            {
                s.FiveHourPercent = pct;
                s.FiveHourResetUtc = resetUtc;
            }
        }

        private static double NormalizePercent(double raw)
        {
            if (raw < 0.0) return -1.0;
            if (raw <= 1.0 && raw > 0.0) return Math.Round(raw * 100.0, 1);
            return Math.Max(0.0, Math.Min(100.0, Math.Round(raw, 1)));
        }

        public static double ComputeRemainingPercent(double usedPercent)
        {
            if (usedPercent < 0.0) return -1.0;
            return Math.Max(0.0, Math.Min(100.0, Math.Round(100.0 - usedPercent, 1)));
        }

        public static DateTime? ParseFlexibleResetInput(string rawInput, bool isHoursUnit, double maxUnits, DateTime nowUtc)
        {
            if (string.IsNullOrWhiteSpace(rawInput)) return null;
            string s = rawInput.Trim();

            // 1) Natural duration shorthand: "3天21时", "3d 21h", "2天", "2h 30m", "45分钟"
            Match durM = Regex.Match(s, @"^(?:(\d+(?:\.\d+)?)\s*(?:天|d|days?))?\s*(?:(\d+(?:\.\d+)?)\s*(?:小?时|h|hrs?|hours?))?\s*(?:(\d+(?:\.\d+)?)\s*(?:分|分钟|m|mins?))?$", RegexOptions.IgnoreCase);
            if (durM.Success && (durM.Groups[1].Success || durM.Groups[2].Success || durM.Groups[3].Success))
            {
                double totalHrs = 0.0;
                double v;
                if (durM.Groups[1].Success && double.TryParse(durM.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) totalHrs += v * 24.0;
                if (durM.Groups[2].Success && double.TryParse(durM.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) totalHrs += v;
                if (durM.Groups[3].Success && double.TryParse(durM.Groups[3].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) totalHrs += v / 60.0;
                if (totalHrs > 0.0)
                {
                    double maxHrs = isHoursUnit ? maxUnits : (maxUnits / 60.0);
                    return nowUtc.AddHours(Math.Min(maxHrs, totalHrs));
                }
            }

            // 2) Full or month-day date + time: "2026-12-15 05:18" or "12-15 05:18" or "12/15 05:18"
            Match dtM = Regex.Match(s, @"^(?:(\d{4})[-/])?(\d{1,2})[-/](\d{1,2})\s+(\d{1,2}):(\d{2})$");
            if (dtM.Success)
            {
                DateTime localNow = nowUtc.ToLocalTime();
                int yr = dtM.Groups[1].Success ? int.Parse(dtM.Groups[1].Value, CultureInfo.InvariantCulture) : localNow.Year;
                int mo = int.Parse(dtM.Groups[2].Value, CultureInfo.InvariantCulture);
                int dy = int.Parse(dtM.Groups[3].Value, CultureInfo.InvariantCulture);
                int hh = int.Parse(dtM.Groups[4].Value, CultureInfo.InvariantCulture);
                int mm = int.Parse(dtM.Groups[5].Value, CultureInfo.InvariantCulture);
                try
                {
                    DateTime cand = new DateTime(yr, mo, dy, hh, mm, 0, DateTimeKind.Local);
                    if (!dtM.Groups[1].Success && cand <= localNow.AddMinutes(1)) cand = cand.AddYears(1);
                    return cand.ToUniversalTime();
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaMonitorService"); }
            }

            // 3) Clock time: "16:30"
            int colon = s.IndexOf(':');
            if (colon > 0 && colon < s.Length - 1)
            {
                int hh, mm;
                if (int.TryParse(s.Substring(0, colon), out hh) && int.TryParse(s.Substring(colon + 1), out mm) &&
                    hh >= 0 && hh <= 23 && mm >= 0 && mm <= 59)
                {
                    DateTime localNow = nowUtc.ToLocalTime();
                    DateTime candidate = new DateTime(localNow.Year, localNow.Month, localNow.Day, hh, mm, 0, DateTimeKind.Local);
                    if (candidate <= localNow.AddMinutes(1)) candidate = candidate.AddDays(1);
                    return candidate.ToUniversalTime();
                }
            }

            // 4) Plain number (minutes for 5h window, hours for 7d window)
            double val;
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out val) && val > 0.0)
            {
                double clamped = Math.Min(maxUnits, val);
                return isHoursUnit ? nowUtc.AddHours(clamped) : nowUtc.AddMinutes(clamped);
            }
            return null;
        }

        public static string FormatResetSummary(DateTime? resetUtc, DateTime nowUtc, bool isZh)
        {
            if (!resetUtc.HasValue) return isZh ? "满额待用" : "Full / Ready";
            TimeSpan rem = resetUtc.Value - nowUtc;
            if (rem.TotalSeconds <= 1.0) return isZh ? "已满额恢复" : "Restored 100%";

            DateTime localReset = resetUtc.Value.ToLocalTime();
            DateTime localNow = nowUtc.ToLocalTime();
            string clockStr;
            if (localReset.Date == localNow.Date)
            {
                clockStr = localReset.ToString("HH:mm", CultureInfo.InvariantCulture);
            }
            else if (localReset.Date == localNow.Date.AddDays(1))
            {
                clockStr = (isZh ? "明日 " : "Tmr ") + localReset.ToString("HH:mm", CultureInfo.InvariantCulture);
            }
            else
            {
                string[] wkZh = new string[] { "周日", "周一", "周二", "周三", "周四", "周五", "周六" };
                string wk = isZh ? wkZh[(int)localReset.DayOfWeek] : localReset.ToString("ddd", CultureInfo.InvariantCulture);
                clockStr = wk + " " + localReset.ToString("HH:mm", CultureInfo.InvariantCulture);
            }

            if (rem.TotalDays >= 1.0)
            {
                int d = (int)Math.Floor(rem.TotalDays);
                int h = rem.Hours;
                return isZh
                    ? string.Format("{0}天{1}时 · {2}", d, h, clockStr)
                    : string.Format("{0}d {1}h · {2}", d, h, clockStr);
            }
            else
            {
                int h = (int)Math.Floor(rem.TotalHours);
                int m = rem.Minutes;
                int sec = rem.Seconds;
                return string.Format("{0:D2}:{1:D2}:{2:D2} · {3}", h, m, sec, clockStr);
            }
        }

        public static DateTime? ParseIsoUtc(string iso)
        {
            if (string.IsNullOrEmpty(iso)) return null;
            DateTime dt;
            if (DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out dt))
            {
                return DateTime.SpecifyKind(dt, DateTimeKind.Utc);
            }
            return null;
        }

        private static DateTime? ParseTimestampOrSeconds(Dictionary<string, object> d, DateTime nowUtc)
        {
            if (d == null) return null;
            string iso = GetStr(d, "resets_at");
            if (!string.IsNullOrEmpty(iso))
            {
                DateTime? parsedIso = ParseIsoUtc(iso);
                if (parsedIso.HasValue) return parsedIso;
            }
            double epoch = GetDouble(d, "reset_at", GetDouble(d, "resets_at", -1.0));
            if (epoch > 1000000000.0)
            {
                if (epoch > 100000000000.0) epoch /= 1000.0;
                return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(epoch);
            }
            double afterSec = GetDouble(d, "reset_after_seconds", -1.0);
            if (afterSec > 0.0) return nowUtc.AddSeconds(afterSec);
            return null;
        }

        private static bool TryHttpJson(string method, string url, string bearerToken, string accountId, string anthropicBeta, out string responseText)
        {
            return TryHttpJson(method, url, bearerToken, accountId, anthropicBeta, "{}", out responseText);
        }

        private static bool TryHttpJson(string method, string url, string bearerToken, string accountId, string anthropicBeta, string jsonBody, out string responseText)
        {
            responseText = null;
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls12;
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = method;
                req.Timeout = 6500;
                req.ReadWriteTimeout = 6500;
                req.UserAgent = "GlassDesk/" + AppInfo.Version;
                req.Accept = "application/json";
                if (!string.IsNullOrEmpty(bearerToken)) req.Headers["Authorization"] = "Bearer " + bearerToken;
                if (!string.IsNullOrEmpty(accountId)) req.Headers["ChatGPT-Account-Id"] = accountId;
                if (!string.IsNullOrEmpty(anthropicBeta)) req.Headers["anthropic-beta"] = anthropicBeta;
                if (string.Equals(method, "POST", StringComparison.OrdinalIgnoreCase))
                {
                    byte[] payload = Encoding.UTF8.GetBytes(string.IsNullOrEmpty(jsonBody) ? "{}" : jsonBody);
                    req.ContentType = "application/json";
                    req.ContentLength = payload.Length;
                    using (Stream rs = req.GetRequestStream()) rs.Write(payload, 0, payload.Length);
                }
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream s = resp.GetResponseStream())
                using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
                {
                    responseText = sr.ReadToEnd();
                    return !string.IsNullOrEmpty(responseText);
                }
            }
            catch (Exception _swEx)
            {
                AppLog.Swallow(_swEx, "AiQuotaMonitorService");
                return false;
            }
        }

        private static List<string> SafeEnumFiles(string dir, string pattern, int maxDepth)
        {
            List<string> results = new List<string>();
            SafeEnumFilesRec(dir, pattern, maxDepth, results);
            return results;
        }

        private static void SafeEnumFilesRec(string dir, string pattern, int depthLeft, List<string> results)
        {
            if (results.Count > 400) return;
            try
            {
                string[] files = Directory.GetFiles(dir, pattern);
                for (int i = 0; i < files.Length && results.Count <= 400; i++) results.Add(files[i]);
                if (depthLeft > 0)
                {
                    string[] subs = Directory.GetDirectories(dir);
                    for (int i = 0; i < subs.Length && results.Count <= 400; i++)
                    {
                        SafeEnumFilesRec(subs[i], pattern, depthLeft - 1, results);
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaMonitorService"); }
        }

        private static string ReadFileTailUtf8(string path, int maxBytes)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                long len = fs.Length;
                long start = Math.Max(0, len - maxBytes);
                fs.Seek(start, SeekOrigin.Begin);
                int toRead = (int)(len - start);
                byte[] buf = new byte[toRead];
                int got = fs.Read(buf, 0, toRead);
                return Encoding.UTF8.GetString(buf, 0, got);
            }
        }

        private static Dictionary<string, object> GetDict(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key)) return null;
            return d[key] as Dictionary<string, object>;
        }

        private static string GetStr(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return null;
            return d[key] as string;
        }

        private static double GetDouble(Dictionary<string, object> d, string key, double fallback)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return fallback;
            object v = d[key];
            if (v is double) return (double)v;
            if (v is long) return (double)(long)v;
            if (v is int) return (double)(int)v;
            double parsed;
            if (v is string && double.TryParse((string)v, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) return parsed;
            return fallback;
        }

        internal static class MiniJson
        {
            public static object Parse(string json)
            {
                if (string.IsNullOrEmpty(json)) return null;
                int idx = 0;
                return ParseValue(json, ref idx);
            }

            private static void SkipWs(string s, ref int i)
            {
                while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\r' || s[i] == '\n')) i++;
            }

            private static object ParseValue(string s, ref int i)
            {
                SkipWs(s, ref i);
                if (i >= s.Length) return null;
                char c = s[i];
                if (c == '{') return ParseObject(s, ref i);
                if (c == '[') return ParseArray(s, ref i);
                if (c == '"') return ParseString(s, ref i);
                if (c == 't' && i + 3 < s.Length && s.Substring(i, 4) == "true") { i += 4; return true; }
                if (c == 'f' && i + 4 < s.Length && s.Substring(i, 5) == "false") { i += 5; return false; }
                if (c == 'n' && i + 3 < s.Length && s.Substring(i, 4) == "null") { i += 4; return null; }
                return ParseNumber(s, ref i);
            }

            private static Dictionary<string, object> ParseObject(string s, ref int i)
            {
                Dictionary<string, object> obj = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                i++;
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == '}') { i++; return obj; }
                while (i < s.Length)
                {
                    SkipWs(s, ref i);
                    if (i >= s.Length || s[i] != '"') break;
                    string key = ParseString(s, ref i);
                    SkipWs(s, ref i);
                    if (i >= s.Length || s[i] != ':') break;
                    i++;
                    object val = ParseValue(s, ref i);
                    obj[key] = val;
                    SkipWs(s, ref i);
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    if (i < s.Length && s[i] == '}') { i++; break; }
                    break;
                }
                return obj;
            }

            private static List<object> ParseArray(string s, ref int i)
            {
                List<object> list = new List<object>();
                i++;
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == ']') { i++; return list; }
                while (i < s.Length)
                {
                    list.Add(ParseValue(s, ref i));
                    SkipWs(s, ref i);
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    if (i < s.Length && s[i] == ']') { i++; break; }
                    break;
                }
                return list;
            }

            private static string ParseString(string s, ref int i)
            {
                StringBuilder sb = new StringBuilder();
                i++;
                while (i < s.Length)
                {
                    char c = s[i++];
                    if (c == '"') break;
                    if (c == '\\' && i < s.Length)
                    {
                        char esc = s[i++];
                        if (esc == '"' || esc == '\\' || esc == '/') sb.Append(esc);
                        else if (esc == 'b') sb.Append('\b');
                        else if (esc == 'f') sb.Append('\f');
                        else if (esc == 'n') sb.Append('\n');
                        else if (esc == 'r') sb.Append('\r');
                        else if (esc == 't') sb.Append('\t');
                        else if (esc == 'u' && i + 4 <= s.Length)
                        {
                            int code;
                            if (int.TryParse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                                sb.Append((char)code);
                            i += 4;
                        }
                    }
                    else sb.Append(c);
                }
                return sb.ToString();
            }

            private static object ParseNumber(string s, ref int i)
            {
                int start = i;
                while (i < s.Length && ((s[i] >= '0' && s[i] <= '9') || s[i] == '-' || s[i] == '+' || s[i] == '.' || s[i] == 'e' || s[i] == 'E')) i++;
                string token = s.Substring(start, i - start);
                double d;
                if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d;
                return 0.0;
            }
        }
    }
}
