using System;
using System.Runtime.Serialization;

namespace GlassDesk
{
    [DataContract]
    public class ThemeSettings : IExtensibleDataObject
    {
        private ExtensionDataObject _extData;
        public ExtensionDataObject ExtensionData { get { return _extData; } set { _extData = value; } }

        [DataMember]
        public string ColorPreset { get; set; }

        [DataMember]
        public string CustomHex { get; set; }

        [DataMember]
        public string FrostLevel { get; set; }

        [DataMember]
        public int CustomOpacity { get; set; }

        [DataMember]
        public bool SyncAll { get; set; }

        [DataMember]
        public bool SyncTaskbar { get; set; }

        [DataMember]
        public string BorderMode { get; set; }

        [DataMember]
        public string BorderCustomHex { get; set; }

        [DataMember]
        public int FeatherBlend { get; set; }

        [DataMember]
        public string GlassMaterial { get; set; } // "frosted" (default) or "liquid"

        [DataMember]
        public string BorderLaceStyle { get; set; } // "scallop" | "vine" | "cloud" | "starlight" | "petal" | "cyber"

        [DataMember]
        public bool FollowSystemTheme { get; set; }

        [DataMember]
        public string ActiveStorePackId { get; set; }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext ctx)
        {
            CustomOpacity = 43;
            FeatherBlend = 9;
            GlassMaterial = "frosted";
            BorderLaceStyle = "vine";
            FollowSystemTheme = false;
            ActiveStorePackId = "";
        }

        public static ThemeSettings CreateDefault()
        {
            // Minimalist default style: lavender Liquid Glass · 27% opacity · clean thin rim (no everyday lace)
            ThemeSettings t = new ThemeSettings();
            t.ColorPreset = "lavender";
            t.CustomHex = "#F4A261";
            t.FrostLevel = "custom";
            t.CustomOpacity = 27;
            t.SyncAll = true;
            t.SyncTaskbar = true;
            t.BorderMode = "normal";
            t.BorderCustomHex = "#FFFFFF";
            t.FeatherBlend = 9;
            t.GlassMaterial = "liquid";
            t.BorderLaceStyle = "vine";
            t.FollowSystemTheme = false;
            t.ActiveStorePackId = "";
            return t;
        }

        public ThemeSettings Clone()
        {
            ThemeSettings c = new ThemeSettings();
            c.ColorPreset = this.ColorPreset;
            c.CustomHex = this.CustomHex;
            c.FrostLevel = this.FrostLevel;
            c.CustomOpacity = this.CustomOpacity;
            c.SyncAll = this.SyncAll;
            c.SyncTaskbar = this.SyncTaskbar;
            c.BorderMode = this.BorderMode;
            c.BorderCustomHex = this.BorderCustomHex;
            c.FeatherBlend = this.FeatherBlend;
            c.GlassMaterial = string.IsNullOrEmpty(this.GlassMaterial) ? "frosted" : this.GlassMaterial;
            c.BorderLaceStyle = string.IsNullOrEmpty(this.BorderLaceStyle) ? "vine" : this.BorderLaceStyle;
            c.FollowSystemTheme = this.FollowSystemTheme;
            c.ActiveStorePackId = this.ActiveStorePackId ?? "";
            return c;
        }

        public bool VisualEquals(ThemeSettings other)
        {
            if (other == null) return false;
            return string.Equals(this.ColorPreset ?? "", other.ColorPreset ?? "", StringComparison.OrdinalIgnoreCase)
                && string.Equals(this.CustomHex ?? "", other.CustomHex ?? "", StringComparison.OrdinalIgnoreCase)
                && string.Equals(this.FrostLevel ?? "", other.FrostLevel ?? "", StringComparison.OrdinalIgnoreCase)
                && ThemeEngine.GetEffectiveOpacityPercent(this) == ThemeEngine.GetEffectiveOpacityPercent(other)
                && string.Equals(this.BorderMode ?? "normal", other.BorderMode ?? "normal", StringComparison.OrdinalIgnoreCase)
                && string.Equals(this.BorderCustomHex ?? "#FFFFFF", other.BorderCustomHex ?? "#FFFFFF", StringComparison.OrdinalIgnoreCase)
                && this.FeatherBlend == other.FeatherBlend
                && string.Equals(string.IsNullOrEmpty(this.GlassMaterial) ? "frosted" : this.GlassMaterial,
                                 string.IsNullOrEmpty(other.GlassMaterial) ? "frosted" : other.GlassMaterial,
                                 StringComparison.OrdinalIgnoreCase)
                && string.Equals(string.IsNullOrEmpty(this.BorderLaceStyle) ? "vine" : this.BorderLaceStyle,
                                 string.IsNullOrEmpty(other.BorderLaceStyle) ? "vine" : other.BorderLaceStyle,
                                 StringComparison.OrdinalIgnoreCase)
                && this.FollowSystemTheme == other.FollowSystemTheme
                && string.Equals(this.ActiveStorePackId ?? "", other.ActiveStorePackId ?? "", StringComparison.OrdinalIgnoreCase);
        }
    }
}
