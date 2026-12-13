using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace GlassDesk
{
    public sealed partial class AiQuotaMonitorService
    {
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
                if (allowRebind && !string.IsNullOrEmpty(normActive))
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
                else if (!allowRebind && acc.IsDefaultProfile && accBound.Length == 0 && (allAccounts == null || allAccounts.Count == 1))
                {
                    // Unidentified sessions must not replace a bound account.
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
                                    p.HasCachedSnapshot = false;
                                    p.CachedFiveHourPercent = p.CachedSevenDayPercent = -1.0;
                                    p.CachedFiveHourResetIsoUtc = p.CachedSevenDayResetIsoUtc = "";
                                    p.CachedSyncedIsoUtc = p.CachedPlanLabel = "";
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
            if (targetGroup == null && firstWithBuckets != null && string.IsNullOrEmpty(GetStr(firstWithBuckets, "name") ?? GetStr(firstWithBuckets, "displayName")))
                targetGroup = firstWithBuckets;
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
                if (!b.ContainsKey("remaining_fraction") && !b.ContainsKey("remainingFraction"))
                {
                    // Go's `encoding/json` `omitempty` omits `remaining_fraction` when it equals 0.0 (exhausted bucket)!
                    // If a real future reset_time (or exhausted description) is present, accurately treat it as 0% remaining.
                    string bDesc = (GetStr(b, "description") ?? "").ToLowerInvariant();
                    if (rt.HasValue || bDesc.IndexOf("exhaust", StringComparison.Ordinal) >= 0 || Regex.IsMatch(bDesc, @"(?<![\d.])0%"))
                    {
                        rem = 0.0;
                    }
                    else
                    {
                        continue;
                    }
                }
                if (!(rem >= 0 && rem <= 1)) continue;
                double usedPct = (1.0 - rem) * 100.0;

                string win = (GetStr(b, "window") ?? "").ToLowerInvariant();
                string bid = (GetStr(b, "id") ?? GetStr(b, "bucketId") ?? "").ToLowerInvariant();
                string bname = (GetStr(b, "name") ?? GetStr(b, "displayName") ?? "").ToLowerInvariant();

                bool isWeekly = (win.IndexOf("week", StringComparison.Ordinal) >= 0 || win == "7d" || bid.Contains("7d") || bname.Contains("7 day")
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
                    if (hrs > 5.0) { sevenUsed = usedPct; sevenReset = rt; }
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
            snap.FiveHourPercent = fiveUsed;
            snap.FiveHourResetUtc = fiveReset;
            snap.SevenDayPercent = sevenUsed;
            snap.SevenDayResetUtc = sevenReset;
            string groupLabel = GetStr(targetGroup, "name") ?? GetStr(targetGroup, "displayName") ?? "Gemini Models";
            snap.DetailNote = "已通过 Antigravity CLI (agy usage --json · " + groupLabel + ") 实时同步 Gemini 官方余量。";
            return snap;
        }
    }
}
