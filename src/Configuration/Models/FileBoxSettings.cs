using System;
using System.IO;
using System.Runtime.Serialization;

namespace GlassDesk
{
    [DataContract]
    public class FileBoxSettings : IExtensibleDataObject
    {
        private ExtensionDataObject _extData;
        public ExtensionDataObject ExtensionData { get { return _extData; } set { _extData = value; } }

        [DataMember]
        public bool Visible { get; set; }

        [DataMember]
        public string StoragePath { get; set; }

        [DataMember]
        public double Left { get; set; }

        [DataMember]
        public double Top { get; set; }

        [DataMember]
        public bool PinToDesktop { get; set; }

        [DataMember]
        public bool Locked { get; set; }

        [DataMember]
        public string SortMode { get; set; }

        [DataMember]
        public bool SidebarMode { get; set; }

        [DataMember]
        public string SidebarSide { get; set; }

        [DataMember]
        public string DropActionDefault { get; set; } // "ask" | "move" | "copy" | "shortcut"

        [DataMember]
        public ThemeSettings LocalTheme { get; set; }

        // Group E4: Per-monitor relative position memory
        [DataMember]
        public string MonitorDeviceName { get; set; }

        [DataMember]
        public double RelWorkX { get; set; }

        [DataMember]
        public double RelWorkY { get; set; }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext ctx)
        {
            SidebarMode = true;
            SidebarSide = "right";
            DropActionDefault = "ask";
            MonitorDeviceName = "";
            RelWorkX = -1.0;
            RelWorkY = -1.0;
        }

        public static FileBoxSettings CreateDefault()
        {
            FileBoxSettings f = new FileBoxSettings();
            f.Visible = true;
            f.StoragePath = Path.Combine(
                AppDataStore.DataDirOverride ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "桌面文件收纳箱");
            f.Left = -99999;
            f.Top = -99999;
            f.PinToDesktop = true;
            f.Locked = false;
            f.SortMode = "folders_recent";
            f.SidebarMode = true;
            f.SidebarSide = "right";
            f.DropActionDefault = "ask";
            f.LocalTheme = ThemeSettings.CreateDefault();
            f.MonitorDeviceName = "";
            f.RelWorkX = -1.0;
            f.RelWorkY = -1.0;
            return f;
        }
    }
}
