using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;
using Forms = System.Windows.Forms;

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

    public static class DesktopLayoutManager
    {
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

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

        #region Official Windows Shell COM Interfaces (IFolderView2 / IShellFolder / IShellWindows)

        [ComImport]
        [Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85")]
        [InterfaceType(ComInterfaceType.InterfaceIsDual)]
        private interface IShellWindows
        {
            int Count { get; }
            [return: MarshalAs(UnmanagedType.IDispatch)]
            object Item([In, MarshalAs(UnmanagedType.Struct)] object index);
            [return: MarshalAs(UnmanagedType.IUnknown)]
            object _NewEnum();
            void Register([In, MarshalAs(UnmanagedType.IDispatch)] object pid, int hwnd, int swClass, out int plCookie);
            void RegisterPending(int lThreadId, [In] ref object pvarloc, [In] ref object pvarlocRoot, int swClass, out int plCookie);
            void Revoke(int lCookie);
            void OnNavigate(int lCookie, [In] ref object pvarLoc);
            void OnActivated(int lCookie, [MarshalAs(UnmanagedType.VariantBool)] bool fActive);
            [return: MarshalAs(UnmanagedType.IDispatch)]
            object FindWindowSW([In] ref object pvarLoc, [In] ref object pvarLocRoot, int swClass, out int phwnd, int swfwOptions);
        }

        [ComImport]
        [Guid("6D5140C1-7436-11CE-8034-00AA006009FA")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IServiceProviderCom
        {
            [PreserveSig]
            int QueryService(ref Guid guidService, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppvObject);
        }

        [ComImport]
        [Guid("000214E2-0000-0000-C000-000000000046")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellBrowser
        {
            [PreserveSig] int GetWindow(out IntPtr phwnd);
            [PreserveSig] int ContextSensitiveHelp(bool fEnterMode);
            [PreserveSig] int InsertMenusSB(IntPtr hmenuShared, IntPtr lpMenuWidths);
            [PreserveSig] int SetMenuSB(IntPtr hmenuShared, IntPtr holemenuRes, IntPtr hwndActiveObject);
            [PreserveSig] int RemoveMenusSB(IntPtr hmenuShared);
            [PreserveSig] int SetStatusTextSB([MarshalAs(UnmanagedType.LPWStr)] string pszStatusText);
            [PreserveSig] int EnableModelessSB(bool fEnable);
            [PreserveSig] int TranslateAcceleratorSB(IntPtr pmsg, ushort wID);
            [PreserveSig] int BrowseObject(IntPtr pidl, uint wFlags);
            [PreserveSig] int GetViewStateStream(uint grfMode, out IntPtr ppStrm);
            [PreserveSig] int GetControlWindow(uint id, out IntPtr lphwnd);
            [PreserveSig] int SendControlMsg(uint id, uint uMsg, IntPtr wParam, IntPtr lParam, out IntPtr pret);
            [PreserveSig] int QueryActiveShellView([MarshalAs(UnmanagedType.IUnknown)] out object ppshv);
        }

        [ComImport]
        [Guid("CDE725B0-CCC9-4519-917E-325D72FAB4CE")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFolderView
        {
            [PreserveSig] int GetCurrentViewMode(out uint pViewMode);
            [PreserveSig] int SetCurrentViewMode(uint viewMode);
            [PreserveSig] int GetFolder(ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
            [PreserveSig] int Item(int iItemIndex, out IntPtr ppidl);
            [PreserveSig] int ItemCount(uint uFlags, out int pcItems);
            [PreserveSig] int Items(uint uFlags, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
            [PreserveSig] int GetSelectionMarkedItem(out int piItem);
            [PreserveSig] int GetFocusedItem(out int piItem);
            [PreserveSig] int GetItemPosition(IntPtr pidl, out POINT ppt);
            [PreserveSig] int GetSpacing(ref POINT ppt);
            [PreserveSig] int GetDefaultSpacing(out POINT ppt);
            [PreserveSig] int GetAutoArrange();
            [PreserveSig] int SelectItem(int iItem, uint dwFlags);
            [PreserveSig] int SelectAndPositionItems(
                uint cidl,
                [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] IntPtr[] apidl,
                [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] POINT[] apt,
                uint dwFlags);
        }

        [ComImport]
        [Guid("1AF3A467-214F-4298-908E-06B03E0B39F9")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFolderView2
        {
            // Inherited IFolderView slots (exact ShObjIdl_core.h vtable order)
            [PreserveSig] int GetCurrentViewMode(out uint pViewMode);
            [PreserveSig] int SetCurrentViewMode(uint viewMode);
            [PreserveSig] int GetFolder(ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
            [PreserveSig] int Item(int iItemIndex, out IntPtr ppidl);
            [PreserveSig] int ItemCount(uint uFlags, out int pcItems);
            [PreserveSig] int Items(uint uFlags, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
            [PreserveSig] int GetSelectionMarkedItem(out int piItem);
            [PreserveSig] int GetFocusedItem(out int piItem);
            [PreserveSig] int GetItemPosition(IntPtr pidl, out POINT ppt);
            [PreserveSig] int GetSpacing(ref POINT ppt);
            [PreserveSig] int GetDefaultSpacing(out POINT ppt);
            [PreserveSig] int GetAutoArrange();
            [PreserveSig] int SelectItem(int iItem, uint dwFlags);
            [PreserveSig] int SelectAndPositionItems(
                uint cidl,
                [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] IntPtr[] apidl,
                [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] POINT[] apt,
                uint dwFlags);
            // IFolderView2 slots
            [PreserveSig] int SetGroupBy(IntPtr key, bool fAscending);
            [PreserveSig] int GetGroupBy(IntPtr pkey, out bool pfAscending);
            [PreserveSig] int SetViewProperty(IntPtr pidl, IntPtr propkey, IntPtr propvar);
            [PreserveSig] int GetViewProperty(IntPtr pidl, IntPtr propkey, IntPtr propvar);
            [PreserveSig] int SetTileViewProperties(IntPtr pidl, [MarshalAs(UnmanagedType.LPWStr)] string pszPropList);
            [PreserveSig] int SetExtendedTileViewProperties(IntPtr pidl, [MarshalAs(UnmanagedType.LPWStr)] string pszPropList);
            [PreserveSig] int SetText(int iType, [MarshalAs(UnmanagedType.LPWStr)] string pwszText);
            [PreserveSig] int SetCurrentFolderFlags(uint dwMask, uint dwFlags);
            [PreserveSig] int GetCurrentFolderFlags(out uint pdwFlags);
        }

        [ComImport]
        [Guid("000214E6-0000-0000-C000-000000000046")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellFolder
        {
            [PreserveSig] int ParseDisplayName(IntPtr hwnd, IntPtr pbc, [MarshalAs(UnmanagedType.LPWStr)] string pszDisplayName, ref uint pchEaten, out IntPtr ppidl, ref uint pdwAttributes);
            [PreserveSig] int EnumObjects(IntPtr hwnd, uint grfFlags, out IntPtr ppenumIDList);
            [PreserveSig] int BindToObject(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);
            [PreserveSig] int BindToStorage(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);
            [PreserveSig] int CompareIDs(IntPtr lParam, IntPtr pidl1, IntPtr pidl2);
            [PreserveSig] int CreateViewObject(IntPtr hwndOwner, ref Guid riid, out IntPtr ppv);
            [PreserveSig] int GetAttributesOf(uint cidl, IntPtr apidl, ref uint rgfInOut);
            [PreserveSig] int GetUIObjectOf(IntPtr hwndOwner, uint cidl, IntPtr apidl, ref Guid riid, IntPtr rgfReserved, out IntPtr ppv);
            [PreserveSig] int GetDisplayNameOf(IntPtr pidl, uint uFlags, IntPtr pName);
        }

        private class ComDesktopView : IDisposable
        {
            public object ShellWindowsObj;
            public object DispObj;
            public object BrowserObj;
            public object ShellViewObj;
            public IFolderView FolderView;
            public IFolderView2 FolderView2;
            public IShellFolder DesktopFolder;

            public void Dispose()
            {
                ReleaseCom(ref DesktopFolder);
                FolderView2 = null;
                FolderView = null;
                ReleaseComObj(ref ShellViewObj);
                ReleaseComObj(ref BrowserObj);
                ReleaseComObj(ref DispObj);
                ReleaseComObj(ref ShellWindowsObj);
            }

            private static void ReleaseCom<T>(ref T comObj) where T : class
            {
                if (comObj != null)
                {
                    try { Marshal.ReleaseComObject(comObj); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }
                    comObj = null;
                }
            }

            private static void ReleaseComObj(ref object comObj)
            {
                if (comObj != null)
                {
                    try { Marshal.ReleaseComObject(comObj); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }
                    comObj = null;
                }
            }
        }

        #endregion

        #region Win32 P/Invoke

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        private static extern int StrRetToBufW(IntPtr pstr, IntPtr pidl, StringBuilder pszBuf, uint cchBuf);

        [DllImport("shell32.dll")]
        private static extern void SHChangeNotify(int wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SHGetFileInfoW(string pszPath, uint dwFileAttributes, ref SHFILEINFOW psfi, uint cbFileInfo, uint uFlags);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool DeleteFileW(string lpFileName);

        [DllImport("user32.dll")]
        private static extern bool InvalidateRect(IntPtr hWnd, IntPtr lpRect, bool bErase);

        [DllImport("user32.dll")]
        private static extern bool UpdateWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr VirtualAllocEx(IntPtr hProcess, IntPtr lpAddress, IntPtr dwSize, uint flAllocationType, uint flProtect);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool VirtualFreeEx(IntPtr hProcess, IntPtr lpAddress, IntPtr dwSize, uint dwFreeType);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool WriteProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, byte[] lpBuffer, IntPtr nSize, out IntPtr lpNumberOfBytesWritten);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool ReadProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, byte[] lpBuffer, IntPtr nSize, out IntPtr lpNumberOfBytesRead);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        #endregion

        #region Snapshot Persistence (desktop_layout.json)

        public static DesktopLayoutSnapshot LoadSnapshot()
        {
            try
            {
                string path = SnapshotPath;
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
            return DesktopLayoutSnapshot.CreateEmpty();
        }

        public static void SaveSnapshot(DesktopLayoutSnapshot snap)
        {
            if (snap == null) return;
            try
            {
                if (snap.Entries == null) snap.Entries = new List<DesktopIconRecord>();
                using (MemoryStream ms = new MemoryStream())
                {
                    DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(DesktopLayoutSnapshot));
                    ser.WriteObject(ms, snap);
                    string json = Utf8NoBom.GetString(ms.ToArray());
                    string target = SnapshotPath;
                    string tmp = target + ".tmp";
                    File.WriteAllText(tmp, json, Utf8NoBom);
                    try
                    {
                        if (File.Exists(target))
                        {
                            File.Copy(tmp, target, true);
                            File.Delete(tmp);
                        }
                        else
                        {
                            File.Move(tmp, target);
                        }
                    }
                    catch
                    {
                        File.WriteAllText(target, json, Utf8NoBom);
                        try { if (File.Exists(tmp)) File.Delete(tmp); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }
        }

        #endregion

        #region Desktop View Access (Official IFolderView2 COM -> SysListView32 Fallback)

        private static ComDesktopView TryAcquireDesktopView()
        {
            ComDesktopView holder = new ComDesktopView();
            try
            {
                Type swType = Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39"));
                if (swType == null) return null;
                holder.ShellWindowsObj = Activator.CreateInstance(swType);
                IShellWindows sw = holder.ShellWindowsObj as IShellWindows;
                if (sw == null) { holder.Dispose(); return null; }

                object loc = 0; // CSIDL_DESKTOP
                object empty = Type.Missing;
                int hwndOut;
                holder.DispObj = sw.FindWindowSW(ref loc, ref empty, 8 /* SWC_DESKTOP */, out hwndOut, 1 /* SWFO_NEEDDISPATCH */);
                if (holder.DispObj == null) { holder.Dispose(); return null; }

                IServiceProviderCom sp = holder.DispObj as IServiceProviderCom;
                if (sp == null) { holder.Dispose(); return null; }

                Guid sidTopBrowser = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837");
                Guid iidShellBrowser = new Guid("000214E2-0000-0000-C000-000000000046");
                int hr = sp.QueryService(ref sidTopBrowser, ref iidShellBrowser, out holder.BrowserObj);
                if (hr != 0 || holder.BrowserObj == null) { holder.Dispose(); return null; }

                IShellBrowser sb = holder.BrowserObj as IShellBrowser;
                if (sb == null) { holder.Dispose(); return null; }

                hr = sb.QueryActiveShellView(out holder.ShellViewObj);
                if (hr != 0 || holder.ShellViewObj == null) { holder.Dispose(); return null; }

                holder.FolderView = holder.ShellViewObj as IFolderView;
                holder.FolderView2 = holder.ShellViewObj as IFolderView2;
                if (holder.FolderView == null) { holder.Dispose(); return null; }

                Guid iidShellFolder = new Guid("000214E6-0000-0000-C000-000000000046");
                object folderObj;
                hr = holder.FolderView.GetFolder(ref iidShellFolder, out folderObj);
                if (hr != 0 || folderObj == null) { holder.Dispose(); return null; }
                holder.DesktopFolder = folderObj as IShellFolder;
                if (holder.DesktopFolder == null) { holder.Dispose(); return null; }

                return holder;
            }
            catch
            {
                holder.Dispose();
                return null;
            }
        }

        private static string ReadPidlName(IShellFolder folder, IntPtr pidl, uint flags, IntPtr strRetBuf, StringBuilder sb)
        {
            if (folder == null || pidl == IntPtr.Zero) return "";
            try
            {
                int hr = folder.GetDisplayNameOf(pidl, flags, strRetBuf);
                if (hr != 0) return "";
                sb.Length = 0;
                int hr2 = StrRetToBufW(strRetBuf, pidl, sb, (uint)sb.Capacity);
                return (hr2 == 0) ? sb.ToString().Trim() : "";
            }
            catch
            {
                return "";
            }
        }

        private static List<LiveDesktopIcon> EnumerateComIcons(ComDesktopView view, out int cellW, out int cellH)
        {
            List<LiveDesktopIcon> list = new List<LiveDesktopIcon>();
            cellW = 76;
            cellH = 98;
            if (view == null || view.FolderView == null) return list;

            try
            {
                POINT spPt = new POINT();
                if (view.FolderView.GetSpacing(ref spPt) == 0 && spPt.X >= 40 && spPt.Y >= 40)
                {
                    cellW = spPt.X;
                    cellH = spPt.Y;
                }
                else if (view.FolderView.GetDefaultSpacing(out spPt) == 0 && spPt.X >= 40 && spPt.Y >= 40)
                {
                    cellW = spPt.X;
                    cellH = spPt.Y;
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }

            int count;
            if (view.FolderView.ItemCount(SVGIO_ALLVIEW, out count) != 0 || count <= 0) return list;

            IntPtr strRetBuf = Marshal.AllocHGlobal(544);
            StringBuilder sb = new StringBuilder(520);
            try
            {
                for (int i = 0; i < count; i++)
                {
                    IntPtr pidl;
                    if (view.FolderView.Item(i, out pidl) != 0 || pidl == IntPtr.Zero) continue;

                    POINT pt;
                    if (view.FolderView.GetItemPosition(pidl, out pt) != 0)
                    {
                        Marshal.FreeCoTaskMem(pidl);
                        continue;
                    }

                    string parsing = ReadPidlName(view.DesktopFolder, pidl, SHGDN_FORPARSING, strRetBuf, sb);
                    string inFolder = ReadPidlName(view.DesktopFolder, pidl, SHGDN_INFOLDER | SHGDN_FORPARSING, strRetBuf, sb);
                    string display = ReadPidlName(view.DesktopFolder, pidl, SHGDN_NORMAL, strRetBuf, sb);
                    string fileName = "";
                    if (!string.IsNullOrEmpty(parsing) && parsing.IndexOf('\\') >= 0)
                    {
                        try { fileName = Path.GetFileName(parsing); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }
                    }
                    if (string.IsNullOrEmpty(fileName) && !string.IsNullOrEmpty(inFolder) && !inFolder.StartsWith("::{"))
                    {
                        fileName = inFolder;
                    }

                    LiveDesktopIcon icon = new LiveDesktopIcon();
                    icon.Pidl = pidl;
                    icon.ListViewIndex = i;
                    icon.ParsingPath = parsing ?? "";
                    icon.FileName = fileName ?? "";
                    icon.DisplayName = display ?? "";
                    icon.X = pt.X;
                    icon.Y = pt.Y;
                    list.Add(icon);
                }
            }
            finally
            {
                Marshal.FreeHGlobal(strRetBuf);
            }
            return list;
        }

        private static void FreeLiveIcons(List<LiveDesktopIcon> list)
        {
            if (list == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Pidl != IntPtr.Zero)
                {
                    try { Marshal.FreeCoTaskMem(list[i].Pidl); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }
                    list[i].Pidl = IntPtr.Zero;
                }
            }
            list.Clear();
        }

        private static IntPtr GetDesktopListViewHandle()
        {
            IntPtr defHost = NativeMethods.GetDesktopDefViewHost();
            if (defHost == IntPtr.Zero) return IntPtr.Zero;
            IntPtr shellView = NativeMethods.FindWindowEx(defHost, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (shellView == IntPtr.Zero) return IntPtr.Zero;
            IntPtr lv = NativeMethods.FindWindowEx(shellView, IntPtr.Zero, "SysListView32", "FolderView");
            if (lv == IntPtr.Zero) lv = NativeMethods.FindWindowEx(shellView, IntPtr.Zero, "SysListView32", null);
            return lv;
        }

        private static List<LiveDesktopIcon> EnumerateListViewIcons(IntPtr lv, out int cellW, out int cellH)
        {
            List<LiveDesktopIcon> list = new List<LiveDesktopIcon>();
            cellW = 76;
            cellH = 98;
            if (lv == IntPtr.Zero) return list;

            int spacing = SendMessage(lv, LVM_GETITEMSPACING, IntPtr.Zero, IntPtr.Zero).ToInt32();
            int cw = spacing & 0xFFFF;
            int ch = (spacing >> 16) & 0xFFFF;
            if (cw >= 40) cellW = cw;
            if (ch >= 40) cellH = ch;

            int count = SendMessage(lv, LVM_GETITEMCOUNT, IntPtr.Zero, IntPtr.Zero).ToInt32();
            if (count <= 0) return list;

            uint pid;
            GetWindowThreadProcessId(lv, out pid);
            IntPtr hProc = OpenProcess(PROCESS_VM_OPERATION | PROCESS_VM_READ | PROCESS_VM_WRITE, false, pid);
            if (hProc == IntPtr.Zero) return list;

            IntPtr remoteMem = IntPtr.Zero;
            try
            {
                int lviSize = Marshal.SizeOf(typeof(LVITEMW));
                int textBytes = 520;
                int ptSize = Marshal.SizeOf(typeof(POINT));
                remoteMem = VirtualAllocEx(hProc, IntPtr.Zero, new IntPtr(lviSize + textBytes + ptSize + 16), MEM_COMMIT, PAGE_READWRITE);
                if (remoteMem == IntPtr.Zero) return list;

                IntPtr remoteText = new IntPtr(remoteMem.ToInt64() + lviSize);
                IntPtr remotePt = new IntPtr(remoteText.ToInt64() + textBytes);

                byte[] lviBuf = new byte[lviSize];
                byte[] textBuf = new byte[textBytes];
                byte[] ptBuf = new byte[ptSize];

                for (int i = 0; i < count; i++)
                {
                    LVITEMW lvi = new LVITEMW { mask = LVIF_TEXT, iItem = i, iSubItem = 0, pszText = remoteText, cchTextMax = 256 };
                    IntPtr localPtr = Marshal.AllocHGlobal(lviSize);
                    try { Marshal.StructureToPtr(lvi, localPtr, false); Marshal.Copy(localPtr, lviBuf, 0, lviSize); }
                    finally { Marshal.FreeHGlobal(localPtr); }

                    IntPtr written;
                    WriteProcessMemory(hProc, remoteMem, lviBuf, new IntPtr(lviSize), out written);
                    int chars = SendMessage(lv, LVM_GETITEMTEXTW, new IntPtr(i), remoteMem).ToInt32();
                    string display = "";
                    if (chars > 0)
                    {
                        IntPtr read;
                        int toRead = Math.Min(textBytes, chars * 2);
                        if (ReadProcessMemory(hProc, remoteText, textBuf, new IntPtr(toRead), out read))
                        {
                            display = Encoding.Unicode.GetString(textBuf, 0, toRead).TrimEnd('\0');
                        }
                    }

                    SendMessage(lv, LVM_GETITEMPOSITION, new IntPtr(i), remotePt);
                    IntPtr readPt;
                    int x = 0, y = 0;
                    if (ReadProcessMemory(hProc, remotePt, ptBuf, new IntPtr(ptSize), out readPt))
                    {
                        x = BitConverter.ToInt32(ptBuf, 0);
                        y = BitConverter.ToInt32(ptBuf, 4);
                    }

                    LiveDesktopIcon icon = new LiveDesktopIcon();
                    icon.Pidl = IntPtr.Zero;
                    icon.ListViewIndex = i;
                    icon.DisplayName = display ?? "";
                    icon.FileName = "";
                    icon.ParsingPath = "";
                    icon.X = x;
                    icon.Y = y;
                    list.Add(icon);
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }
            finally
            {
                if (remoteMem != IntPtr.Zero) VirtualFreeEx(hProc, remoteMem, IntPtr.Zero, MEM_RELEASE);
                CloseHandle(hProc);
            }
            return list;
        }

        public static bool CanQueryComDesktopView(out int liveCount)
        {
            liveCount = 0;
            using (ComDesktopView view = TryAcquireDesktopView())
            {
                if (view == null) return false;
                int cw, ch;
                List<LiveDesktopIcon> icons = EnumerateComIcons(view, out cw, out ch);
                liveCount = icons.Count;
                FreeLiveIcons(icons);
                return true;
            }
        }

        #endregion

        #region Capture & Snapshot Merging

        private static List<LiveDesktopIcon> CaptureLiveIconsAny(out int cellW, out int cellH, out bool usedCom)
        {
            cellW = 76;
            cellH = 98;
            usedCom = false;
            using (ComDesktopView view = TryAcquireDesktopView())
            {
                if (view != null)
                {
                    List<LiveDesktopIcon> comIcons = EnumerateComIcons(view, out cellW, out cellH);
                    if (comIcons.Count > 0)
                    {
                        // Caller only needs metadata/coords; free PIDLs immediately
                        for (int i = 0; i < comIcons.Count; i++)
                        {
                            if (comIcons[i].Pidl != IntPtr.Zero)
                            {
                                Marshal.FreeCoTaskMem(comIcons[i].Pidl);
                                comIcons[i].Pidl = IntPtr.Zero;
                            }
                        }
                        usedCom = true;
                        return comIcons;
                    }
                    FreeLiveIcons(comIcons);
                }
            }

            IntPtr lv = GetDesktopListViewHandle();
            return EnumerateListViewIcons(lv, out cellW, out cellH);
        }

        private static void AssignColumnMajorOrder(List<DesktopIconRecord> entries, int cellW)
        {
            if (entries == null || entries.Count == 0) return;
            int colSnap = Math.Max(32, cellW / 2);
            List<DesktopIconRecord> sorted = new List<DesktopIconRecord>(entries);
            sorted.Sort(delegate(DesktopIconRecord a, DesktopIconRecord b)
            {
                int colA = (int)Math.Round((double)a.X / colSnap);
                int colB = (int)Math.Round((double)b.X / colSnap);
                if (Math.Abs(a.X - b.X) <= colSnap) colA = colB;
                int cmpCol = colA.CompareTo(colB);
                if (cmpCol != 0) return cmpCol;
                int cmpY = a.Y.CompareTo(b.Y);
                if (cmpY != 0) return cmpY;
                return a.X.CompareTo(b.X);
            });
            for (int i = 0; i < sorted.Count; i++)
            {
                sorted[i].OrderIndex = i;
            }
        }

        private static DesktopIconRecord FindRecordForLive(DesktopLayoutSnapshot snap, LiveDesktopIcon live)
        {
            if (snap == null || snap.Entries == null || live == null) return null;
            // 1. Exact full parsing path (distinguishes CLSIDs, user vs public desktop)
            if (!string.IsNullOrEmpty(live.ParsingPath))
            {
                for (int i = 0; i < snap.Entries.Count; i++)
                {
                    if (string.Equals(snap.Entries[i].ParsingPath, live.ParsingPath, StringComparison.OrdinalIgnoreCase))
                        return snap.Entries[i];
                }
            }
            // 2. Exact filename with extension (survives Public Desktop -> User Desktop fallback!)
            if (!string.IsNullOrEmpty(live.FileName))
            {
                for (int i = 0; i < snap.Entries.Count; i++)
                {
                    if (string.Equals(snap.Entries[i].FileName, live.FileName, StringComparison.OrdinalIgnoreCase))
                        return snap.Entries[i];
                }
            }
            // 3. Exact display name
            if (!string.IsNullOrEmpty(live.DisplayName))
            {
                for (int i = 0; i < snap.Entries.Count; i++)
                {
                    DesktopIconRecord r = snap.Entries[i];
                    if (string.Equals(r.DisplayName, live.DisplayName, StringComparison.OrdinalIgnoreCase))
                        return r;
                    if (!string.IsNullOrEmpty(r.FileName))
                    {
                        string noExt = Path.GetFileNameWithoutExtension(r.FileName);
                        if (string.Equals(noExt, live.DisplayName, StringComparison.OrdinalIgnoreCase))
                            return r;
                    }
                }
            }
            return null;
        }

        public static DesktopIconRecord FindRecordForDockItem(DesktopLayoutSnapshot snap, DockItemConfig item)
        {
            if (snap == null || snap.Entries == null || item == null) return null;
            string origPath = item.OriginalDesktopPath ?? "";
            string origFile = !string.IsNullOrEmpty(origPath) ? Path.GetFileName(origPath) : "";
            string managedFile = !string.IsNullOrEmpty(item.Path) ? Path.GetFileName(item.Path) : "";
            string cleanName = item.Name ?? "";

            // 1. Exact original desktop path
            if (!string.IsNullOrEmpty(origPath))
            {
                for (int i = 0; i < snap.Entries.Count; i++)
                {
                    if (string.Equals(snap.Entries[i].ParsingPath, origPath, StringComparison.OrdinalIgnoreCase))
                        return snap.Entries[i];
                }
            }
            // 2. Exact filename (e.g. Antigravity.lnk or ksolaunch.exe.lnk)
            for (int i = 0; i < snap.Entries.Count; i++)
            {
                string rf = snap.Entries[i].FileName;
                if (string.IsNullOrEmpty(rf)) continue;
                if ((!string.IsNullOrEmpty(origFile) && string.Equals(rf, origFile, StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrEmpty(managedFile) && string.Equals(rf, managedFile, StringComparison.OrdinalIgnoreCase)))
                {
                    return snap.Entries[i];
                }
            }
            // 3. Display name or basename
            for (int i = 0; i < snap.Entries.Count; i++)
            {
                DesktopIconRecord r = snap.Entries[i];
                if (!string.IsNullOrEmpty(cleanName) &&
                    (string.Equals(r.DisplayName, cleanName, StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(r.DisplayName, cleanName + ".exe", StringComparison.OrdinalIgnoreCase)))
                {
                    return r;
                }
                if (!string.IsNullOrEmpty(origFile))
                {
                    string noExt = Path.GetFileNameWithoutExtension(origFile);
                    if (string.Equals(r.DisplayName, noExt, StringComparison.OrdinalIgnoreCase)) return r;
                }
                if (!string.IsNullOrEmpty(managedFile))
                {
                    string noExt = Path.GetFileNameWithoutExtension(managedFile);
                    if (string.Equals(r.DisplayName, noExt, StringComparison.OrdinalIgnoreCase)) return r;
                }
            }
            return null;
        }

        private static bool MatchesLiveToDockItem(LiveDesktopIcon live, DockItemConfig item, string actualRestoredPath)
        {
            if (live == null || item == null) return false;
            if (!string.IsNullOrEmpty(actualRestoredPath) && !string.IsNullOrEmpty(live.ParsingPath))
            {
                if (string.Equals(live.ParsingPath, actualRestoredPath, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            if (!string.IsNullOrEmpty(item.OriginalDesktopPath) && !string.IsNullOrEmpty(live.ParsingPath))
            {
                if (string.Equals(live.ParsingPath, item.OriginalDesktopPath, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            string targetFile = !string.IsNullOrEmpty(actualRestoredPath)
                ? Path.GetFileName(actualRestoredPath)
                : (!string.IsNullOrEmpty(item.Path) ? Path.GetFileName(item.Path) : "");
            string origFile = !string.IsNullOrEmpty(item.OriginalDesktopPath) ? Path.GetFileName(item.OriginalDesktopPath) : "";
            if (!string.IsNullOrEmpty(live.FileName))
            {
                if ((!string.IsNullOrEmpty(targetFile) && string.Equals(live.FileName, targetFile, StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrEmpty(origFile) && string.Equals(live.FileName, origFile, StringComparison.OrdinalIgnoreCase)))
                {
                    return true;
                }
            }
            if (!string.IsNullOrEmpty(live.DisplayName))
            {
                if (!string.IsNullOrEmpty(item.Name) &&
                    (string.Equals(live.DisplayName, item.Name, StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(live.DisplayName, item.Name + ".exe", StringComparison.OrdinalIgnoreCase)))
                {
                    return true;
                }
                if (!string.IsNullOrEmpty(targetFile))
                {
                    string noExt = Path.GetFileNameWithoutExtension(targetFile);
                    if (string.Equals(live.DisplayName, noExt, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(live.DisplayName, targetFile, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
                if (!string.IsNullOrEmpty(origFile))
                {
                    string noExt = Path.GetFileNameWithoutExtension(origFile);
                    if (string.Equals(live.DisplayName, noExt, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary>
        /// Captures the full live desktop icon layout and merges into desktop_layout.json.
        /// When forcePinAll is false (automatic startup capture), existing pinned coordinates
        /// are NEVER overwritten by synthetic fallback slots or unchanged positions.
        /// </summary>
        public static DesktopLayoutSnapshot CaptureAndMergeSnapshot(bool forcePinAll, out int liveCount)
        {
            DesktopLayoutSnapshot snap = LoadSnapshot();
            int cellW, cellH;
            bool usedCom;
            List<LiveDesktopIcon> live = CaptureLiveIconsAny(out cellW, out cellH, out usedCom);
            liveCount = live.Count;
            if (live.Count == 0) return snap;

            snap.CellW = cellW;
            snap.CellH = cellH;
            snap.ScreenWidth = Forms.Screen.PrimaryScreen.WorkingArea.Width;
            snap.ScreenHeight = Forms.Screen.PrimaryScreen.WorkingArea.Height;
            snap.CapturedAtUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

            for (int i = 0; i < live.Count; i++)
            {
                LiveDesktopIcon ic = live[i];
                DesktopIconRecord rec = FindRecordForLive(snap, ic);
                if (rec == null)
                {
                    rec = new DesktopIconRecord();
                    rec.ParsingPath = ic.ParsingPath;
                    rec.FileName = ic.FileName;
                    rec.DisplayName = ic.DisplayName;
                    rec.X = ic.X;
                    rec.Y = ic.Y;
                    rec.IsPinnedOriginal = true;
                    rec.WasSyntheticFallback = false;
                    snap.Entries.Add(rec);
                }
                else
                {
                    // Refresh richer path metadata if COM provided it
                    if (!string.IsNullOrEmpty(ic.ParsingPath)) rec.ParsingPath = ic.ParsingPath;
                    if (!string.IsNullOrEmpty(ic.FileName)) rec.FileName = ic.FileName;
                    if (!string.IsNullOrEmpty(ic.DisplayName)) rec.DisplayName = ic.DisplayName;

                    if (forcePinAll)
                    {
                        rec.X = ic.X;
                        rec.Y = ic.Y;
                        rec.IsPinnedOriginal = true;
                        rec.WasSyntheticFallback = false;
                    }
                    else if (rec.WasSyntheticFallback)
                    {
                        // Only promote synthetic fallback to pinned if user moved it intentionally (>18px)
                        if (Math.Abs(ic.X - rec.LastSyntheticX) > 18 || Math.Abs(ic.Y - rec.LastSyntheticY) > 18)
                        {
                            rec.X = ic.X;
                            rec.Y = ic.Y;
                            rec.IsPinnedOriginal = true;
                            rec.WasSyntheticFallback = false;
                        }
                    }
                    else if (!rec.IsPinnedOriginal)
                    {
                        rec.X = ic.X;
                        rec.Y = ic.Y;
                        rec.IsPinnedOriginal = true;
                    }
                    else
                    {
                        // User intentionally rearranged desktop while GlassDesk was closed: update if moved cleanly
                        // (Wait: only if coordinate is inside visible work area so off-screen glitches never overwrite!)
                        if (ic.X >= -16 && ic.Y >= -16 &&
                            ic.X <= snap.ScreenWidth * 2 && ic.Y <= snap.ScreenHeight * 2)
                        {
                            // Preserve exact original coordinate unless moved to a distinctly different cell
                            if (Math.Abs(ic.X - rec.X) > 20 || Math.Abs(ic.Y - rec.Y) > 20)
                            {
                                rec.X = ic.X;
                                rec.Y = ic.Y;
                            }
                        }
                    }
                }
            }

            AssignColumnMajorOrder(snap.Entries, cellW);
            SaveSnapshot(snap);
            return snap;
        }

        public static void SyncDockItemsFromSnapshot(GlassDeskConfig cfg, DesktopLayoutSnapshot snap)
        {
            if (cfg == null || cfg.Docks == null || snap == null) return;
            for (int d = 0; d < cfg.Docks.Count; d++)
            {
                List<DockItemConfig> items = cfg.Docks[d].Items;
                if (items == null) continue;
                for (int i = 0; i < items.Count; i++)
                {
                    DockItemConfig it = items[i];
                    DesktopIconRecord rec = FindRecordForDockItem(snap, it);
                    if (rec != null && rec.IsPinnedOriginal)
                    {
                        it.OrigDesktopX = rec.X;
                        it.OrigDesktopY = rec.Y;
                        it.HasOrigPos = true;
                        if (string.IsNullOrEmpty(it.OriginalDesktopPath) &&
                            !string.IsNullOrEmpty(rec.ParsingPath) &&
                            rec.ParsingPath.IndexOf('\\') >= 0)
                        {
                            it.OriginalDesktopPath = rec.ParsingPath;
                        }
                    }
                }
            }
        }

        #endregion

        #region Clean File Restoration & Blank White-Icon Cache Fix

        public static bool IsShortcutExtension(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string ext = Path.GetExtension(path);
            return string.Equals(ext, ".lnk", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(ext, ".url", StringComparison.OrdinalIgnoreCase);
        }

        public static bool FilesAreByteIdentical(string pathA, string pathB)
        {
            if (string.IsNullOrEmpty(pathA) || string.IsNullOrEmpty(pathB)) return false;
            if (!File.Exists(pathA) || !File.Exists(pathB)) return false;
            try
            {
                FileInfo fa = new FileInfo(pathA);
                FileInfo fb = new FileInfo(pathB);
                if (fa.Length != fb.Length) return false;
                if (fa.Length == 0) return true;
                byte[] bufA = new byte[16384];
                byte[] bufB = new byte[16384];
                using (FileStream sa = new FileStream(pathA, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (FileStream sb = new FileStream(pathB, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    int ra;
                    while ((ra = sa.Read(bufA, 0, bufA.Length)) > 0)
                    {
                        int rb = sb.Read(bufB, 0, ra);
                        if (rb != ra) return false;
                        for (int i = 0; i < ra; i++)
                        {
                            if (bufA[i] != bufB[i]) return false;
                        }
                    }
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static string GetUniqueRestorePath(string dir, string fileName)
        {
            string stem = Path.GetFileNameWithoutExtension(fileName);
            string ext = Path.GetExtension(fileName);
            string basePath = Path.Combine(dir, fileName);
            if (!File.Exists(basePath) && !Directory.Exists(basePath)) return basePath;

            for (int n = 1; n <= 999; n++)
            {
                string cand = Path.Combine(dir, string.Format("{0} ({1} {2}){3}", stem, L.T("restore_suffix"), n, ext));
                if (!File.Exists(cand) && !Directory.Exists(cand)) return cand;
            }
            return Path.Combine(dir, string.Format("{0}_{1}{2}", stem, Guid.NewGuid().ToString("N").Substring(0, 6), ext));
        }

        private static string FindExistingIdenticalRestoredCopy(string srcPath, string destDir, string desiredName)
        {
            string preferred = Path.Combine(destDir, desiredName);
            if (File.Exists(preferred))
            {
                try
                {
                    if (string.Equals(Path.GetFullPath(srcPath), Path.GetFullPath(preferred), StringComparison.OrdinalIgnoreCase))
                        return preferred;
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }
                if (FilesAreByteIdentical(srcPath, preferred)) return preferred;
            }

            // Scan existing restored suffixes across localized variants ("还原" / "還原" / "Restored")
            // so repeated restores NEVER create extra "(还原 2)", "(还原 3)" duplicate files!
            string stem = Path.GetFileNameWithoutExtension(desiredName);
            string ext = Path.GetExtension(desiredName);
            string[] suffixes = new string[] { L.T("restore_suffix"), "还原", "還原", "Restored" };
            HashSet<string> checkedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int s = 0; s < suffixes.Length; s++)
            {
                string suf = suffixes[s];
                if (string.IsNullOrEmpty(suf)) continue;
                int misses = 0;
                for (int n = 1; n <= 999; n++)
                {
                    string cand = Path.Combine(destDir, string.Format("{0} ({1} {2}){3}", stem, suf, n, ext));
                    if (!checkedPaths.Add(cand)) continue;
                    if (File.Exists(cand))
                    {
                        misses = 0;
                        if (FilesAreByteIdentical(srcPath, cand)) return cand;
                    }
                    else
                    {
                        misses++;
                        if (misses >= 6) break;
                    }
                }
            }
            return null;
        }

        // Optional test/sandbox desktop path overrides (null in production)
        public static string UserDesktopOverride { get; set; }
        public static string PublicDesktopOverride { get; set; }

        private static string GetLiveUserDesktop()
        {
            if (UserDesktopOverride != null) return UserDesktopOverride;
            return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        }

        private static string GetLivePublicDesktop()
        {
            if (PublicDesktopOverride != null) return PublicDesktopOverride;
            return Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
        }

        private static bool IsActiveDesktopDirectory(string dir, string userDesktop, string publicDesktop)
        {
            if (string.IsNullOrWhiteSpace(dir)) return false;
            try
            {
                string norm = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (!string.IsNullOrWhiteSpace(userDesktop))
                {
                    string uNorm = Path.GetFullPath(userDesktop).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    if (string.Equals(norm, uNorm, StringComparison.OrdinalIgnoreCase)) return true;
                }
                if (!string.IsNullOrWhiteSpace(publicDesktop))
                {
                    string pNorm = Path.GetFullPath(publicDesktop).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    if (string.Equals(norm, pNorm, StringComparison.OrdinalIgnoreCase)) return true;
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }
            return false;
        }

        public static bool RestoreShortcutFileCleanly(DockItemConfig item, out string actualTargetPath)
        {
            string err;
            return RestoreShortcutFileCleanly(item, out actualTargetPath, out err);
        }

        public static bool RestoreShortcutFileCleanly(DockItemConfig item, out string actualTargetPath, out string errorReason)
        {
            actualTargetPath = null;
            errorReason = "";
            if (item == null)
            {
                errorReason = "Missing shortcut record";
                return false;
            }
            if (string.IsNullOrEmpty(item.Path))
            {
                errorReason = "Missing shortcut record path";
                item.RestoreStatus = "failed";
                item.LastRestoreError = errorReason;
                item.CreatedOnLastRestore = false;
                return false;
            }

            // Safety guard: ONLY restore genuine shortcut files (.lnk / .url). Never overwrite ordinary user documents!
            if (!IsShortcutExtension(item.Path))
            {
                errorReason = "Skipped non-shortcut file: " + Path.GetFileName(item.Path);
                item.RestoreStatus = "skipped";
                item.LastRestoreError = errorReason;
                item.CreatedOnLastRestore = false;
                return false;
            }

            string userDesktop = GetLiveUserDesktop();
            string publicDesktop = GetLivePublicDesktop();
            if (string.IsNullOrWhiteSpace(userDesktop) || !Directory.Exists(userDesktop))
            {
                errorReason = "Desktop directory is unavailable or offline";
                item.RestoreStatus = "failed";
                item.LastRestoreError = errorReason;
                item.CreatedOnLastRestore = false;
                return false;
            }

            if (!File.Exists(item.Path))
            {
                // If the user already moved/restored the shortcut manually to the desktop, mark as kept rather than failed!
                string existingCandidate = !string.IsNullOrEmpty(item.OriginalDesktopPath) ? item.OriginalDesktopPath : item.SourceFullPath;
                if (!string.IsNullOrEmpty(existingCandidate) && File.Exists(existingCandidate))
                {
                    item.RemovedFromDesktop = false;
                    item.RestoreStatus = "kept";
                    item.LastRestoreError = "";
                    item.LastRestoredPath = existingCandidate;
                    item.CreatedOnLastRestore = false;
                    actualTargetPath = existingCandidate;
                    return true;
                }
                errorReason = "Managed copy not found: " + item.Path;
                item.RestoreStatus = "failed";
                item.LastRestoreError = errorReason;
                item.CreatedOnLastRestore = false;
                return false;
            }

            try
            {
                string targetPath = !string.IsNullOrEmpty(item.OriginalDesktopPath) ? item.OriginalDesktopPath : item.SourceFullPath;
                string parentDir = "";
                string desiredName = "";
                try
                {
                    if (!string.IsNullOrEmpty(targetPath) && IsShortcutExtension(targetPath))
                    {
                        parentDir = Path.GetDirectoryName(targetPath);
                        desiredName = Path.GetFileName(targetPath);
                    }
                }
                catch
                {
                    parentDir = "";
                    desiredName = "";
                }

                if (string.IsNullOrEmpty(desiredName) || !IsShortcutExtension(desiredName))
                {
                    desiredName = Path.GetFileName(item.Path);
                }

                // Group A7: Only restore into an active desktop directory (prevents invisible restores when OneDrive/Desktop moved)
                if (string.IsNullOrEmpty(parentDir) || !Directory.Exists(parentDir) || !IsActiveDesktopDirectory(parentDir, userDesktop, publicDesktop))
                {
                    parentDir = userDesktop;
                }

                // Note: Saved OrigDesktopX/Y are NOT mutated before restore succeeds;
                // DesktopIconPositioner clamps into live monitor bounds at icon-placement time using ComputeClampedDesktopPosition.

                string writtenPath;
                bool createdNewFile;
                try
                {
                    writtenPath = CopyShortcutNoOverwrite(item.Path, parentDir, desiredName, out createdNewFile);
                }
                catch (UnauthorizedAccessException)
                {
                    // Public Desktop or protected directory requires admin; restore safely to User Desktop without overwriting
                    writtenPath = CopyShortcutNoOverwrite(item.Path, userDesktop, desiredName, out createdNewFile);
                }

                if (string.IsNullOrEmpty(writtenPath))
                {
                    errorReason = "Could not allocate unique destination filename";
                    item.RestoreStatus = "failed";
                    item.LastRestoreError = errorReason;
                    item.CreatedOnLastRestore = false;
                    return false;
                }

                item.RemovedFromDesktop = false;
                item.CreatedOnLastRestore = createdNewFile;
                item.RestoreStatus = createdNewFile ? "restored" : "kept";
                item.LastRestoreError = "";
                item.LastRestoredPath = writtenPath;
                actualTargetPath = writtenPath;
                return true;
            }
            catch (Exception ex)
            {
                errorReason = ex.Message;
                item.RestoreStatus = "failed";
                item.LastRestoreError = errorReason;
                item.CreatedOnLastRestore = false;
                return false;
            }
        }

        public static void ComputeClampedDesktopPosition(int origX, int origY, out int clampedX, out int clampedY)
        {
            clampedX = origX;
            clampedY = origY;
            try
            {
                System.Drawing.Point pt = new System.Drawing.Point(origX, origY);
                Forms.Screen[] all = Forms.Screen.AllScreens;
                for (int i = 0; i < all.Length; i++)
                {
                    System.Drawing.Rectangle wa = all[i].WorkingArea;
                    if (pt.X >= wa.Left - 16 && pt.X <= wa.Right - 24 && pt.Y >= wa.Top - 16 && pt.Y <= wa.Bottom - 24)
                    {
                        return; // already inside a live connected monitor!
                    }
                }
                System.Drawing.Rectangle pri = Forms.Screen.PrimaryScreen.WorkingArea;
                clampedX = Math.Max(pri.Left + 24, Math.Min(pri.Right - 96, pt.X));
                clampedY = Math.Max(pri.Top + 24, Math.Min(pri.Bottom - 110, pt.Y));
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }
        }

        public static void ClampPositionToVisibleDesktop(DockItemConfig item)
        {
            if (item == null || !item.HasOrigPos) return;
            int cx, cy;
            ComputeClampedDesktopPosition(item.OrigDesktopX, item.OrigDesktopY, out cx, out cy);
            item.OrigDesktopX = cx;
            item.OrigDesktopY = cy;
        }

        private static string CopyShortcutNoOverwrite(string srcPath, string destDir, string desiredName, out bool createdNewFile)
        {
            createdNewFile = false;
            // Idempotent check: reuse exact preferred path OR an existing byte-identical "(还原 N)" / "(Restored N)" copy!
            string existingIdentical = FindExistingIdenticalRestoredCopy(srcPath, destDir, desiredName);
            if (!string.IsNullOrEmpty(existingIdentical))
            {
                return existingIdentical;
            }

            // Copy raw bytes faithfully (preserves AppUserModelID, IconLocation, HasExpIcon, MSI/Darwin blocks, Unicode strings)
            byte[] raw = File.ReadAllBytes(srcPath);

            // Strictly use FileMode.CreateNew so an existing different/newer desktop file can NEVER be overwritten!
            for (int attempt = 0; attempt < 32; attempt++)
            {
                string dstPath = GetUniqueRestorePath(destDir, desiredName);
                bool fileCreatedThisAttempt = false;
                try
                {
                    using (FileStream fs = new FileStream(dstPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        fileCreatedThisAttempt = true;
                        fs.Write(raw, 0, raw.Length);
                        fs.Flush(true);
                    }

                    // Strip any ReadOnly/Hidden/System/Offline flags that break Explorer thumbnail extraction
                    try { File.SetAttributes(dstPath, FileAttributes.Normal); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }

                    // Strip Zone.Identifier ADS if present so SmartScreen never blocks icon extraction
                    try { DeleteFileW(dstPath + ":Zone.Identifier"); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }

                    // Fresh LastWriteTimeUtc breaks Windows 11 IconCache tombstoning on recreated same-path .lnk/.url files!
                    try { File.SetLastWriteTimeUtc(dstPath, DateTime.UtcNow); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }

                    createdNewFile = true;
                    return dstPath;
                }
                catch (IOException)
                {
                    if (fileCreatedThisAttempt)
                    {
                        // Write failed mid-stream (e.g. disk full): delete partial file and abort instead of retrying as name collision!
                        try { if (File.Exists(dstPath)) File.Delete(dstPath); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }
                        throw;
                    }
                    if (!File.Exists(dstPath)) throw;
                    // Raced with concurrent file creation at dstPath; pick next unique suffix
                }
            }
            return null;
        }

        private static void NotifyPath(int eventId, uint flags, string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            IntPtr p = Marshal.StringToHGlobalUni(path);
            try { SHChangeNotify(eventId, flags, p, IntPtr.Zero); }
            finally { Marshal.FreeHGlobal(p); }
        }

        private static void NotifyFilesCreated(List<string> restoredPaths)
        {
            try
            {
                HashSet<string> dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (restoredPaths != null)
                {
                    for (int i = 0; i < restoredPaths.Count; i++)
                    {
                        string p = restoredPaths[i];
                        if (string.IsNullOrEmpty(p)) continue;
                        NotifyPath(SHCNE_CREATE, SHCNF_PATHW | SHCNF_FLUSHNOWAIT, p);
                        NotifyPath(SHCNE_UPDATEITEM, SHCNF_PATHW | SHCNF_FLUSHNOWAIT, p);
                        string d = Path.GetDirectoryName(p);
                        if (!string.IsNullOrEmpty(d)) dirs.Add(d);
                    }
                }
                dirs.Add(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
                foreach (string dir in dirs)
                {
                    if (Directory.Exists(dir))
                    {
                        NotifyPath(SHCNE_UPDATEDIR, SHCNF_PATHW | SHCNF_FLUSH, dir);
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }
        }

        /// <summary>
        /// Forces Windows 10/11 Explorer to extract & display real icons for all restored shortcuts
        /// (eliminates blank white paper icons that survive F5) WITHOUT restarting explorer.exe.
        /// </summary>
        public static void RefreshRestoredShortcutIcons(List<string> restoredPaths)
        {
            try
            {
                // 1. Pre-warm Windows Shell icon extraction for each restored .lnk/.url (large + small)
                if (restoredPaths != null)
                {
                    for (int i = 0; i < restoredPaths.Count; i++)
                    {
                        string p = restoredPaths[i];
                        if (string.IsNullOrEmpty(p) || !File.Exists(p)) continue;

                        SHFILEINFOW sfiLarge = new SHFILEINFOW();
                        SHGetFileInfoW(p, 0, ref sfiLarge, (uint)Marshal.SizeOf(typeof(SHFILEINFOW)), SHGFI_ICON | SHGFI_LARGEICON | SHGFI_SYSICONINDEX);
                        if (sfiLarge.hIcon != IntPtr.Zero) NativeMethods.DestroyIcon(sfiLarge.hIcon);

                        SHFILEINFOW sfiSmall = new SHFILEINFOW();
                        SHGetFileInfoW(p, 0, ref sfiSmall, (uint)Marshal.SizeOf(typeof(SHFILEINFOW)), SHGFI_ICON | SHGFI_SMALLICON | SHGFI_SYSICONINDEX);
                        if (sfiSmall.hIcon != IntPtr.Zero) NativeMethods.DestroyIcon(sfiSmall.hIcon);

                        NotifyPath(SHCNE_UPDATEITEM, SHCNF_PATHW | SHCNF_FLUSHNOWAIT, p);
                    }
                }

                // 2. Broadcast SHCNE_ASSOCCHANGED so Explorer drops any stale blank white-page icon slot
                SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST | SHCNF_FLUSH, IntPtr.Zero, IntPtr.Zero);

                // 3. Trigger Windows built-in silent desktop icon cache refresh (ie4uinit.exe -show)
                try
                {
                    string sys32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
                    string ie4 = Path.Combine(sys32, "ie4uinit.exe");
                    if (File.Exists(ie4))
                    {
                        ProcessStartInfo psi = new ProcessStartInfo();
                        psi.FileName = ie4;
                        psi.Arguments = "-show";
                        psi.CreateNoWindow = true;
                        psi.UseShellExecute = false;
                        psi.WindowStyle = ProcessWindowStyle.Hidden;
                        Process proc = Process.Start(psi);
                        if (proc != null) proc.WaitForExit(1500);
                    }
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }

                // 4. Ask desktop SysListView32 to redraw every item image immediately
                IntPtr lv = GetDesktopListViewHandle();
                if (lv != IntPtr.Zero)
                {
                    int cnt = SendMessage(lv, LVM_GETITEMCOUNT, IntPtr.Zero, IntPtr.Zero).ToInt32();
                    if (cnt > 0)
                    {
                        SendMessage(lv, LVM_REDRAWITEMS, IntPtr.Zero, new IntPtr(cnt - 1));
                    }
                    InvalidateRect(lv, IntPtr.Zero, true);
                    UpdateWindow(lv);
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }
        }

        #endregion

        #region Strict Atomic Desktop Layout Restoration

        public static void RestoreDesktopLayoutStrict(List<DockItemConfig> restoredItems, List<string> actualRestoredPaths)
        {
            if (restoredItems == null || restoredItems.Count == 0) return;

            DesktopLayoutSnapshot snap = LoadSnapshot();
            NotifyFilesCreated(actualRestoredPaths);

            // Try official Windows Shell IFolderView2 COM API first (exact parsing path + atomic batch + Win11 IconLayouts aware!)
            bool comOk = TryRestoreViaCom(snap, restoredItems, actualRestoredPaths);
            if (!comOk)
            {
                // Fallback to SysListView32 direct placement (NO off-screen screenW+500 eviction!)
                RestoreViaListViewFallback(snap, restoredItems, actualRestoredPaths);
            }

            SaveSnapshot(snap);
        }

        private static bool TryRestoreViaCom(DesktopLayoutSnapshot snap, List<DockItemConfig> restoredItems, List<string> actualRestoredPaths)
        {
            using (ComDesktopView view = TryAcquireDesktopView())
            {
                if (view == null || view.FolderView == null) return false;

                int cellW = snap.CellW, cellH = snap.CellH;
                List<LiveDesktopIcon> live = null;
                int lastFound = -1;
                int stableTicks = 0;

                // Poll Explorer cleanly until all restored files are registered in Desktop ShellView
                for (int attempt = 0; attempt < 30; attempt++)
                {
                    Thread.Sleep(attempt == 0 ? 200 : 120);
                    FreeLiveIcons(live);
                    live = EnumerateComIcons(view, out cellW, out cellH);

                    int found = CountFoundRestored(live, restoredItems, actualRestoredPaths);
                    if (found >= restoredItems.Count)
                    {
                        Thread.Sleep(180);
                        FreeLiveIcons(live);
                        live = EnumerateComIcons(view, out cellW, out cellH);
                        break;
                    }
                    if (found == lastFound && found > 0)
                    {
                        stableTicks++;
                        if (stableTicks >= 7) break;
                    }
                    else
                    {
                        lastFound = found;
                        stableTicks = 0;
                    }
                }

                if (live == null || live.Count == 0)
                {
                    FreeLiveIcons(live);
                    return false;
                }

                // Disable Windows "Auto Arrange Icons" if enabled so exact coordinates lock strictly (per user preference)
                bool hadSnapToGrid = false;
                if (view.FolderView2 != null)
                {
                    uint curFlags;
                    if (view.FolderView2.GetCurrentFolderFlags(out curFlags) == 0)
                    {
                        hadSnapToGrid = (curFlags & FWF_SNAPTOGRID) != 0;
                        if ((curFlags & FWF_AUTOARRANGE) != 0)
                        {
                            view.FolderView2.SetCurrentFolderFlags(FWF_AUTOARRANGE, 0);
                        }
                        if (hadSnapToGrid)
                        {
                            view.FolderView2.SetCurrentFolderFlags(FWF_SNAPTOGRID, 0);
                        }
                    }
                }

                try
                {
                    // Pass 1: Atomic single-call positioning of ALL desktop icons (zero off-screen eviction, zero collision bounce!)
                    ApplyComBatchPositions(view, snap, live, restoredItems, actualRestoredPaths, cellW, cellH, true);

                    // Flush Shell icon cache so zero blank white icons remain (even without pressing F5!)
                    Thread.Sleep(120);
                    RefreshRestoredShortcutIcons(actualRestoredPaths);

                    // Pass 2: Verify & re-assert if SHCNE_ASSOCCHANGED / ie4uinit nudged any icon by >4px
                    Thread.Sleep(260);
                    FreeLiveIcons(live);
                    live = EnumerateComIcons(view, out cellW, out cellH);
                    if (live.Count > 0 && HasAnyDrift(snap, live, restoredItems, actualRestoredPaths, 4))
                    {
                        ApplyComBatchPositions(view, snap, live, restoredItems, actualRestoredPaths, cellW, cellH, false);
                    }

                    // Restore Snap-to-Grid cleanly if it was originally enabled
                    if (hadSnapToGrid && view.FolderView2 != null)
                    {
                        view.FolderView2.SetCurrentFolderFlags(FWF_SNAPTOGRID, FWF_SNAPTOGRID);
                        Thread.Sleep(140);
                        FreeLiveIcons(live);
                        live = EnumerateComIcons(view, out cellW, out cellH);
                        // If re-enabling snap-to-grid caused a major slot jump (e.g. off-grid saved coords), restore exact coordinates
                        if (live.Count > 0 && HasAnyDrift(snap, live, restoredItems, actualRestoredPaths, Math.Max(22, cellW / 2)))
                        {
                            view.FolderView2.SetCurrentFolderFlags(FWF_SNAPTOGRID, 0);
                            ApplyComBatchPositions(view, snap, live, restoredItems, actualRestoredPaths, cellW, cellH, false);
                        }
                    }

                    IntPtr lv = GetDesktopListViewHandle();
                    if (lv != IntPtr.Zero)
                    {
                        int cnt = SendMessage(lv, LVM_GETITEMCOUNT, IntPtr.Zero, IntPtr.Zero).ToInt32();
                        if (cnt > 0) SendMessage(lv, LVM_REDRAWITEMS, IntPtr.Zero, new IntPtr(cnt - 1));
                        InvalidateRect(lv, IntPtr.Zero, true);
                        UpdateWindow(lv);
                    }
                    return true;
                }
                finally
                {
                    FreeLiveIcons(live);
                }
            }
        }

        private static void ApplyComBatchPositions(
            ComDesktopView view,
            DesktopLayoutSnapshot snap,
            List<LiveDesktopIcon> live,
            List<DockItemConfig> restoredItems,
            List<string> actualRestoredPaths,
            int cellW,
            int cellH,
            bool recordSynthetic)
        {
            List<POINT> targets = ComputeAllTargetPositions(snap, live, restoredItems, actualRestoredPaths, cellW, cellH, recordSynthetic);
            int n = live.Count;
            if (n <= 0 || targets.Count != n) return;

            IntPtr[] pidls = new IntPtr[n];
            POINT[] pts = new POINT[n];
            for (int i = 0; i < n; i++)
            {
                pidls[i] = live[i].Pidl;
                pts[i] = targets[i];
            }

            // SVSI_POSITIONITEM moves every desktop icon in ONE atomic ShellView transaction!
            view.FolderView.SelectAndPositionItems((uint)n, pidls, pts, SVSI_POSITIONITEM | SVSI_DESELECT);
        }

        private static void RestoreViaListViewFallback(DesktopLayoutSnapshot snap, List<DockItemConfig> restoredItems, List<string> actualRestoredPaths)
        {
            IntPtr lv = GetDesktopListViewHandle();
            if (lv == IntPtr.Zero)
            {
                RefreshRestoredShortcutIcons(actualRestoredPaths);
                return;
            }

            int cellW = snap.CellW, cellH = snap.CellH;
            List<LiveDesktopIcon> live = null;
            int lastFound = -1;
            int stableTicks = 0;

            for (int attempt = 0; attempt < 26; attempt++)
            {
                Thread.Sleep(attempt == 0 ? 220 : 120);
                live = EnumerateListViewIcons(lv, out cellW, out cellH);
                int found = CountFoundRestored(live, restoredItems, actualRestoredPaths);
                if (found >= restoredItems.Count)
                {
                    Thread.Sleep(180);
                    live = EnumerateListViewIcons(lv, out cellW, out cellH);
                    break;
                }
                if (found == lastFound && found > 0)
                {
                    stableTicks++;
                    if (stableTicks >= 6) break;
                }
                else
                {
                    lastFound = found;
                    stableTicks = 0;
                }
            }

            if (live == null || live.Count == 0)
            {
                RefreshRestoredShortcutIcons(actualRestoredPaths);
                return;
            }

            // Disable LVS_AUTOARRANGE if enabled
            int style = NativeMethods.GetWindowLong(lv, GWL_STYLE);
            if ((style & LVS_AUTOARRANGE) != 0)
            {
                NativeMethods.SetWindowLong(lv, GWL_STYLE, style & ~LVS_AUTOARRANGE);
            }

            int origEx = SendMessage(lv, LVM_GETEXTENDEDLISTVIEWSTYLE, IntPtr.Zero, IntPtr.Zero).ToInt32();
            bool hadSnap = (origEx & LVS_EX_SNAPTOGRID) != 0;
            if (hadSnap)
            {
                SendMessage(lv, LVM_SETEXTENDEDLISTVIEWSTYLE, new IntPtr(LVS_EX_SNAPTOGRID), IntPtr.Zero);
            }

            try
            {
                // Direct placement with snap-to-grid disabled (NO off-screen screenW+500 eviction!)
                WriteListViewBatchPositions(lv, snap, live, restoredItems, actualRestoredPaths, cellW, cellH, true);

                Thread.Sleep(120);
                RefreshRestoredShortcutIcons(actualRestoredPaths);

                Thread.Sleep(260);
                live = EnumerateListViewIcons(lv, out cellW, out cellH);
                if (live.Count > 0 && HasAnyDrift(snap, live, restoredItems, actualRestoredPaths, 4))
                {
                    WriteListViewBatchPositions(lv, snap, live, restoredItems, actualRestoredPaths, cellW, cellH, false);
                }

                if (hadSnap)
                {
                    SendMessage(lv, LVM_SETEXTENDEDLISTVIEWSTYLE, new IntPtr(LVS_EX_SNAPTOGRID), new IntPtr(LVS_EX_SNAPTOGRID));
                    Thread.Sleep(140);
                    live = EnumerateListViewIcons(lv, out cellW, out cellH);
                    if (live.Count > 0 && HasAnyDrift(snap, live, restoredItems, actualRestoredPaths, Math.Max(22, cellW / 2)))
                    {
                        SendMessage(lv, LVM_SETEXTENDEDLISTVIEWSTYLE, new IntPtr(LVS_EX_SNAPTOGRID), IntPtr.Zero);
                        WriteListViewBatchPositions(lv, snap, live, restoredItems, actualRestoredPaths, cellW, cellH, false);
                    }
                }

                SendMessage(lv, LVM_REDRAWITEMS, IntPtr.Zero, new IntPtr(Math.Max(0, live.Count - 1)));
                InvalidateRect(lv, IntPtr.Zero, true);
                UpdateWindow(lv);
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }
        }

        private static void WriteListViewBatchPositions(
            IntPtr lv,
            DesktopLayoutSnapshot snap,
            List<LiveDesktopIcon> live,
            List<DockItemConfig> restoredItems,
            List<string> actualRestoredPaths,
            int cellW,
            int cellH,
            bool recordSynthetic)
        {
            List<POINT> targets = ComputeAllTargetPositions(snap, live, restoredItems, actualRestoredPaths, cellW, cellH, recordSynthetic);
            if (targets.Count != live.Count) return;

            uint pid;
            GetWindowThreadProcessId(lv, out pid);
            IntPtr hProc = OpenProcess(PROCESS_VM_OPERATION | PROCESS_VM_WRITE, false, pid);
            if (hProc == IntPtr.Zero) return;

            IntPtr remotePt = IntPtr.Zero;
            try
            {
                remotePt = VirtualAllocEx(hProc, IntPtr.Zero, new IntPtr(16), MEM_COMMIT, PAGE_READWRITE);
                if (remotePt == IntPtr.Zero) return;
                byte[] buf = new byte[8];
                for (int i = 0; i < live.Count; i++)
                {
                    Array.Copy(BitConverter.GetBytes(targets[i].X), 0, buf, 0, 4);
                    Array.Copy(BitConverter.GetBytes(targets[i].Y), 0, buf, 4, 4);
                    IntPtr wr;
                    WriteProcessMemory(hProc, remotePt, buf, new IntPtr(8), out wr);
                    SendMessage(lv, LVM_SETITEMPOSITION32, new IntPtr(live[i].ListViewIndex), remotePt);
                }
            }
            finally
            {
                if (remotePt != IntPtr.Zero) VirtualFreeEx(hProc, remotePt, IntPtr.Zero, MEM_RELEASE);
                CloseHandle(hProc);
            }
        }

        private static int CountFoundRestored(List<LiveDesktopIcon> live, List<DockItemConfig> restoredItems, List<string> actualRestoredPaths)
        {
            if (live == null || restoredItems == null) return 0;
            int found = 0;
            for (int r = 0; r < restoredItems.Count; r++)
            {
                string ap = (actualRestoredPaths != null && r < actualRestoredPaths.Count) ? actualRestoredPaths[r] : null;
                for (int i = 0; i < live.Count; i++)
                {
                    if (MatchesLiveToDockItem(live[i], restoredItems[r], ap))
                    {
                        found++;
                        break;
                    }
                }
            }
            return found;
        }

        private static bool ResolveExactSavedCoord(
            DesktopLayoutSnapshot snap,
            LiveDesktopIcon live,
            DockItemConfig matchedDockItem,
            out int x,
            out int y,
            out int orderIndex)
        {
            x = 0;
            y = 0;
            orderIndex = int.MaxValue;

            DesktopIconRecord rec = FindRecordForLive(snap, live);
            if (rec == null && matchedDockItem != null)
            {
                rec = FindRecordForDockItem(snap, matchedDockItem);
            }
            if (rec != null && rec.IsPinnedOriginal)
            {
                x = rec.X;
                y = rec.Y;
                orderIndex = rec.OrderIndex;
                return true;
            }
            if (matchedDockItem != null && matchedDockItem.HasOrigPos)
            {
                x = matchedDockItem.OrigDesktopX;
                y = matchedDockItem.OrigDesktopY;
                orderIndex = int.MaxValue - 1;
                return true;
            }
            return false;
        }

        private static bool HasAnyDrift(
            DesktopLayoutSnapshot snap,
            List<LiveDesktopIcon> live,
            List<DockItemConfig> restoredItems,
            List<string> actualRestoredPaths,
            int tolerancePx)
        {
            System.Drawing.Rectangle wa = Forms.Screen.PrimaryScreen.WorkingArea;
            for (int i = 0; i < live.Count; i++)
            {
                DockItemConfig matched = FindMatchedDockItem(live[i], restoredItems, actualRestoredPaths);
                int tx, ty, ord;
                if (ResolveExactSavedCoord(snap, live[i], matched, out tx, out ty, out ord))
                {
                    // Skip off-screen check if monitor shrunk
                    if (tx < wa.Left - 32 || tx > wa.Right - 16 || ty < wa.Top - 32 || ty > wa.Bottom - 16) continue;
                    if (Math.Abs(live[i].X - tx) > tolerancePx || Math.Abs(live[i].Y - ty) > tolerancePx)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private static DockItemConfig FindMatchedDockItem(LiveDesktopIcon live, List<DockItemConfig> restoredItems, List<string> actualRestoredPaths)
        {
            if (restoredItems == null) return null;
            for (int r = 0; r < restoredItems.Count; r++)
            {
                string ap = (actualRestoredPaths != null && r < actualRestoredPaths.Count) ? actualRestoredPaths[r] : null;
                if (MatchesLiveToDockItem(live, restoredItems[r], ap)) return restoredItems[r];
            }
            return null;
        }

        private static List<POINT> ComputeAllTargetPositions(
            DesktopLayoutSnapshot snap,
            List<LiveDesktopIcon> live,
            List<DockItemConfig> restoredItems,
            List<string> actualRestoredPaths,
            int cellW,
            int cellH,
            bool recordSynthetic)
        {
            int n = live.Count;
            POINT[] result = new POINT[n];
            bool[] assigned = new bool[n];
            List<POINT> occupied = new List<POINT>();

            System.Drawing.Rectangle wa = Forms.Screen.PrimaryScreen.WorkingArea;
            System.Drawing.Rectangle virt = Forms.SystemInformation.VirtualScreen;
            int minX = int.MaxValue, minY = int.MaxValue;

            // Step 1: Place every icon that has an authoritative pinned original coordinate FIRST
            List<int> pinnedIndices = new List<int>();
            int[] savedX = new int[n];
            int[] savedY = new int[n];
            int[] savedOrder = new int[n];
            DockItemConfig[] matchedDock = new DockItemConfig[n];

            for (int i = 0; i < n; i++)
            {
                matchedDock[i] = FindMatchedDockItem(live[i], restoredItems, actualRestoredPaths);
                int sx, sy, ord;
                if (ResolveExactSavedCoord(snap, live[i], matchedDock[i], out sx, out sy, out ord))
                {
                    savedX[i] = sx;
                    savedY[i] = sy;
                    savedOrder[i] = ord;
                    pinnedIndices.Add(i);
                    if (sx >= 0 && sx < minX) minX = sx;
                    if (sy >= 0 && sy < minY) minY = sy;
                }
                else if (matchedDock[i] == null)
                {
                    if (live[i].X >= 0 && live[i].X < minX) minX = live[i].X;
                    if (live[i].Y >= 0 && live[i].Y < minY) minY = live[i].Y;
                }
            }

            pinnedIndices.Sort(delegate(int a, int b)
            {
                int cmp = savedOrder[a].CompareTo(savedOrder[b]);
                if (cmp != 0) return cmp;
                int cx = savedX[a].CompareTo(savedX[b]);
                if (cx != 0) return cx;
                return savedY[a].CompareTo(savedY[b]);
            });

            int startX = (minX >= 0 && minX < 180) ? minX : 21;
            int startY = (minY >= 0 && minY < 180) ? minY : 2;
            int rowsPerCol = Math.Max(4, (wa.Height - startY - 12) / Math.Max(40, cellH));
            int maxCols = Math.Max(4, (wa.Width - startX - 12) / Math.Max(40, cellW));

            for (int p = 0; p < pinnedIndices.Count; p++)
            {
                int idx = pinnedIndices[p];
                int tx = savedX[idx];
                int ty = savedY[idx];
                bool inVirtualBounds = (tx >= virt.Left - 24 && tx <= virt.Right - 24 && ty >= virt.Top - 24 && ty <= virt.Bottom - 24);
                POINT target;
                if (inVirtualBounds && !IsSlotOccupied(occupied, tx, ty, cellW, cellH))
                {
                    target = new POINT { X = tx, Y = ty };
                }
                else
                {
                    target = FindNextFreeSlot(occupied, startX, startY, cellW, cellH, rowsPerCol, maxCols);
                }
                result[idx] = target;
                assigned[idx] = true;
                occupied.Add(target);
            }

            // Step 2: Keep pre-existing unpinned desktop icons (e.g. brand-new user folders) right where they are if free
            for (int i = 0; i < n; i++)
            {
                if (assigned[i] || matchedDock[i] != null) continue;
                int cx = live[i].X;
                int cy = live[i].Y;
                POINT target = !IsSlotOccupied(occupied, cx, cy, cellW, cellH)
                    ? new POINT { X = cx, Y = cy }
                    : FindNextFreeSlot(occupied, startX, startY, cellW, cellH, rowsPerCol, maxCols);
                result[i] = target;
                assigned[i] = true;
                occupied.Add(target);
            }

            // Step 3: Place legacy unpinned restored items strictly in conveyor order into clean free slots
            List<int> unpinnedRestored = new List<int>();
            for (int i = 0; i < n; i++)
            {
                if (!assigned[i]) unpinnedRestored.Add(i);
            }
            unpinnedRestored.Sort(delegate(int a, int b)
            {
                int ia = (matchedDock[a] != null) ? restoredItems.IndexOf(matchedDock[a]) : int.MaxValue;
                int ib = (matchedDock[b] != null) ? restoredItems.IndexOf(matchedDock[b]) : int.MaxValue;
                return ia.CompareTo(ib);
            });

            for (int u = 0; u < unpinnedRestored.Count; u++)
            {
                int idx = unpinnedRestored[u];
                POINT target = FindNextFreeSlot(occupied, startX, startY, cellW, cellH, rowsPerCol, maxCols);
                result[idx] = target;
                assigned[idx] = true;
                occupied.Add(target);

                if (recordSynthetic && snap != null)
                {
                    DesktopIconRecord rec = FindRecordForLive(snap, live[idx]);
                    if (rec == null)
                    {
                        rec = new DesktopIconRecord
                        {
                            ParsingPath = live[idx].ParsingPath,
                            FileName = live[idx].FileName,
                            DisplayName = live[idx].DisplayName,
                            X = target.X,
                            Y = target.Y,
                            IsPinnedOriginal = false,
                            WasSyntheticFallback = true,
                            LastSyntheticX = target.X,
                            LastSyntheticY = target.Y
                        };
                        snap.Entries.Add(rec);
                    }
                    else if (!rec.IsPinnedOriginal)
                    {
                        rec.WasSyntheticFallback = true;
                        rec.LastSyntheticX = target.X;
                        rec.LastSyntheticY = target.Y;
                    }
                }
            }

            return new List<POINT>(result);
        }

        private static bool IsSlotOccupied(List<POINT> occupied, int x, int y, int cellW, int cellH)
        {
            int threshX = Math.Max(26, cellW / 2);
            int threshY = Math.Max(26, cellH / 2);
            for (int i = 0; i < occupied.Count; i++)
            {
                if (Math.Abs(occupied[i].X - x) < threshX && Math.Abs(occupied[i].Y - y) < threshY)
                {
                    return true;
                }
            }
            return false;
        }

        private static POINT FindNextFreeSlot(List<POINT> occupied, int startX, int startY, int cellW, int cellH, int rowsPerCol, int maxCols)
        {
            for (int col = 0; col < maxCols; col++)
            {
                for (int row = 0; row < rowsPerCol; row++)
                {
                    int cx = startX + col * cellW;
                    int cy = startY + row * cellH;
                    if (!IsSlotOccupied(occupied, cx, cy, cellW, cellH))
                    {
                        return new POINT { X = cx, Y = cy };
                    }
                }
            }
            return new POINT { X = startX, Y = startY };
        }

        #endregion
    }

    /// <summary>
    /// Zero-CPU single-file kernel watchdog (GlassDesk.exe --watchdog &lt;mainPid&gt;).
    /// Sleeps inside OS kernel WaitAny (no WPF loaded, no polling).
    /// Exits silently on clean shutdown; restores all hidden shortcuts in exact original order
    /// with full icon cache refresh if main GlassDesk.exe is force-killed in Task Manager or crashes.
    /// </summary>
    internal static class DesktopWatchdog
    {
        private const uint SYNCHRONIZE = 0x00100000;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        private sealed class KernelProcessWaitHandle : WaitHandle
        {
            public KernelProcessWaitHandle(IntPtr nativeHandle)
            {
                this.SafeWaitHandle = new SafeWaitHandle(nativeHandle, true);
            }
        }

        private static EventWaitHandle _cleanExitEvent;

        private static string GetEventName(int pid)
        {
            return "Local\\GlassDesk_CleanExit_" + pid.ToString(CultureInfo.InvariantCulture);
        }

        public static void EnsureStarted(bool shouldRun)
        {
            if (!shouldRun)
            {
                SignalCleanExit();
                return;
            }
            if (_cleanExitEvent != null) return;

            try
            {
                int myPid = Process.GetCurrentProcess().Id;
                _cleanExitEvent = new EventWaitHandle(false, EventResetMode.ManualReset, GetEventName(myPid));

                string exePath = Process.GetCurrentProcess().MainModule.FileName;
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = exePath;
                psi.Arguments = "--watchdog " + myPid.ToString(CultureInfo.InvariantCulture);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                Process.Start(psi);
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }
        }

        public static void SignalCleanExit()
        {
            if (_cleanExitEvent != null)
            {
                try { _cleanExitEvent.Set(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }
                try { _cleanExitEvent.Dispose(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }
                _cleanExitEvent = null;
            }
        }

        public static void RunWatchdogLoop(int mainPid)
        {
            if (mainPid <= 0) return;

            IntPtr hProc = OpenProcess(SYNCHRONIZE, false, (uint)mainPid);
            if (hProc == IntPtr.Zero) return;

            EventWaitHandle cleanEvt = null;
            try
            {
                cleanEvt = new EventWaitHandle(false, EventResetMode.ManualReset, GetEventName(mainPid));
                using (KernelProcessWaitHandle procWait = new KernelProcessWaitHandle(hProc))
                {
                    hProc = IntPtr.Zero; // ownership moved to SafeWaitHandle
                    int signaled = WaitHandle.WaitAny(new WaitHandle[] { cleanEvt, procWait });
                    if (signaled == 0)
                    {
                        // Normal graceful exit or seamless auto-update restart -> do nothing!
                        return;
                    }
                }

                // Brief grace beat in case clean exit signal raced process termination
                Thread.Sleep(180);
                if (cleanEvt.WaitOne(0))
                {
                    return;
                }

                // Always restore any native Windows taskbar backup AND taskbar visibility on crash / force-kill!
                try { SystemTaskbarManager.RestoreOriginalTaskbarState(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }
                try { ThemeEngine.RestoreTaskbar(false, true); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }

                // Main process was force-killed (Task Manager) or crashed -> ALWAYS restore any already-collected shortcuts
                // even if the user later turned off "auto-collect new desktop shortcuts"!
                GlassDeskConfig cfg = AppDataStore.Load();
                if (cfg == null) return;

                List<DockItemConfig> restored = new List<DockItemConfig>();
                List<string> restoredPaths = new List<string>();
                if (cfg.Docks != null)
                {
                    for (int d = 0; d < cfg.Docks.Count; d++)
                    {
                        List<DockItemConfig> items = cfg.Docks[d].Items;
                        if (items == null) continue;
                        for (int i = 0; i < items.Count; i++)
                        {
                            DockItemConfig item = items[i];
                            if (item != null && item.RemovedFromDesktop)
                            {
                                string actualPath;
                                if (DesktopLayoutManager.RestoreShortcutFileCleanly(item, out actualPath))
                                {
                                    restored.Add(item);
                                    restoredPaths.Add(actualPath);
                                }
                            }
                        }
                    }
                }

                if (restored.Count > 0)
                {
                    AppDataStore.Save(cfg);
                    DesktopLayoutManager.RestoreDesktopLayoutStrict(restored, restoredPaths);
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }
            finally
            {
                if (cleanEvt != null)
                {
                    try { cleanEvt.Dispose(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }
                }
                if (hProc != IntPtr.Zero)
                {
                    try { CloseHandle(hProc); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }
                }
            }
        }
    }
}
