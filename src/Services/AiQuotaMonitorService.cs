using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;

namespace GlassDesk
{
    public sealed class AiProviderSnapshot
    {
        public string ProviderKey;       // "claude" | "gemini" | "chatgpt"
        public string DisplayName;       // "Claude" | "Gemini" | "ChatGPT"
        public double FiveHourPercent;   // 0..100 (or -1 if unknown)
        public DateTime? FiveHourResetUtc;
        public double SevenDayPercent;   // 0..100 (or -1 if unknown)
        public DateTime? SevenDayResetUtc;
        public string SourceKind;        // "live_api" | "local_log" | "manual" | "unlinked"
        public string PlanLabel;
        public string DetailNote;
        public DateTime LastUpdatedUtc;

        public AiProviderSnapshot Clone()
        {
            return new AiProviderSnapshot
            {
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
    /// Zero-dependency, local-first AI Quota Monitor for Claude, Gemini, and ChatGPT (Codex).
    /// Supports:
    /// 1) Official local CLI credential reuse (Claude ~/.claude/.credentials.json, Codex ~/.codex/auth.json, Gemini ~/.gemini/oauth_creds.json)
    /// 2) Offline local CLI session log fallback (Codex sessions/*.jsonl rate_limits, Claude projects/*.jsonl rolling window, Gemini local session activity)
    /// 3) Manual / web-account live countdown calibration with automatic window expiration reset.
    /// Strict privacy: zero third-party relays — only reads user-owned local files and queries official provider endpoints directly.
    /// </summary>
    public sealed class AiQuotaMonitorService
    {
        public const string KeyClaude = "claude";
        public const string KeyGemini = "gemini";
        public const string KeyChatGpt = "chatgpt";

        private static readonly string[] OrderedKeys = new string[] { KeyClaude, KeyGemini, KeyChatGpt };
        private readonly object _lock = new object();
        private readonly Dictionary<string, AiProviderSnapshot> _snapshots = new Dictionary<string, AiProviderSnapshot>(StringComparer.OrdinalIgnoreCase);
        private volatile bool _isRefreshing = false;

        public bool IsRefreshing { get { return _isRefreshing; } }

        public AiQuotaMonitorService()
        {
            _snapshots[KeyClaude] = CreateEmpty(KeyClaude, "Claude");
            _snapshots[KeyGemini] = CreateEmpty(KeyGemini, "Gemini");
            _snapshots[KeyChatGpt] = CreateEmpty(KeyChatGpt, "ChatGPT");
        }

        private static AiProviderSnapshot CreateEmpty(string key, string displayName)
        {
            return new AiProviderSnapshot
            {
                ProviderKey = key,
                DisplayName = displayName,
                FiveHourPercent = -1.0,
                SevenDayPercent = -1.0,
                SourceKind = "unlinked",
                PlanLabel = "",
                DetailNote = "",
                LastUpdatedUtc = DateTime.MinValue
            };
        }

        public List<AiProviderSnapshot> GetEffectiveSnapshots(AiQuotaWidgetSettings cfg, DateTime nowUtc)
        {
            List<AiProviderSnapshot> list = new List<AiProviderSnapshot>(3);
            lock (_lock)
            {
                for (int i = 0; i < OrderedKeys.Length; i++)
                {
                    string k = OrderedKeys[i];
                    AiProviderSnapshot live;
                    if (!_snapshots.TryGetValue(k, out live)) live = CreateEmpty(k, GetDefaultDisplayName(k));
                    AiProviderCalibration cal = (cfg != null) ? cfg.FindCalibration(k) : null;
                    list.Add(ApplyManualAndRollover(live, cal, nowUtc));
                }
            }
            return list;
        }

        public static string GetDefaultDisplayName(string providerKey)
        {
            if (string.Equals(providerKey, KeyClaude, StringComparison.OrdinalIgnoreCase)) return "Claude";
            if (string.Equals(providerKey, KeyGemini, StringComparison.OrdinalIgnoreCase)) return "Gemini";
            if (string.Equals(providerKey, KeyChatGpt, StringComparison.OrdinalIgnoreCase)) return "ChatGPT";
            return providerKey ?? "AI";
        }

        /// <summary>
        /// Pure deterministic combiner applying manual web-account calibrations and auto-zeroing expired rolling windows.
        /// Directly unit-testable!
        /// </summary>
        public static AiProviderSnapshot ApplyManualAndRollover(AiProviderSnapshot liveSnap, AiProviderCalibration cal, DateTime nowUtc)
        {
            AiProviderSnapshot res = (liveSnap != null) ? liveSnap.Clone() : CreateEmpty(cal != null ? cal.ProviderKey : KeyClaude, GetDefaultDisplayName(cal != null ? cal.ProviderKey : KeyClaude));

            if (cal != null && cal.UseManualOverride)
            {
                res.SourceKind = "manual";
                res.FiveHourPercent = Math.Max(0.0, Math.Min(100.0, cal.FiveHourPercent));
                res.SevenDayPercent = Math.Max(0.0, Math.Min(100.0, cal.SevenDayPercent));
                res.FiveHourResetUtc = ParseIsoUtc(cal.FiveHourResetIsoUtc);
                res.SevenDayResetUtc = ParseIsoUtc(cal.SevenDayResetIsoUtc);
                if (!string.IsNullOrEmpty(cal.PlanLabel)) res.PlanLabel = cal.PlanLabel;
            }
            else if (res.SourceKind == "unlinked" && cal != null &&
                     (!string.IsNullOrEmpty(cal.FiveHourResetIsoUtc) || !string.IsNullOrEmpty(cal.SevenDayResetIsoUtc)))
            {
                res.SourceKind = "manual";
                res.FiveHourPercent = Math.Max(0.0, Math.Min(100.0, cal.FiveHourPercent));
                res.SevenDayPercent = Math.Max(0.0, Math.Min(100.0, cal.SevenDayPercent));
                res.FiveHourResetUtc = ParseIsoUtc(cal.FiveHourResetIsoUtc);
                res.SevenDayResetUtc = ParseIsoUtc(cal.SevenDayResetIsoUtc);
            }

            // Automatic rolling window rollover: once reset timestamp passes, window resets cleanly to 0%!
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

        public void RefreshAllAsync(AiQuotaWidgetSettings cfg, Action onCompleted)
        {
            if (_isRefreshing) return;
            _isRefreshing = true;
            bool autoCli = (cfg == null || cfg.AutoSyncLocalCli);
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    if (autoCli)
                    {
                        AiProviderSnapshot cl = ProbeClaude();
                        AiProviderSnapshot gm = ProbeGemini();
                        AiProviderSnapshot cg = ProbeChatGpt();
                        lock (_lock)
                        {
                            if (cl != null) _snapshots[KeyClaude] = cl;
                            if (gm != null) _snapshots[KeyGemini] = gm;
                            if (cg != null) _snapshots[KeyChatGpt] = cg;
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
                    if (onCompleted != null)
                    {
                        try { onCompleted(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaMonitorService"); }
                    }
                }
            });
        }

        // ==================== PROVIDER PROBERS ====================

        private static AiProviderSnapshot ProbeClaude()
        {
            AiProviderSnapshot snap = CreateEmpty(KeyClaude, "Claude");
            DateTime nowUtc = DateTime.UtcNow;

            string token = ReadClaudeAccessToken();
            if (!string.IsNullOrEmpty(token))
            {
                string body;
                if (TryHttpJson("GET", "https://api.anthropic.com/api/oauth/usage", token, null, "oauth-2025-04-20", out body))
                {
                    AiProviderSnapshot parsed = ParseAnthropicUsageJson(body, nowUtc);
                    if (parsed != null) return parsed;
                }
            }

            // Official Claude Desktop local plan-usage-history.json (supports both C: %APPDATA%\Claude & D:\Claude\data!)
            string planHistPath;
            bool planHistFoundButEmpty;
            AiProviderSnapshot fromPlanHist = ReadClaudePlanUsageHistory(nowUtc, out planHistPath, out planHistFoundButEmpty);
            if (fromPlanHist != null) return fromPlanHist;

            // Offline fallback: infer rolling 5h/7d window directly from ~/.claude/projects/**/*.jsonl timestamps
            List<string> projectDirs = GetClaudeProjectSearchDirs();
            for (int i = 0; i < projectDirs.Count; i++)
            {
                AiProviderSnapshot local = ScanLocalJsonlRollingWindow(
                    projectDirs[i], "*.jsonl", KeyClaude, "Claude", nowUtc, 45, 320);
                if (local != null) return local;
            }

            if (planHistFoundButEmpty)
            {
                snap.DetailNote = "已检测到本机 Claude Desktop 数据 (" + planHistPath + ")，当前账号尚未返回 5h/7d 用量字段；双击卡片可手动录入余量与恢复时间。";
            }
            else
            {
                snap.DetailNote = string.IsNullOrEmpty(token)
                    ? "未检测到 Claude Code CLI 凭据 (~/.claude 或 D:\\Claude)，双击卡片可手动录入余量与恢复时间。"
                    : "Claude OAuth 接口暂未返回额度（请检查网络/代理或登录态），双击卡片可手动校准。";
            }
            return snap;
        }

        private static AiProviderSnapshot ProbeChatGpt()
        {
            AiProviderSnapshot snap = CreateEmpty(KeyChatGpt, "ChatGPT");
            DateTime nowUtc = DateTime.UtcNow;

            string token, accountId;
            ReadCodexCredentials(out token, out accountId);
            if (!string.IsNullOrEmpty(token))
            {
                string body;
                if (TryHttpJson("GET", "https://chatgpt.com/backend-api/wham/usage", token, accountId, null, out body))
                {
                    AiProviderSnapshot parsed = ParseChatGptUsageJson(body, nowUtc);
                    if (parsed != null)
                    {
                        parsed.DetailNote = "已通过本机 Codex OAuth 直连官方额度接口。";
                        return parsed;
                    }
                }
            }

            // Offline exact fallback: Codex CLI writes real rate_limits into ~/.codex/sessions/YYYY/MM/DD/*.jsonl!
            AiProviderSnapshot fromSession = ReadLatestCodexSessionRateLimits(nowUtc);
            if (fromSession != null) return fromSession;

            snap.DetailNote = string.IsNullOrEmpty(token)
                ? "未检测到 Codex CLI 凭据 (~/.codex/auth.json)，双击卡片可手动录入余量与恢复时间。"
                : "ChatGPT 额度接口受限且近 7 天 Codex 本地会话中暂无 rate_limits 记录，双击卡片可手动校准。";
            return snap;
        }

        private static AiProviderSnapshot ProbeGemini()
        {
            AiProviderSnapshot snap = CreateEmpty(KeyGemini, "Gemini");
            DateTime nowUtc = DateTime.UtcNow;

            string token = ReadGeminiAccessToken();
            if (!string.IsNullOrEmpty(token))
            {
                string body;
                if (TryHttpJson("POST", "https://cloudcode-pa.googleapis.com/v1internal:retrieveUserQuota", token, null, null, out body))
                {
                    AiProviderSnapshot parsed = ParseGeminiQuotaJson(body, nowUtc);
                    if (parsed != null)
                    {
                        parsed.DetailNote = "已通过本机 Gemini CLI 凭据直连官方额度接口。";
                        return parsed;
                    }
                }
            }

            // Offline fallback: track recent Gemini CLI local workspace activity windows across C: & D:
            List<string> geminiTmpDirs = GetGeminiTmpSearchDirs();
            for (int i = 0; i < geminiTmpDirs.Count; i++)
            {
                AiProviderSnapshot local = ScanLocalJsonlRollingWindow(
                    geminiTmpDirs[i], "*.json", KeyGemini, "Gemini", nowUtc, 60, 420);
                if (local != null) return local;
            }

            bool hasDesktopGemini = Directory.Exists(@"D:\Apps\Gemini") || Directory.Exists(@"D:\Apps\Antigravity");
            snap.DetailNote = string.IsNullOrEmpty(token)
                ? (hasDesktopGemini
                    ? "已检测到 D 盘桌面版 Gemini / Antigravity；桌面客户端不向外部导出明文 OAuth 凭据，双击卡片可直接填入当前余量与恢复时间（或登录 Gemini CLI 自动直连）。"
                    : "未检测到 Gemini CLI 凭据 (~/.gemini/oauth_creds.json)；双击卡片可直接填入当前余量与恢复时间。")
                : "Gemini 额度接口暂未返回数据，双击卡片可手动录入余量与恢复时间。";
            return snap;
        }

        // ==================== LOCAL CREDENTIAL READERS ====================

        private static string GetHomeDir()
        {
            try { return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) ?? ""; }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaMonitorService"); return ""; }
        }

        private static List<string> GetClaudeProjectSearchDirs()
        {
            string home = GetHomeDir();
            string envDir = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") ?? "";
            List<string> dirs = new List<string>();
            if (!string.IsNullOrEmpty(envDir)) dirs.Add(Path.Combine(envDir, "projects"));
            dirs.Add(Path.Combine(home, ".claude", "projects"));
            dirs.Add(@"D:\Claude\projects");
            dirs.Add(@"D:\Claude\data\projects");
            return dirs;
        }

        private static List<string> GetGeminiTmpSearchDirs()
        {
            string home = GetHomeDir();
            string envDir = Environment.GetEnvironmentVariable("GEMINI_CLI_HOME") ?? "";
            List<string> dirs = new List<string>();
            if (!string.IsNullOrEmpty(envDir)) dirs.Add(Path.Combine(envDir, "tmp"));
            dirs.Add(Path.Combine(home, ".gemini", "tmp"));
            dirs.Add(@"D:\Gemini\tmp");
            dirs.Add(@"D:\Tools\gemini\tmp");
            return dirs;
        }

        private static string ReadClaudeAccessToken()
        {
            string home = GetHomeDir();
            string appData = "";
            try { appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) ?? ""; }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaMonitorService"); }
            string envDir = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") ?? "";

            List<string> paths = new List<string>();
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
            paths.Add(@"D:\Claude\data\credentials.json");

            for (int i = 0; i < paths.Count; i++)
            {
                if (!File.Exists(paths[i])) continue;
                try
                {
                    string json = File.ReadAllText(paths[i], Encoding.UTF8);
                    object root = MiniJson.Parse(json);
                    Dictionary<string, object> d = root as Dictionary<string, object>;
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

        /// <summary>
        /// Parses Claude Desktop's `plan-usage-history.json` (`version: 2`, `samples[].u.five_hour / seven_day`).
        /// Directly unit-testable!
        /// </summary>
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

                AiProviderSnapshot s = CreateEmpty(KeyClaude, "Claude");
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

        private static void ReadCodexCredentials(out string accessToken, out string accountId)
        {
            accessToken = null;
            accountId = null;
            string envDir = Environment.GetEnvironmentVariable("CODEX_HOME") ?? "";
            List<string> paths = new List<string>();
            if (!string.IsNullOrEmpty(envDir)) paths.Add(Path.Combine(envDir, "auth.json"));
            paths.Add(Path.Combine(GetHomeDir(), ".codex", "auth.json"));
            paths.Add(@"D:\Codex\auth.json");
            paths.Add(@"D:\Tools\codex\auth.json");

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

        private static string ReadGeminiAccessToken()
        {
            string home = GetHomeDir();
            string envDir = Environment.GetEnvironmentVariable("GEMINI_CLI_HOME") ?? "";
            List<string> paths = new List<string>();
            if (!string.IsNullOrEmpty(envDir)) paths.Add(Path.Combine(envDir, "oauth_creds.json"));
            paths.Add(Path.Combine(home, ".gemini", "oauth_creds.json"));
            paths.Add(Path.Combine(home, ".config", "gemini", "oauth_creds.json"));
            paths.Add(@"D:\Gemini\oauth_creds.json");
            paths.Add(@"D:\Apps\Gemini\oauth_creds.json");
            paths.Add(@"D:\Tools\gemini\oauth_creds.json");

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

        private static AiProviderSnapshot ReadLatestCodexSessionRateLimits(DateTime nowUtc)
        {
            string envDir = Environment.GetEnvironmentVariable("CODEX_HOME") ?? "";
            List<string> roots = new List<string>();
            if (!string.IsNullOrEmpty(envDir)) roots.Add(Path.Combine(envDir, "sessions"));
            roots.Add(Path.Combine(GetHomeDir(), ".codex", "sessions"));
            roots.Add(@"D:\Codex\sessions");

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
                    // Read tail up to 256 KB so large sessions stay instant
                    string tail = ReadFileTailUtf8(recent[fIdx].Value, 262144);
                    string[] lines = tail.Split(new char[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int i = lines.Length - 1; i >= 0; i--)
                    {
                        if (lines[i].IndexOf("rate_limits", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        AiProviderSnapshot parsed = ParseCodexSessionRateLimitJson(lines[i], nowUtc);
                        if (parsed != null)
                        {
                            parsed.DetailNote = "已从本机 Codex 会话日志同步 (~/.codex/sessions)。";
                            return parsed;
                        }
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaMonitorService"); }
            return null;
        }

        private static AiProviderSnapshot ScanLocalJsonlRollingWindow(
            string rootDir, string pattern, string key, string displayName, DateTime nowUtc, int soft5hCap, int soft7dCap)
        {
            if (string.IsNullOrEmpty(rootDir) || !Directory.Exists(rootDir)) return null;
            try
            {
                DateTime cut5h = nowUtc.AddHours(-5.0);
                DateTime cut7d = nowUtc.AddDays(-7.0);
                DateTime earliestIn5h = DateTime.MaxValue;
                DateTime earliestIn7d = DateTime.MaxValue;
                int count5h = 0;
                int count7d = 0;

                foreach (string f in SafeEnumFiles(rootDir, pattern, 5))
                {
                    DateTime wt = File.GetLastWriteTimeUtc(f);
                    if (wt < cut7d) continue;
                    count7d++;
                    if (wt < earliestIn7d) earliestIn7d = wt;
                    if (wt >= cut5h)
                    {
                        count5h++;
                        if (wt < earliestIn5h) earliestIn5h = wt;
                    }
                }
                if (count7d == 0) return null;

                return new AiProviderSnapshot
                {
                    ProviderKey = key,
                    DisplayName = displayName,
                    FiveHourPercent = Math.Min(98.0, Math.Round((count5h * 100.0) / Math.Max(1, soft5hCap), 1)),
                    FiveHourResetUtc = (earliestIn5h < DateTime.MaxValue) ? (DateTime?)earliestIn5h.AddHours(5.0) : null,
                    SevenDayPercent = Math.Min(98.0, Math.Round((count7d * 100.0) / Math.Max(1, soft7dCap), 1)),
                    SevenDayResetUtc = (earliestIn7d < DateTime.MaxValue) ? (DateTime?)earliestIn7d.AddDays(7.0) : null,
                    SourceKind = "local_log",
                    PlanLabel = "Local CLI",
                    LastUpdatedUtc = nowUtc
                };
            }
            catch (Exception _swEx)
            {
                AppLog.Swallow(_swEx, "AiQuotaMonitorService");
                return null;
            }
        }

        // ==================== PURE UNIT-TESTABLE JSON PARSERS ====================

        /// <summary>
        /// Parses Anthropic OAuth usage JSON (`five_hour` &amp; `seven_day` utilization + resets_at).
        /// Accepts utilization both as fraction [0..1] or percentage [0..100].
        /// </summary>
        public static AiProviderSnapshot ParseAnthropicUsageJson(string json, DateTime nowUtc)
        {
            if (string.IsNullOrEmpty(json)) return null;
            Dictionary<string, object> root = MiniJson.Parse(json) as Dictionary<string, object>;
            if (root == null) return null;

            Dictionary<string, object> d5 = GetDict(root, "five_hour");
            Dictionary<string, object> d7 = GetDict(root, "seven_day");
            if (d5 == null && d7 == null) return null;

            AiProviderSnapshot s = CreateEmpty(KeyClaude, "Claude");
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

        /// <summary>
        /// Parses OpenAI ChatGPT / Codex WHAM usage JSON (`rate_limit.primary_window` &amp; `secondary_window` or top-level).
        /// </summary>
        public static AiProviderSnapshot ParseChatGptUsageJson(string json, DateTime nowUtc)
        {
            if (string.IsNullOrEmpty(json)) return null;
            Dictionary<string, object> root = MiniJson.Parse(json) as Dictionary<string, object>;
            if (root == null) return null;

            Dictionary<string, object> rl = GetDict(root, "rate_limit") ?? root;
            Dictionary<string, object> w1 = GetDict(rl, "primary_window");
            Dictionary<string, object> w2 = GetDict(rl, "secondary_window");
            if (w1 == null && w2 == null) return null;

            AiProviderSnapshot s = CreateEmpty(KeyChatGpt, "ChatGPT");
            s.SourceKind = "live_api";
            s.PlanLabel = GetStr(root, "plan_type") ?? "Codex";
            s.LastUpdatedUtc = nowUtc;

            AssignWindowByDuration(s, w1, nowUtc, true);
            AssignWindowByDuration(s, w2, nowUtc, false);
            return s;
        }

        /// <summary>
        /// Parses a Codex CLI local session `.jsonl` line containing `rate_limits.primary` and `rate_limits.secondary`.
        /// </summary>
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

            AiProviderSnapshot s = CreateEmpty(KeyChatGpt, "ChatGPT");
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

        /// <summary>
        /// Parses Google Cloud Code / Gemini quota bucket JSON (`buckets[].remainingFraction` &amp; `resetTime`).
        /// Maps short-horizon (&lt;= 24h) bucket to 5h gauge and multi-day bucket to 7d gauge cleanly.
        /// </summary>
        public static AiProviderSnapshot ParseGeminiQuotaJson(string json, DateTime nowUtc)
        {
            if (string.IsNullOrEmpty(json)) return null;
            Dictionary<string, object> root = MiniJson.Parse(json) as Dictionary<string, object>;
            if (root == null) return null;

            List<object> buckets = root.ContainsKey("buckets") ? (root["buckets"] as List<object>) : null;
            if (buckets == null || buckets.Count == 0) return null;

            AiProviderSnapshot s = CreateEmpty(KeyGemini, "Gemini");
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

        /// <summary>
        /// Converts consumed utilization percentage [0..100] (or -1 if unknown) into remaining quota percentage [0..100] (or -1 if unknown).
        /// </summary>
        public static double ComputeRemainingPercent(double usedPercent)
        {
            if (usedPercent < 0.0) return -1.0;
            return Math.Max(0.0, Math.Min(100.0, Math.Round(100.0 - usedPercent, 1)));
        }

        /// <summary>
        /// Parses either a remaining-duration number (minutes for 5h / hours for 7d) OR a direct local clock time "HH:mm"
        /// into a UTC reset timestamp. Directly unit-testable!
        /// </summary>
        public static DateTime? ParseFlexibleResetInput(string rawInput, bool isHoursUnit, double maxUnits, DateTime nowUtc)
        {
            if (string.IsNullOrWhiteSpace(rawInput)) return null;
            string s = rawInput.Trim();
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
            double val;
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out val) && val > 0.0)
            {
                double clamped = Math.Min(maxUnits, val);
                return isHoursUnit ? nowUtc.AddHours(clamped) : nowUtc.AddMinutes(clamped);
            }
            return null;
        }

        // ==================== COUNTDOWN & RESET TIME FORMATTERS ====================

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
                return isZh
                    ? string.Format("{0:D2}:{1:D2}:{2:D2} · {3}", h, m, sec, clockStr)
                    : string.Format("{0:D2}:{1:D2}:{2:D2} · {3}", h, m, sec, clockStr);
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
                if (epoch > 100000000000.0) epoch /= 1000.0; // milliseconds
                return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(epoch);
            }
            double afterSec = GetDouble(d, "reset_after_seconds", -1.0);
            if (afterSec > 0.0) return nowUtc.AddSeconds(afterSec);
            return null;
        }

        // ==================== HTTP & FILE HELPERS ====================

        private static bool TryHttpJson(string method, string url, string bearerToken, string accountId, string anthropicBeta, out string responseText)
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
                if (!string.IsNullOrEmpty(bearerToken))
                {
                    req.Headers["Authorization"] = "Bearer " + bearerToken;
                }
                if (!string.IsNullOrEmpty(accountId))
                {
                    req.Headers["ChatGPT-Account-Id"] = accountId;
                }
                if (!string.IsNullOrEmpty(anthropicBeta))
                {
                    req.Headers["anthropic-beta"] = anthropicBeta;
                }
                if (string.Equals(method, "POST", StringComparison.OrdinalIgnoreCase))
                {
                    byte[] payload = Encoding.UTF8.GetBytes("{}");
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

        // ==================== MINIMAL ZERO-DEPENDENCY JSON PARSER (C# 5.0) ====================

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
                i++; // '{'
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
                i++; // '['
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
                i++; // '"'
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
