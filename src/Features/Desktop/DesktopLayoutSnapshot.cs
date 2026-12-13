using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace GlassDesk
{
    [DataContract]
    public class DesktopIconRecord
    {
        [DataMember]
        public string ParsingPath { get; set; }

        [DataMember]
        public string FileName { get; set; }

        [DataMember]
        public string DisplayName { get; set; }

        [DataMember]
        public int X { get; set; }

        [DataMember]
        public int Y { get; set; }

        [DataMember]
        public int OrderIndex { get; set; }

        [DataMember]
        public bool IsPinnedOriginal { get; set; }

        [DataMember]
        public bool WasSyntheticFallback { get; set; }

        [DataMember]
        public int LastSyntheticX { get; set; }

        [DataMember]
        public int LastSyntheticY { get; set; }
    }

    [DataContract]
    public class DesktopLayoutSnapshot
    {
        [DataMember]
        public int ScreenWidth { get; set; }

        [DataMember]
        public int ScreenHeight { get; set; }

        [DataMember]
        public int CellW { get; set; }

        [DataMember]
        public int CellH { get; set; }

        [DataMember]
        public string CapturedAtUtc { get; set; }

        [DataMember]
        public List<DesktopIconRecord> Entries { get; set; }

        public static DesktopLayoutSnapshot CreateEmpty()
        {
            DesktopLayoutSnapshot s = new DesktopLayoutSnapshot();
            s.CellW = 76;
            s.CellH = 98;
            s.CapturedAtUtc = "";
            s.Entries = new List<DesktopIconRecord>();
            return s;
        }
    }

    internal class LiveDesktopIcon
    {
        public IntPtr Pidl;
        public int ListViewIndex;
        public string ParsingPath;
        public string FileName;
        public string DisplayName;
        public int X;
        public int Y;
    }
}
