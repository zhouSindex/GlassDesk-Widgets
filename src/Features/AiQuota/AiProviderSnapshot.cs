using System;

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
        public bool ServerBlocked;
        public bool WeeklyBlocked;
        public bool FivePending;
        public bool WeekPending;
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
                ServerBlocked = ServerBlocked, WeeklyBlocked = WeeklyBlocked, FivePending = FivePending, WeekPending = WeekPending,
                SourceKind = SourceKind,
                PlanLabel = PlanLabel,
                DetailNote = DetailNote,
                LastUpdatedUtc = LastUpdatedUtc
            };
        }
    }
}
