using System.Runtime.Serialization;

namespace GlassDesk
{
    [DataContract]
    public class AiProviderCalibration : IExtensibleDataObject
    {
        private ExtensionDataObject _extData;
        public ExtensionDataObject ExtensionData { get { return _extData; } set { _extData = value; } }

        [DataMember]
        public string ProviderKey { get; set; } // "claude" | "gemini" | "chatgpt"

        [DataMember]
        public bool UseManualOverride { get; set; }

        [DataMember]
        public double FiveHourPercent { get; set; }

        [DataMember]
        public string FiveHourResetIsoUtc { get; set; }

        [DataMember]
        public double SevenDayPercent { get; set; }

        [DataMember]
        public string SevenDayResetIsoUtc { get; set; }

        [DataMember]
        public string PlanLabel { get; set; }

        public static AiProviderCalibration CreateDefault(string key)
        {
            return new AiProviderCalibration
            {
                ProviderKey = key ?? "claude",
                UseManualOverride = false,
                FiveHourPercent = 0.0,
                FiveHourResetIsoUtc = "",
                SevenDayPercent = 0.0,
                SevenDayResetIsoUtc = "",
                PlanLabel = ""
            };
        }
    }
}
