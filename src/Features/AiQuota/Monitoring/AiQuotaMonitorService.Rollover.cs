using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace GlassDesk
{
    public sealed partial class AiQuotaMonitorService
    {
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
                res.ServerBlocked = false;
                res.FiveHourPercent = Math.Max(0.0, Math.Min(100.0, acc.FiveHourPercent));
                res.SevenDayPercent = Math.Max(0.0, Math.Min(100.0, acc.SevenDayPercent));
                res.FiveHourResetUtc = ParseIsoUtc(acc.FiveHourResetIsoUtc);
                res.SevenDayResetUtc = ParseIsoUtc(acc.SevenDayResetIsoUtc);
                res.DetailNote = "当前使用手动计时校准（双击卡片可修改或取消勾选恢复自动检测）。";
            }

            bool manual = res.SourceKind == "manual";
            bool weeklyLimit = res.SevenDayPercent >= 100.0;
            if (res.FiveHourResetUtc.HasValue && res.FiveHourResetUtc.Value <= nowUtc)
            {
                res.FivePending = !manual;
                res.FiveHourPercent = manual ? 0.0 : -1.0;
                res.FiveHourResetUtc = null;
            }
            if (res.SevenDayResetUtc.HasValue && res.SevenDayResetUtc.Value <= nowUtc)
            {
                res.WeekPending = !manual;
                res.SevenDayPercent = manual ? 0.0 : -1.0;
                res.SevenDayResetUtc = null;
            }
            // Both limits have to permit use. Keep distinct raw deadlines in the cache.
            if (res.SevenDayPercent >= 100.0)
            {
                res.WeeklyBlocked = true;
                res.FiveHourPercent = 100.0;
            }
            else if (res.ServerBlocked && !res.FivePending && !res.WeekPending)
            {
                res.FiveHourPercent = 100;
            }
            else if ((weeklyLimit && res.WeekPending || res.ServerBlocked) && res.FiveHourPercent < 100.0)
            {
                res.FivePending = true;
                res.FiveHourPercent = -1.0;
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
            s.LastUpdatedUtc = ParseIsoUtc(acc.CachedSyncedIsoUtc) ?? DateTime.MinValue;
            if (!s.FiveHourResetUtc.HasValue && nowUtc - s.LastUpdatedUtc >= TimeSpan.FromHours(5))
                s.FiveHourPercent = -1;
            if (!s.SevenDayResetUtc.HasValue && nowUtc - s.LastUpdatedUtc >= TimeSpan.FromDays(7))
                s.SevenDayPercent = -1;
            string who = !string.IsNullOrEmpty(acc.BoundEmail) ? (" (" + acc.BoundEmail + ")") : "";
            s.DetailNote = "上次官方同步快照" + who + (s.LastUpdatedUtc == DateTime.MinValue ? "" :
                " · " + s.LastUpdatedUtc.ToLocalTime().ToString("MM-dd HH:mm")) + "。切回该账号后可重新同步。";
            return s;
        }

        private static bool HasUsage(AiProviderSnapshot s)
        {
            return s.FiveHourPercent >= 0.0 || s.SevenDayPercent >= 0.0;
        }

        private static void AssignWindowByDuration(AiProviderSnapshot s, Dictionary<string, object> win, DateTime nowUtc, bool defaultFiveHour)
        {
            if (win == null) return;
            // Codex used_percent uses percentage points, including values between zero and one.
            double pct = win.ContainsKey("used_percent") ? GetDouble(win, "used_percent", -1.0)
                : NormalizePercent(GetDouble(win, "utilization", -1.0));
            if (!(pct >= 0.0 && pct <= 100.0)) return;
            DateTime? resetUtc = ParseTimestampOrSeconds(win, nowUtc);
            double secs = GetDouble(win, "limit_window_seconds", GetDouble(win, "window_minutes", 0.0) * 60);
            if (secs > 0 && secs != 18000 && secs != 604800) return;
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
            if (!(raw >= 0.0 && raw <= 100.0)) return -1.0;
            if (raw <= 1.0 && raw > 0.0) return Math.Round(raw * 100.0, 1);
            return Math.Max(0.0, Math.Min(100.0, Math.Round(raw, 1)));
        }

        public static double ComputeRemainingPercent(double usedPercent)
        {
            if (!(usedPercent >= 0.0 && usedPercent <= 100.0)) return -1.0;
            return 100.0 - usedPercent;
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
                    return totalHrs <= maxHrs ? (DateTime?)nowUtc.AddHours(totalHrs) : null;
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
                    if (!dtM.Groups[1].Success && cand <= localNow) cand = cand.AddYears(1);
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
                    if (candidate <= localNow) candidate = candidate.AddDays(1);
                    return candidate.ToUniversalTime();
                }
            }

            // 4) Plain number (minutes for 5h window, hours for 7d window)
            double val;
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out val) && val > 0.0)
            {
                if (val > maxUnits) return null;
                double clamped = val;
                return isHoursUnit ? nowUtc.AddHours(clamped) : nowUtc.AddMinutes(clamped);
            }
            return null;
        }

        public static string FormatResetSummary(DateTime? resetUtc, DateTime nowUtc, bool isZh)
        {
            if (!resetUtc.HasValue) return isZh ? "重置时间未知" : "Reset unknown";
            TimeSpan rem = resetUtc.Value - nowUtc;
            if (rem.Ticks <= 0) return isZh ? "待同步" : "Pending";
            rem = TimeSpan.FromSeconds(Math.Ceiling(rem.TotalSeconds));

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
                    ? string.Format("{0}天{1}时{2}分 · {3}", d, h, rem.Minutes, clockStr)
                    : string.Format("{0}d {1}h {2}m · {3}", d, h, rem.Minutes, clockStr);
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
            string iso = GetStr(d, "resets_at") ?? GetStr(d, "reset_at");
            if (!string.IsNullOrEmpty(iso))
            {
                DateTime? parsedIso = ParseIsoUtc(iso);
                if (parsedIso.HasValue) return parsedIso;
            }
            double epoch = GetDouble(d, "reset_at", GetDouble(d, "resets_at", -1.0));
            if (epoch > 1000000000.0 && epoch < 253402300799000.0)
            {
                if (epoch > 100000000000.0) epoch /= 1000.0;
                return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(epoch);
            }
            double afterSec = GetDouble(d, "reset_after_seconds", -1.0);
            if (afterSec >= 0.0 && afterSec <= 604800.0 && nowUtc != DateTime.MinValue) return nowUtc.AddSeconds(afterSec);
            return null;
        }
    }
}
