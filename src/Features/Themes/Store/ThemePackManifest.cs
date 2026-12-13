using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace GlassDesk
{
    #region Official Theme Store Data Contracts

    [DataContract]
    public class ThemePackManifest
    {
        [DataMember(Name = "id")]
        public string Id { get; set; }

        [DataMember(Name = "name_zh")]
        public string NameZh { get; set; }

        [DataMember(Name = "name_tw")]
        public string NameTw { get; set; }

        [DataMember(Name = "name_en")]
        public string NameEn { get; set; }

        [DataMember(Name = "desc_zh")]
        public string DescZh { get; set; }

        [DataMember(Name = "desc_tw")]
        public string DescTw { get; set; }

        [DataMember(Name = "desc_en")]
        public string DescEn { get; set; }

        [DataMember(Name = "author")]
        public string Author { get; set; }

        [DataMember(Name = "version")]
        public string Version { get; set; }

        [DataMember(Name = "min_app_version")]
        public string MinAppVersion { get; set; }

        [DataMember(Name = "size_bytes")]
        public long SizeBytes { get; set; }

        [DataMember(Name = "sha256")]
        public string Sha256 { get; set; }

        [DataMember(Name = "download_url")]
        public string DownloadUrl { get; set; }

        [DataMember(Name = "preview_accent_hex")]
        public string PreviewAccentHex { get; set; }

        [DataMember(Name = "animation_load")]
        public string AnimationLoad { get; set; } // "low" | "medium" | "high"

        [DataMember(Name = "changes")]
        public List<string> Changes { get; set; } // "color","material","border","decor","animation","audio"

        // Pure declarative parameters (executable animation logic stays strictly in GlassDesk.exe!)
        [DataMember(Name = "color_preset")]
        public string ColorPreset { get; set; }

        [DataMember(Name = "custom_hex")]
        public string CustomHex { get; set; }

        [DataMember(Name = "glass_material")]
        public string GlassMaterial { get; set; }

        [DataMember(Name = "custom_opacity")]
        public int CustomOpacity { get; set; }

        [DataMember(Name = "border_mode")]
        public string BorderMode { get; set; }

        [DataMember(Name = "border_lace_style")]
        public string BorderLaceStyle { get; set; }

        [DataMember(Name = "border_custom_hex")]
        public string BorderCustomHex { get; set; }

        [DataMember(Name = "feather_blend")]
        public int FeatherBlend { get; set; }

        [DataMember(Name = "follow_system_theme")]
        public bool FollowSystemTheme { get; set; }

        [DataMember(Name = "festival_mode")]
        public string FestivalMode { get; set; } // "" | "starry" | "sakura" | ...

        [DataMember(Name = "starry_phase_override")]
        public string StarryPhaseOverride { get; set; }

        [DataMember(Name = "decor_scale_percent")]
        public int DecorScalePercent { get; set; }

        public string GetLocalizedName()
        {
            string lang = L.CurrentLanguage ?? "zh-CN";
            if (lang.StartsWith("zh-TW", StringComparison.OrdinalIgnoreCase) || lang.StartsWith("zh-HK", StringComparison.OrdinalIgnoreCase))
            {
                if (!string.IsNullOrEmpty(NameTw)) return NameTw;
            }
            if (lang.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
            {
                if (!string.IsNullOrEmpty(NameZh)) return NameZh;
            }
            if (!string.IsNullOrEmpty(NameEn)) return NameEn;
            return NameZh ?? Id ?? "Theme";
        }

        public string GetLocalizedDesc()
        {
            string lang = L.CurrentLanguage ?? "zh-CN";
            if (lang.StartsWith("zh-TW", StringComparison.OrdinalIgnoreCase) || lang.StartsWith("zh-HK", StringComparison.OrdinalIgnoreCase))
            {
                if (!string.IsNullOrEmpty(DescTw)) return DescTw;
            }
            if (lang.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
            {
                if (!string.IsNullOrEmpty(DescZh)) return DescZh;
            }
            if (!string.IsNullOrEmpty(DescEn)) return DescEn;
            return DescZh ?? "";
        }
    }

    [DataContract]
    public class ThemeCatalogDto
    {
        [DataMember(Name = "schema_version")]
        public int SchemaVersion { get; set; }

        [DataMember(Name = "updated_utc")]
        public string UpdatedUtc { get; set; }

        [DataMember(Name = "packs")]
        public List<ThemePackManifest> Packs { get; set; }
    }

    #endregion
}
