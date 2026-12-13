using System.Runtime.Serialization;

namespace GlassDesk
{
    [DataContract]
    public class MusicWidgetSettings : IExtensibleDataObject
    {
        private ExtensionDataObject _extData;
        public ExtensionDataObject ExtensionData { get { return _extData; } set { _extData = value; } }

        [DataMember]
        public bool Enabled { get; set; }

        [DataMember]
        public string VisualMode { get; set; } // "bars" | "wave" | "ring"

        [DataMember]
        public string ColorScheme { get; set; } // "auto" | "cyber" | "btth" | "aurora"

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
            VisualMode = "bars";
            ColorScheme = "auto";
            ScalePercent = 100;
            Left = -99999;
            Top = -99999;
            PinToDesktop = true;
            Locked = false;
            MonitorDeviceName = "";
            RelWorkX = -1.0;
            RelWorkY = -1.0;
        }

        public static string NormalizeVisualMode(string mode)
        {
            string m = (mode ?? "bars").Trim().ToLowerInvariant();
            if (m != "bars" && m != "wave" && m != "ring") return "bars";
            return m;
        }

        public static string NormalizeColorScheme(string scheme)
        {
            string s = (scheme ?? "auto").Trim().ToLowerInvariant();
            if (s != "auto" && s != "cyber" && s != "btth" && s != "aurora") return "auto";
            return s;
        }

        public static MusicWidgetSettings CreateDefault()
        {
            MusicWidgetSettings m = new MusicWidgetSettings();
            m.Enabled = true;
            m.VisualMode = "bars";
            m.ColorScheme = "auto";
            m.ScalePercent = 100;
            m.Left = -99999;
            m.Top = -99999;
            m.PinToDesktop = true;
            m.Locked = false;
            m.MonitorDeviceName = "";
            m.RelWorkX = -1.0;
            m.RelWorkY = -1.0;
            return m;
        }
    }
}
