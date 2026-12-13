using System.Runtime.Serialization;

namespace GlassDesk
{
    [DataContract]
    public class ClockWidgetSettings : IExtensibleDataObject
    {
        private ExtensionDataObject _extData;
        public ExtensionDataObject ExtensionData { get { return _extData; } set { _extData = value; } }

        [DataMember]
        public bool Enabled { get; set; }

        [DataMember]
        public string Style { get; set; } // "glass" | "neon" | "minimal"

        [DataMember]
        public bool Use24Hour { get; set; }

        [DataMember]
        public bool ShowSeconds { get; set; }

        [DataMember]
        public bool ShowLunar { get; set; }

        [DataMember]
        public int ScalePercent { get; set; } // 75..150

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
            Style = "glass";
            Use24Hour = true;
            ShowSeconds = true;
            ShowLunar = true;
            ScalePercent = 100;
            Left = -99999;
            Top = -99999;
            PinToDesktop = true;
            Locked = false;
            MonitorDeviceName = "";
            RelWorkX = -1.0;
            RelWorkY = -1.0;
        }

        public static string NormalizeStyle(string style)
        {
            string s = (style ?? "glass").Trim().ToLowerInvariant();
            if (s != "glass" && s != "neon" && s != "minimal") return "glass";
            return s;
        }

        public static ClockWidgetSettings CreateDefault()
        {
            ClockWidgetSettings c = new ClockWidgetSettings();
            c.Enabled = true;
            c.Style = "glass";
            c.Use24Hour = true;
            c.ShowSeconds = true;
            c.ShowLunar = true;
            c.ScalePercent = 100;
            c.Left = -99999;
            c.Top = -99999;
            c.PinToDesktop = true;
            c.Locked = false;
            c.MonitorDeviceName = "";
            c.RelWorkX = -1.0;
            c.RelWorkY = -1.0;
            return c;
        }
    }
}
