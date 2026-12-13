using System.Collections.Generic;
using System.Runtime.Serialization;

namespace GlassDesk
{
    [DataContract]
    public class GlassDeskConfig : IExtensibleDataObject
    {
        private ExtensionDataObject _extData;
        public ExtensionDataObject ExtensionData { get { return _extData; } set { _extData = value; } }

        [DataMember]
        public string Language { get; set; }

        [DataMember]
        public ThemeSettings GlobalTheme { get; set; }

        [DataMember]
        public DockSettings Dock { get; set; }

        [DataMember]
        public List<DockSettings> Docks { get; set; }

        [DataMember]
        public FileBoxSettings FileBox { get; set; }

        [DataMember]
        public MusicWidgetSettings MusicWidget { get; set; }

        [DataMember]
        public ClockWidgetSettings ClockWidget { get; set; }

        [DataMember]
        public AiQuotaWidgetSettings AiQuotaWidget { get; set; }

        [DataMember]
        public SystemMonitorWidgetSettings SystemMonitorWidget { get; set; }

        [DataMember]
        public FestivalSettings Festival { get; set; }

        [DataMember]
        public UpdateSettings Update { get; set; }

        [DataMember]
        public PerformanceSettings Performance { get; set; }

        [DataMember]
        public bool Initialized { get; set; }

        [DataMember]
        public int ConfigSchemaVersion { get; set; }

        [DataMember]
        public TypographySettings Typography { get; set; }

        [DataMember]
        public bool InstalledMode { get; set; }

        [DataMember]
        public string InstallDir { get; set; }

        [DataMember]
        public bool CreatedStartMenuShortcut { get; set; }

        [DataMember]
        public string StartMenuShortcutPath { get; set; }

        [DataMember]
        public bool CreatedDesktopEntry { get; set; }

        [DataMember]
        public string DesktopEntryPath { get; set; }

        // Forward-compatible fields reserved for Phase 2/3 (Star reminder & 4-tier performance presets)
        [DataMember]
        public string PerformancePreset { get; set; }

        [DataMember]
        public string SupportPromptState { get; set; } // "" | "later" | "supported" | "dismissed"

        [DataMember]
        public int SessionLaunchCount { get; set; }

        [DataMember]
        public bool PendingSupportPrompt { get; set; }

        [DataMember]
        public bool FirstInstallPromptShown { get; set; }

        [DataMember]
        public int LastPromptedMilestone { get; set; }

        [DataMember]
        public bool StartExpandedOnBoot { get; set; }

        // System Taskbar visibility mode: "keep" | "autohide" | "hide"
        [DataMember]
        public string SystemTaskbarMode { get; set; }

        [DataMember]
        public bool TaskbarHideNoticeShown { get; set; }

        // Running-app window Genie suction/pop-out animation toggle
        [DataMember]
        public bool WindowGenieAnimationEnabled { get; set; }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext ctx)
        {
            Language = "zh-CN";
            MusicWidget = MusicWidgetSettings.CreateDefault();
            ClockWidget = ClockWidgetSettings.CreateDefault();
            AiQuotaWidget = AiQuotaWidgetSettings.CreateDefault();
            SystemMonitorWidget = SystemMonitorWidgetSettings.CreateDefault();
            Festival = FestivalSettings.CreateDefault();
            Update = UpdateSettings.CreateDefault();
            Performance = PerformanceSettings.CreateDefault();
            ConfigSchemaVersion = 1; // Legacy v1.7.0 and older configs lack this field -> triggers one-time backup migration
            PerformancePreset = "";
            SupportPromptState = "";
            FirstInstallPromptShown = false;
            LastPromptedMilestone = 0;
            StartExpandedOnBoot = true;
            SystemTaskbarMode = "keep";
            TaskbarHideNoticeShown = false;
            WindowGenieAnimationEnabled = true;
        }

        public static GlassDeskConfig CreateDefault()
        {
            GlassDeskConfig cfg = new GlassDeskConfig();
            cfg.Language = "zh-CN";
            cfg.GlobalTheme = ThemeSettings.CreateDefault();
            cfg.Dock = DockSettings.CreateDefault();
            cfg.Docks = new List<DockSettings> { cfg.Dock };
            cfg.FileBox = FileBoxSettings.CreateDefault();
            cfg.MusicWidget = MusicWidgetSettings.CreateDefault();
            cfg.ClockWidget = ClockWidgetSettings.CreateDefault();
            cfg.AiQuotaWidget = AiQuotaWidgetSettings.CreateDefault();
            cfg.SystemMonitorWidget = SystemMonitorWidgetSettings.CreateDefault();
            cfg.Festival = FestivalSettings.CreateDefault();
            cfg.Update = UpdateSettings.CreateDefault();
            cfg.Performance = PerformanceSettings.CreateDefault();
            cfg.Initialized = false;
            cfg.ConfigSchemaVersion = 3;
            cfg.Typography = new TypographySettings();
            cfg.PerformancePreset = "balanced";
            cfg.SupportPromptState = "";
            cfg.FirstInstallPromptShown = false;
            cfg.LastPromptedMilestone = 0;
            cfg.StartExpandedOnBoot = true;
            cfg.SystemTaskbarMode = "keep";
            cfg.TaskbarHideNoticeShown = false;
            cfg.WindowGenieAnimationEnabled = true;
            return cfg;
        }
    }
}
