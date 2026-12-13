using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Serialization.Json;

namespace GlassDesk
{
    public static partial class DesktopLayoutManager
    {
        private static readonly object SnapshotLock = new object();

        private const uint SVGIO_ALLVIEW = 0x00000002;
        private const uint SVSI_POSITIONITEM = 0x00000002;
        private const uint SVSI_DESELECT = 0x00000000;
        private const uint FWF_AUTOARRANGE = 0x00000001;
        private const uint FWF_SNAPTOGRID = 0x00080000;
        private const uint SHGDN_NORMAL = 0x0000;
        private const uint SHGDN_INFOLDER = 0x0001;
        private const uint SHGDN_FORPARSING = 0x8000;

        private const int SHCNE_CREATE = 0x00000002;
        private const int SHCNE_UPDATEDIR = 0x00001000;
        private const int SHCNE_UPDATEITEM = 0x00002000;
        private const int SHCNE_ASSOCCHANGED = 0x08000000;
        private const uint SHCNF_IDLIST = 0x0000;
        private const uint SHCNF_PATHW = 0x0005;
        private const uint SHCNF_FLUSH = 0x1000;
        private const uint SHCNF_FLUSHNOWAIT = 0x3000;

        private const int GWL_STYLE = -16;
        private const int LVS_AUTOARRANGE = 0x0100;
        private const int LVM_GETITEMCOUNT = 0x1004;
        private const int LVM_GETITEMPOSITION = 0x1010;
        private const int LVM_REDRAWITEMS = 0x1015;
        private const int LVM_SETITEMPOSITION32 = 0x1031;
        private const int LVM_GETITEMSPACING = 0x1033;
        private const int LVM_SETEXTENDEDLISTVIEWSTYLE = 0x1036;
        private const int LVM_GETEXTENDEDLISTVIEWSTYLE = 0x1037;
        private const int LVM_GETITEMTEXTW = 0x1073;
        private const int LVIF_TEXT = 0x0001;
        private const int LVS_EX_SNAPTOGRID = 0x00080000;

        private const uint PROCESS_VM_OPERATION = 0x0008;
        private const uint PROCESS_VM_READ = 0x0010;
        private const uint PROCESS_VM_WRITE = 0x0020;
        private const uint MEM_COMMIT = 0x1000;
        private const uint MEM_RELEASE = 0x8000;
        private const uint PAGE_READWRITE = 0x04;

        private const uint SHGFI_ICON = 0x000000100;
        private const uint SHGFI_LARGEICON = 0x000000000;
        private const uint SHGFI_SMALLICON = 0x000000001;
        private const uint SHGFI_SYSICONINDEX = 0x000004000;

        public static string SnapshotPath
        {
            get { return Path.Combine(AppDataStore.DataDir, "desktop_layout.json"); }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct LVITEMW
        {
            public uint mask;
            public int iItem;
            public int iSubItem;
            public uint state;
            public uint stateMask;
            public IntPtr pszText;
            public int cchTextMax;
            public int iImage;
            public IntPtr lParam;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHFILEINFOW
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
            public string szTypeName;
        }

        #region Snapshot Persistence (desktop_layout.json)

        public static DesktopLayoutSnapshot LoadSnapshot()
        {
            lock (SnapshotLock)
                return ReadSnapshot(SnapshotPath) ?? ReadSnapshot(SnapshotPath + ".bak") ?? DesktopLayoutSnapshot.CreateEmpty();
        }

        private static DesktopLayoutSnapshot ReadSnapshot(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    byte[] bytes = File.ReadAllBytes(path);
                    int offset = (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) ? 3 : 0;
                    using (MemoryStream ms = new MemoryStream(bytes, offset, bytes.Length - offset))
                    {
                        DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(DesktopLayoutSnapshot));
                        DesktopLayoutSnapshot snap = ser.ReadObject(ms) as DesktopLayoutSnapshot;
                        if (snap != null)
                        {
                            if (snap.Entries == null) snap.Entries = new List<DesktopIconRecord>();
                            if (snap.CellW < 40) snap.CellW = 76;
                            if (snap.CellH < 40) snap.CellH = 98;
                            return snap;
                        }
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }
            return null;
        }

        public static bool SaveSnapshot(DesktopLayoutSnapshot snap)
        {
            if (snap == null) return false;
            lock (SnapshotLock)
            {
                try
                {
                    if (snap.Entries == null) snap.Entries = new List<DesktopIconRecord>();
                    string target = SnapshotPath;
                    // Never rotate a damaged primary over the only working backup.
                    string backup = ReadSnapshot(target) == null ? null : target + ".bak";
                    using (var ms = new MemoryStream())
                    {
                        new DataContractJsonSerializer(typeof(DesktopLayoutSnapshot)).WriteObject(ms, snap);
                        string error;
                        if (AppDataStore.WriteFileAtomicWithReplace(target, ms.ToArray(), backup, out error)) return true;
                        AppLog.Warn("Layout.Save", error, null);
                    }
                }
                catch (Exception ex) { AppLog.Warn("Layout.Save", ex.Message, ex); }
                return false;
            }
        }

        #endregion
    }
}
