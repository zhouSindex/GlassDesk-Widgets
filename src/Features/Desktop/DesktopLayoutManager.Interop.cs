using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace GlassDesk
{
    public static partial class DesktopLayoutManager
    {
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
        private static extern SafeFileHandle CreateFileW(string path, uint access, uint share,
            IntPtr security, uint mode, uint flags, IntPtr template);

        // File.Exists cannot distinguish a missing named stream from a read error.
        internal static FileStream OpenZone(string path, bool create)
        {
            SafeFileHandle handle = CreateFileW(path + ":Zone.Identifier", create ? 0x40000000u : 0x80000000u,
                1, IntPtr.Zero, create ? 1u : 3u, 0, IntPtr.Zero);
            if (!handle.IsInvalid) return new FileStream(handle, create ? FileAccess.Write : FileAccess.Read);
            int err = Marshal.GetLastWin32Error();
            handle.Dispose();
            if (!create && err == 2) return null;
            throw new System.ComponentModel.Win32Exception(err);
        }

        private static bool SameZone(string a, string b)
        {
            using (var left = OpenZone(a, false))
            using (var right = OpenZone(b, false))
            {
                if (left == null || right == null) return left == right;
                if (left.Length != right.Length) return false;
                int value;
                while ((value = left.ReadByte()) >= 0)
                    if (value != right.ReadByte()) return false;
                return right.ReadByte() == -1;
            }
        }

        internal static void CopyVerified(string source, string destination)
        {
            // Publish only after comparing both streams. Neither operation overwrites.
            string stage = Path.Combine(Path.GetDirectoryName(destination), Guid.NewGuid().ToString("N") + ".part");
            File.Copy(source, stage, false);
            try
            {
                if (!FilesAreByteIdentical(source, stage)) throw new IOException(L.T("copy_integrity"));
                File.Move(stage, destination);
            }
            finally
            {
                if (File.Exists(stage))
                {
                    File.SetAttributes(stage, FileAttributes.Normal);
                    File.Delete(stage);
                }
            }
        }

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
    }
}
