using System.Collections.Generic;
using System.Runtime.Serialization;

namespace GlassDesk
{
    [DataContract]
    public class DockSettings : IExtensibleDataObject
    {
        private ExtensionDataObject _extData;
        public ExtensionDataObject ExtensionData { get { return _extData; } set { _extData = value; } }

        [DataMember]
        public string Id { get; set; }

        [DataMember]
        public string Name { get; set; }

        [DataMember]
        public bool ShowNameBadge { get; set; }

        [DataMember]
        public bool HideAppNames { get; set; }

        [DataMember]
        public bool UseCustomStyle { get; set; }

        [DataMember]
        public bool Visible { get; set; }

        [DataMember]
        public List<DockItemConfig> Items { get; set; }

        [DataMember]
        public double Left { get; set; }

        [DataMember]
        public double Top { get; set; }

        [DataMember]
        public double Width { get; set; }

        [DataMember]
        public double Speed { get; set; }

        [DataMember]
        public int Direction { get; set; }

        [DataMember]
        public bool PinToDesktop { get; set; }

        [DataMember]
        public bool Locked { get; set; }

        [DataMember]
        public bool Paused { get; set; }

        [DataMember]
        public bool WaterReflection { get; set; }

        [DataMember]
        public string ReflectionQuality { get; set; }

        [DataMember]
        public double CornerRadius { get; set; }

        [DataMember]
        public bool AutoCollectAndRestoreDesktop { get; set; }

        [DataMember]
        public bool WatchdogRestoreOnKill { get; set; }

        [DataMember]
        public bool LoopScrolling { get; set; }

        [DataMember]
        public bool StaticPagedMode { get; set; }

        [DataMember]
        public bool DrawerMode { get; set; }

        [DataMember]
        public List<string> ExcludedShortcutNames { get; set; }

        [DataMember]
        public ThemeSettings LocalTheme { get; set; }

        // Group E4: Per-monitor relative position memory (backward-compatible with Left/Top)
        [DataMember]
        public string MonitorDeviceName { get; set; }

        [DataMember]
        public double RelWorkX { get; set; }

        [DataMember]
        public double RelWorkY { get; set; }

        // Adaptive screen-proportional Conveyor scaling (60%..150% + AutoScaleToScreen)
        [DataMember]
        public bool AutoScaleToScreen { get; set; }

        [DataMember]
        public int ScalePercent { get; set; }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext ctx)
        {
            ShowNameBadge = false;
            HideAppNames = false;
            UseCustomStyle = false;
            CornerRadius = 20.0;
            ReflectionQuality = "high";
            AutoCollectAndRestoreDesktop = true;
            WatchdogRestoreOnKill = true;
            LoopScrolling = false;
            StaticPagedMode = false;
            DrawerMode = false;
            ExcludedShortcutNames = new List<string>();
            MonitorDeviceName = "";
            RelWorkX = -1.0;
            RelWorkY = -1.0;
            AutoScaleToScreen = false; // Preserve exact 100% size on existing upgraded configs
            ScalePercent = 100;
        }

        public static DockSettings CreateDefault()
        {
            DockSettings d = new DockSettings();
            d.Id = "dock-default";
            d.Name = "默认传送带";
            d.ShowNameBadge = false;
            d.HideAppNames = true;
            d.UseCustomStyle = false;
            d.Visible = true;
            d.Items = new List<DockItemConfig>();
            d.Left = -99999;
            d.Top = -99999;
            d.Width = 879;
            d.Speed = 48.0;
            d.Direction = 1;
            d.PinToDesktop = true;
            d.Locked = true;
            d.Paused = false;
            d.WaterReflection = false;
            d.ReflectionQuality = "high";
            d.CornerRadius = 24.0;
            d.AutoCollectAndRestoreDesktop = false; // Safe default: never remove newly added desktop shortcuts unless explicitly opted in
            d.WatchdogRestoreOnKill = true;
            d.LoopScrolling = false;
            d.StaticPagedMode = false;
            d.DrawerMode = false;
            d.ExcludedShortcutNames = new List<string>();
            d.LocalTheme = ThemeSettings.CreateDefault();
            d.MonitorDeviceName = "";
            d.RelWorkX = -1.0;
            d.RelWorkY = -1.0;
            d.AutoScaleToScreen = true; // New conveyors adapt automatically to screen resolution!
            d.ScalePercent = 100;
            return d;
        }
    }
}
