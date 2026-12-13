using System.Runtime.Serialization;

namespace GlassDesk
{
    [DataContract]
    public class PerformanceSettings : IExtensibleDataObject
    {
        private ExtensionDataObject _extData;
        public ExtensionDataObject ExtensionData { get { return _extData; } set { _extData = value; } }

        [DataMember]
        public int TargetFps { get; set; } // 0 = Unlimited, 30..240 = FPS cap

        [DataMember]
        public bool SmoothMode { get; set; }

        // Phase 2: 4-tier performance presets & non-destructive power/audio controls
        [DataMember]
        public string Preset { get; set; } // "low" | "balanced" | "high" | "ultra" | "custom"

        [DataMember]
        public string CustomBasePreset { get; set; } // underlying tier when Preset == "custom"

        [DataMember]
        public bool PauseOnLockScreen { get; set; }

        [DataMember]
        public bool AvoidFullscreenFocus { get; set; }

        [DataMember]
        public bool BatteryAutoLowPower { get; set; }

        [DataMember]
        public int AudioVolumePercent { get; set; } // 0..100

        [DataMember]
        public bool SoundMuted { get; set; }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext ctx)
        {
            TargetFps = 60;
            SmoothMode = false;
            Preset = "";
            CustomBasePreset = RenderPerformance.TierBalanced;
            PauseOnLockScreen = true;
            AvoidFullscreenFocus = true;
            BatteryAutoLowPower = true;
            AudioVolumePercent = 100;
            SoundMuted = false;
        }

        public static PerformanceSettings CreateDefault()
        {
            PerformanceSettings p = new PerformanceSettings();
            p.TargetFps = 60;
            p.SmoothMode = false;
            p.Preset = RenderPerformance.TierBalanced;
            p.CustomBasePreset = RenderPerformance.TierBalanced;
            p.PauseOnLockScreen = true;
            p.AvoidFullscreenFocus = true;
            p.BatteryAutoLowPower = true;
            p.AudioVolumePercent = 100;
            p.SoundMuted = false;
            return p;
        }
    }
}
