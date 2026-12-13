using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;

namespace GlassDesk
{
    public sealed partial class AiQuotaMonitorService
    {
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
    }
}
