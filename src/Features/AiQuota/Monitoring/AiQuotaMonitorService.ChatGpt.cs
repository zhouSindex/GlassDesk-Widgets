using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;

namespace GlassDesk
{
    public sealed partial class AiQuotaMonitorService
    {
        private static AiProviderSnapshot ProbeChatGpt(string accId, string accLabel, string profileDir)
        {
            AiProviderSnapshot snap = CreateEmpty(accId, accLabel, KeyChatGpt);
            DateTime nowUtc = DateTime.UtcNow;
            bool isIsolated = !string.IsNullOrEmpty(profileDir);

            profileDir = ResolveCodexHome(profileDir);
            string token, accountId;
            ReadCodexCredentials(profileDir, out token, out accountId);
            if (!string.IsNullOrEmpty(token))
            {
                string body;
                if (TryHttpJson("GET", "https://chatgpt.com/backend-api/wham/usage", token, accountId, null, out body))
                {
                    AiProviderSnapshot parsed = ParseChatGptUsageJson(body, DateTime.UtcNow);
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

        // Pick one home per probe. Never pair the tokens of one installation with a log from another.
        private static string ResolveCodexHome(string profileDir)
        {
            if (!string.IsNullOrEmpty(profileDir)) return profileDir;
            string env = Environment.GetEnvironmentVariable("CODEX_HOME");
            if (!string.IsNullOrWhiteSpace(env)) return env;
            string home = Path.Combine(GetHomeDir(), ".codex");
            foreach (string path in new string[]{home, @"D:\Codex", @"D:\Tools\codex"})
                if (File.Exists(Path.Combine(path, "auth.json"))) return path;
            return home;
        }

        private static void ReadCodexCredentials(string profileDir, out string accessToken, out string accountId)
        {
            accessToken = null;
            accountId = null;
            string path = Path.Combine(ResolveCodexHome(profileDir), "auth.json");
            if (File.Exists(path))
            {
                try
                {
                    string json = File.ReadAllText(path, Encoding.UTF8);
                    Dictionary<string, object> d = MiniJson.Parse(json) as Dictionary<string, object>;
                    if (d == null) return;
                    Dictionary<string, object> toks = GetDict(d, "tokens");
                    accessToken = GetStr(toks, "access_token");
                    accountId = GetStr(toks, "account_id");
                    if (string.IsNullOrEmpty(accessToken)) accessToken = GetStr(d, "access_token");
                    if (!string.IsNullOrEmpty(accessToken)) return;
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaMonitorService"); }
            }
        }

        private static AiProviderSnapshot ReadLatestCodexSessionRateLimits(string profileDir, DateTime nowUtc)
        {
            string root = Path.Combine(ResolveCodexHome(profileDir), "sessions");
            if (!Directory.Exists(root)) return null;
            List<string> all = SafeEnumFiles(root, "*.jsonl", 5);
            AiProviderSnapshot best = null;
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
                    string tail;
                    try { tail = ReadFileTailUtf8(recent[fIdx].Value, 262144); }
                    catch (IOException) { continue; }
                    catch (UnauthorizedAccessException) { continue; }
                    string[] lines = tail.Split(new char[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int i = lines.Length - 1; i >= 0; i--)
                    {
                        if (lines[i].IndexOf("rate_limits", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        AiProviderSnapshot parsed = ParseCodexSessionRateLimitJson(lines[i], nowUtc);
                        if (parsed == null || parsed.LastUpdatedUtc < nowUtc.AddDays(-7)) continue;
                        if (best == null || parsed.LastUpdatedUtc > best.LastUpdatedUtc) best = parsed;
                    }
                }
            }
            catch (Exception ex) { AppLog.Swallow(ex, "AiQuotaMonitorService"); }
            if (best != null)
            {
                best.DetailNote = "Codex 本地日志 · " + best.LastUpdatedUtc.ToLocalTime().ToString("MM-dd HH:mm");
                if (!best.FiveHourResetUtc.HasValue && (nowUtc - best.LastUpdatedUtc).TotalHours >= 5)
                    best.FiveHourPercent = -1;
            }
            return best;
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

            object flag;
            s.ServerBlocked = (rl.TryGetValue("allowed",out flag) && object.Equals(flag,false))
                || (rl.TryGetValue("limit_reached",out flag) && object.Equals(flag,true));
            AssignWindowByDuration(s, w1, nowUtc, true);
            AssignWindowByDuration(s, w2, nowUtc, false);
            return (HasUsage(s) || s.ServerBlocked) ? s : null;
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
            string id = GetStr(rl, "limit_id");
            if (!string.IsNullOrEmpty(id) && !string.Equals(id, "codex", StringComparison.OrdinalIgnoreCase)) return null;
            s.PlanLabel = "Codex CLI";
            DateTime? stamp = ParseIsoUtc(GetStr(root, "timestamp") ?? GetStr(payload, "timestamp"));
            if (stamp > nowUtc.AddMinutes(5)) return null;
            s.LastUpdatedUtc = stamp ?? DateTime.MinValue;
            AssignWindowByDuration(s, p, s.LastUpdatedUtc, true);
            AssignWindowByDuration(s, sec, s.LastUpdatedUtc, false);
            return HasUsage(s) ? s : null;
        }
    }
}
