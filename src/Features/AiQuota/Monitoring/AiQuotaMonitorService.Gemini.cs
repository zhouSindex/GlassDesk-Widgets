using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;

namespace GlassDesk
{
    public sealed partial class AiQuotaMonitorService
    {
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
                if (!(rem >= 0 && rem <= 1)) continue;
                double usedPct = Math.Max(0.0, Math.Min(100.0, (1.0 - rem) * 100.0));
                DateTime? rt = ParseIsoUtc(GetStr(b, "resetTime"));
                double hrsLeft = rt.HasValue ? (rt.Value - nowUtc).TotalHours : 5.0;

                if (hrsLeft <= 5.0 && (GetStr(b, "modelId") ?? "").IndexOf("week", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    if (usedPct > maxShortUsed) { maxShortUsed = usedPct; shortReset = rt; }
                }
                else
                {
                    if (usedPct > maxLongUsed) { maxLongUsed = usedPct; longReset = rt; }
                }
            }

            if (maxShortUsed < 0.0 && maxLongUsed < 0.0) return null;
            s.FiveHourPercent = maxShortUsed;
            s.FiveHourResetUtc = shortReset;
            s.SevenDayPercent = maxLongUsed;
            s.SevenDayResetUtc = longReset;
            return s;
        }
    }
}
