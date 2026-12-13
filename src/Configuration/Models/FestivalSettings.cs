using System;
using System.Runtime.Serialization;

namespace GlassDesk
{
    [DataContract]
    public class FestivalSettings : IExtensibleDataObject
    {
        private ExtensionDataObject _extData;
        public ExtensionDataObject ExtensionData { get { return _extData; } set { _extData = value; } }

        [DataMember]
        public bool Enabled { get; set; }

        [DataMember]
        public string Mode { get; set; }

        [DataMember]
        public string RegionOverride { get; set; }

        [DataMember]
        public string StarryPhaseOverride { get; set; }

        [DataMember]
        public int DecorScalePercent { get; set; }

        // Group C8: Easter egg master switch & photosensitivity-safe reduced flash mode
        [DataMember]
        public bool EasterEggsEnabled { get; set; }

        [DataMember]
        public bool ReducedFlashMode { get; set; }

        // Opt-out keeps existing configurations enabled automatically.
        [DataMember(EmitDefaultValue=false)]
        public bool OceanEventsOff { get; set; }

        // Group E3: Remember first Creeper blast confirmation so accidental single-click never hijacks desktop
        [DataMember]
        public bool CreeperClickConfirmed { get; set; }

        // BTTH Flame Lotus: Remember first-time completed/skipped full-screen entrance
        [DataMember]
        public bool BtthIntroSeen { get; set; }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext ctx)
        {
            Enabled = true;
            Mode = "auto";
            RegionOverride = "auto";
            StarryPhaseOverride = "auto";
            DecorScalePercent = 60;
            EasterEggsEnabled = true;
            ReducedFlashMode = false;
            CreeperClickConfirmed = false;
            BtthIntroSeen = false;
        }

        public static FestivalSettings CreateDefault()
        {
            // Keep everyday desktop clean & minimal; festival decorations turn on when enabled by user
            FestivalSettings f = new FestivalSettings();
            f.Enabled = false;
            f.Mode = "auto";
            f.StarryPhaseOverride = "auto";
            f.DecorScalePercent = 60;
            f.RegionOverride = "auto";
            f.EasterEggsEnabled = true;
            f.ReducedFlashMode = false;
            f.CreeperClickConfirmed = false;
            f.BtthIntroSeen = false;
            return f;
        }

        public FestivalSettings Clone()
        {
            FestivalSettings c = new FestivalSettings();
            c.Enabled = this.Enabled;
            c.Mode = string.IsNullOrEmpty(this.Mode) ? "auto" : this.Mode;
            c.RegionOverride = string.IsNullOrEmpty(this.RegionOverride) ? "auto" : this.RegionOverride;
            c.StarryPhaseOverride = string.IsNullOrEmpty(this.StarryPhaseOverride) ? "auto" : this.StarryPhaseOverride;
            c.DecorScalePercent = this.DecorScalePercent;
            c.EasterEggsEnabled = this.EasterEggsEnabled;
            c.ReducedFlashMode = this.ReducedFlashMode;
            c.OceanEventsOff = this.OceanEventsOff;
            c.CreeperClickConfirmed = this.CreeperClickConfirmed;
            c.BtthIntroSeen = this.BtthIntroSeen;
            return c;
        }

        public bool ContentEquals(FestivalSettings other)
        {
            if (other == null) return false;
            return this.Enabled == other.Enabled
                && string.Equals(this.Mode ?? "auto", other.Mode ?? "auto", StringComparison.OrdinalIgnoreCase)
                && string.Equals(this.RegionOverride ?? "auto", other.RegionOverride ?? "auto", StringComparison.OrdinalIgnoreCase)
                && string.Equals(this.StarryPhaseOverride ?? "auto", other.StarryPhaseOverride ?? "auto", StringComparison.OrdinalIgnoreCase)
                && this.DecorScalePercent == other.DecorScalePercent
                && this.EasterEggsEnabled == other.EasterEggsEnabled
                && this.OceanEventsOff == other.OceanEventsOff
                && this.ReducedFlashMode == other.ReducedFlashMode;
        }
    }
}
