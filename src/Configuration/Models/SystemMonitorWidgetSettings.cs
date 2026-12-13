using System.Runtime.Serialization;

namespace GlassDesk
{
    [DataContract]
    public class SystemMonitorWidgetSettings : IExtensibleDataObject
    {
        private ExtensionDataObject _extData;
        public ExtensionDataObject ExtensionData { get { return _extData; } set { _extData = value; } }

        [DataMember]
        public bool Enabled { get; set; }

        [DataMember]
        public string GpuSelectionMode { get; set; } // "auto" | "discrete" | "integrated"

        [DataMember]
        public bool ShowSparklines { get; set; }

        [DataMember]
        public bool ShowVram { get; set; }

        [DataMember]
        public bool SmartAlertsEnabled { get; set; }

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

        [OnDeserializing]
        private void OnDeserializing(StreamingContext ctx)
        {
            Enabled = true;
            GpuSelectionMode = "auto";
            ShowSparklines = true;
            ShowVram = true;
            SmartAlertsEnabled = true;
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
        }

        public static string NormalizeGpuSelectionMode(string mode)
        {
            string m = (mode ?? "auto").Trim().ToLowerInvariant();
            if (m != "auto" && m != "discrete" && m != "integrated") return "auto";
            return m;
        }

        public static SystemMonitorWidgetSettings CreateDefault()
        {
            SystemMonitorWidgetSettings s = new SystemMonitorWidgetSettings();
            s.Enabled = true;
            s.GpuSelectionMode = "auto";
            s.ShowSparklines = true;
            s.ShowVram = true;
            s.SmartAlertsEnabled = true;
            s.CompactMode = false;
            s.CornerRadius = -1.0;
            s.ScalePercent = 100;
            s.Left = -99999;
            s.Top = -99999;
            s.PinToDesktop = true;
            s.Locked = false;
            s.MonitorDeviceName = "";
            s.RelWorkX = -1.0;
            s.RelWorkY = -1.0;
            return s;
        }
    }
}
