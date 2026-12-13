using System;
using System.IO;
using System.Runtime.Serialization;

namespace GlassDesk
{
    [DataContract]
    public class AiQuotaAccountConfig : IExtensibleDataObject
    {
        private ExtensionDataObject _extData;
        public ExtensionDataObject ExtensionData { get { return _extData; } set { _extData = value; } }

        [DataMember]
        public string Id { get; set; }

        [DataMember]
        public string ProviderKey { get; set; } // "claude" | "gemini" | "chatgpt"

        [DataMember]
        public string Label { get; set; }

        [DataMember]
        public string ProfileDir { get; set; } // "" = default system home dir; non-empty = isolated profile dir!

        [DataMember]
        public bool Visible { get; set; }

        [DataMember]
        public bool UseManualOverride { get; set; }

        [DataMember]
        public double FiveHourPercent { get; set; } // internal consumed% 0..100

        [DataMember]
        public string FiveHourResetIsoUtc { get; set; }

        [DataMember]
        public double SevenDayPercent { get; set; } // internal consumed% 0..100

        [DataMember]
        public string SevenDayResetIsoUtc { get; set; }

        // Email-matched official snapshot persistence (essential for single-session CLIs like Antigravity `agy`
        // so inactive accounts retain their exact real 0%/remaining % and reset countdown after switching!)
        [DataMember(EmitDefaultValue = false)]
        public string BoundEmail { get; set; }

        [DataMember(EmitDefaultValue = false)]
        public bool HasCachedSnapshot { get; set; }

        [DataMember(EmitDefaultValue = false)]
        public double CachedFiveHourPercent { get; set; }

        [DataMember(EmitDefaultValue = false)]
        public string CachedFiveHourResetIsoUtc { get; set; }

        [DataMember(EmitDefaultValue = false)]
        public double CachedSevenDayPercent { get; set; }

        [DataMember(EmitDefaultValue = false)]
        public string CachedSevenDayResetIsoUtc { get; set; }

        [DataMember(EmitDefaultValue = false)]
        public string CachedSyncedIsoUtc { get; set; }

        [DataMember(EmitDefaultValue = false)]
        public string CachedPlanLabel { get; set; }

        public bool IsDefaultProfile
        {
            get { return string.IsNullOrEmpty(ProfileDir); }
        }

        public static string NormalizeProviderKey(string key)
        {
            string k = (key ?? "").Trim().ToLowerInvariant();
            if (k == "gemini") return "gemini";
            if (k == "chatgpt" || k == "codex" || k == "openai") return "chatgpt";
            return "claude";
        }

        public static AiQuotaAccountConfig CreateDefaultForProvider(string providerKey, string label, bool visible)
        {
            string pk = NormalizeProviderKey(providerKey);
            return new AiQuotaAccountConfig
            {
                Id = "default-" + pk,
                ProviderKey = pk,
                Label = label ?? "",
                ProfileDir = "",
                Visible = visible,
                UseManualOverride = false,
                FiveHourPercent = 0.0,
                FiveHourResetIsoUtc = "",
                SevenDayPercent = 0.0,
                SevenDayResetIsoUtc = ""
            };
        }

        public static AiQuotaAccountConfig CreateIsolatedAccount(string providerKey, string label, string baseProfilesDir)
        {
            string pk = NormalizeProviderKey(providerKey);
            string id = "acc-" + pk + "-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            string dir = !string.IsNullOrEmpty(baseProfilesDir) ? Path.Combine(baseProfilesDir, id) : "";
            return new AiQuotaAccountConfig
            {
                Id = id,
                ProviderKey = pk,
                Label = string.IsNullOrWhiteSpace(label) ? pk : label.Trim(),
                ProfileDir = dir,
                Visible = true,
                UseManualOverride = false,
                FiveHourPercent = 0.0,
                FiveHourResetIsoUtc = "",
                SevenDayPercent = 0.0,
                SevenDayResetIsoUtc = ""
            };
        }
    }
}
