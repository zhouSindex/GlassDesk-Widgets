using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace GlassDesk
{
    [DataContract]
    public class AiQuotaWidgetSettings : IExtensibleDataObject
    {
        private ExtensionDataObject _extData;
        public ExtensionDataObject ExtensionData { get { return _extData; } set { _extData = value; } }

        [DataMember]
        public bool Enabled { get; set; }

        [DataMember]
        public bool ShowClaude { get; set; }

        [DataMember]
        public bool ShowGemini { get; set; }

        [DataMember]
        public bool ShowChatGpt { get; set; }

        [DataMember]
        public bool AutoSyncLocalCli { get; set; }

        [DataMember]
        public int RefreshIntervalMinutes { get; set; } // 1..30

        [DataMember]
        public bool CompactMode { get; set; }

        [DataMember]
        public double CornerRadius { get; set; } // -1 = follow Dock, or 0..24

        [DataMember]
        public int ScalePercent { get; set; } // 75..140

        [DataMember]
        public double Left { get; set; }

        [DataMember]
        public double Top { get; set; }

        [DataMember]
        public bool PinToDesktop { get; set; }

        [DataMember]
        public bool Locked { get; set; }

        [DataMember]
        public string MonitorDeviceName { get; set; }

        [DataMember]
        public double RelWorkX { get; set; }

        [DataMember]
        public double RelWorkY { get; set; }

        [DataMember]
        public List<AiProviderCalibration> Calibrations { get; set; }

        [DataMember]
        public string DisplayMode { get; set; } // "all" (tile all accounts) | "tabs" (per-provider account switcher)

        [DataMember]
        public List<AiQuotaAccountConfig> Accounts { get; set; }

        [DataMember]
        public string SelectedClaudeAccountId { get; set; }

        [DataMember]
        public string SelectedGeminiAccountId { get; set; }

        [DataMember]
        public string SelectedChatGptAccountId { get; set; }

        public static string NormalizeDisplayMode(string mode)
        {
            string m = (mode ?? "").Trim().ToLowerInvariant();
            return (m == "tabs") ? "tabs" : "all";
        }

        public string GetSelectedAccountId(string providerKey)
        {
            string pk = AiQuotaAccountConfig.NormalizeProviderKey(providerKey);
            if (pk == "gemini") return SelectedGeminiAccountId ?? "";
            if (pk == "chatgpt") return SelectedChatGptAccountId ?? "";
            return SelectedClaudeAccountId ?? "";
        }

        public void SetSelectedAccountId(string providerKey, string accountId)
        {
            string pk = AiQuotaAccountConfig.NormalizeProviderKey(providerKey);
            if (pk == "gemini") SelectedGeminiAccountId = accountId ?? "";
            else if (pk == "chatgpt") SelectedChatGptAccountId = accountId ?? "";
            else SelectedClaudeAccountId = accountId ?? "";
        }

        public AiQuotaAccountConfig FindAccountById(string id)
        {
            if (Accounts == null || string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < Accounts.Count; i++)
            {
                if (Accounts[i] != null && string.Equals(Accounts[i].Id, id, StringComparison.OrdinalIgnoreCase))
                    return Accounts[i];
            }
            return null;
        }

        /// <summary>
        /// Ensures at least the 3 default provider slots exist, migrating legacy v2.2.x Show*/Calibrations seamlessly.
        /// </summary>
        public void EnsureAccountsInitialized()
        {
            DisplayMode = NormalizeDisplayMode(DisplayMode);
            if (Accounts == null) Accounts = new List<AiQuotaAccountConfig>();
            if (Accounts.Count == 0)
            {
                AiQuotaAccountConfig cl = AiQuotaAccountConfig.CreateDefaultForProvider("claude", "", ShowClaude);
                AiQuotaAccountConfig gm = AiQuotaAccountConfig.CreateDefaultForProvider("gemini", "", ShowGemini);
                AiQuotaAccountConfig cg = AiQuotaAccountConfig.CreateDefaultForProvider("chatgpt", "", ShowChatGpt);
                MigrateLegacyCalibration(cl, FindCalibration("claude"));
                MigrateLegacyCalibration(gm, FindCalibration("gemini"));
                MigrateLegacyCalibration(cg, FindCalibration("chatgpt"));
                Accounts.Add(cl);
                Accounts.Add(gm);
                Accounts.Add(cg);
            }
            for (int i = 0; i < Accounts.Count; i++)
            {
                AiQuotaAccountConfig a = Accounts[i];
                if (a == null) continue;
                a.ProviderKey = AiQuotaAccountConfig.NormalizeProviderKey(a.ProviderKey);
                if (string.IsNullOrEmpty(a.Id)) a.Id = "acc-" + a.ProviderKey + "-" + i;
                if (a.Label == null) a.Label = "";
                if (a.ProfileDir == null) a.ProfileDir = "";
                if (a.BoundEmail == null) a.BoundEmail = "";
                if (a.CachedFiveHourResetIsoUtc == null) a.CachedFiveHourResetIsoUtc = "";
                if (a.CachedSevenDayResetIsoUtc == null) a.CachedSevenDayResetIsoUtc = "";
                if (a.CachedSyncedIsoUtc == null) a.CachedSyncedIsoUtc = "";
                if (a.CachedPlanLabel == null) a.CachedPlanLabel = "";
            }
        }

        private static void MigrateLegacyCalibration(AiQuotaAccountConfig target, AiProviderCalibration legacy)
        {
            if (target == null || legacy == null || !legacy.UseManualOverride) return;
            target.UseManualOverride = true;
            target.FiveHourPercent = legacy.FiveHourPercent;
            target.FiveHourResetIsoUtc = legacy.FiveHourResetIsoUtc ?? "";
            target.SevenDayPercent = legacy.SevenDayPercent;
            target.SevenDayResetIsoUtc = legacy.SevenDayResetIsoUtc ?? "";
        }

        public AiProviderCalibration FindCalibration(string providerKey)
        {
            if (Calibrations == null || string.IsNullOrEmpty(providerKey)) return null;
            for (int i = 0; i < Calibrations.Count; i++)
            {
                if (Calibrations[i] != null && string.Equals(Calibrations[i].ProviderKey, providerKey, StringComparison.OrdinalIgnoreCase))
                    return Calibrations[i];
            }
            return null;
        }

        public AiProviderCalibration GetOrCreateCalibration(string providerKey)
        {
            if (Calibrations == null) Calibrations = new List<AiProviderCalibration>();
            AiProviderCalibration c = FindCalibration(providerKey);
            if (c == null)
            {
                c = AiProviderCalibration.CreateDefault(providerKey);
                Calibrations.Add(c);
            }
            return c;
        }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext ctx)
        {
            Enabled = true;
            ShowClaude = true;
            ShowGemini = true;
            ShowChatGpt = true;
            AutoSyncLocalCli = true;
            RefreshIntervalMinutes = 3;
            CompactMode = false;
            CornerRadius = -1.0;
            ScalePercent = 100;
            Left = -99999;
            Top = -99999;
            PinToDesktop = true;
            Locked = false;
            MonitorDeviceName = "";
            RelWorkX = -1.0;
            RelWorkY = -1.0;
            Calibrations = new List<AiProviderCalibration>();
            DisplayMode = "all";
            Accounts = new List<AiQuotaAccountConfig>();
            SelectedClaudeAccountId = "";
            SelectedGeminiAccountId = "";
            SelectedChatGptAccountId = "";
        }

        public static AiQuotaWidgetSettings CreateDefault()
        {
            AiQuotaWidgetSettings a = new AiQuotaWidgetSettings();
            a.Enabled = true;
            a.ShowClaude = true;
            a.ShowGemini = true;
            a.ShowChatGpt = true;
            a.AutoSyncLocalCli = true;
            a.RefreshIntervalMinutes = 3;
            a.CompactMode = false;
            a.CornerRadius = -1.0;
            a.ScalePercent = 100;
            a.Left = -99999;
            a.Top = -99999;
            a.PinToDesktop = true;
            a.Locked = false;
            a.MonitorDeviceName = "";
            a.RelWorkX = -1.0;
            a.RelWorkY = -1.0;
            a.Calibrations = new List<AiProviderCalibration>();
            a.DisplayMode = "all";
            a.Accounts = new List<AiQuotaAccountConfig>();
            a.EnsureAccountsInitialized();
            return a;
        }
    }
}
