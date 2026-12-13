using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace GlassDesk
{
    internal static class DesktopIconPositioner
    {
        private const uint PROCESS_VM_OPERATION = 0x0008;
        private const uint PROCESS_VM_READ = 0x0010;
        private const uint PROCESS_VM_WRITE = 0x0020;
        private const uint MEM_COMMIT = 0x1000;
        private const uint MEM_RELEASE = 0x8000;
        private const uint PAGE_READWRITE = 0x04;

        private const int LVM_GETITEMCOUNT = 0x1004;
        private const int LVM_SETITEMPOSITION = 0x100F;
        private const int LVM_GETITEMPOSITION = 0x1010;
        private const int LVM_SETITEMPOSITION32 = 0x1031;
        private const int LVM_GETITEMSPACING = 0x1033;
        private const int LVM_SETEXTENDEDLISTVIEWSTYLE = 0x1036;
        private const int LVM_GETEXTENDEDLISTVIEWSTYLE = 0x1037;
        private const int LVM_GETITEMTEXTW = 0x1073;
        private const int LVIF_TEXT = 0x0001;
        private const int LVS_EX_SNAPTOGRID = 0x00080000;

        [DllImport("user32.dll")]
        private static extern bool InvalidateRect(IntPtr hWnd, IntPtr lpRect, bool bErase);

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

        [DllImport("shell32.dll")]
        private static extern void SHChangeNotify(int wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

        public static void NotifyDesktopRefresh()
        {
            try
            {
                // Notify both user Desktop and Common Desktop using SHCNF_PATHW | SHCNF_FLUSH (0x1005)
                // so Explorer registers restored .lnk/.url files into SysListView32 promptly!
                string[] dirs = new string[]
                {
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)
                };
                for (int i = 0; i < dirs.Length; i++)
                {
                    if (string.IsNullOrEmpty(dirs[i]) || !Directory.Exists(dirs[i])) continue;
                    IntPtr pPath = Marshal.StringToHGlobalUni(dirs[i]);
                    try
                    {
                        SHChangeNotify(0x00001000, 0x1005, pPath, IntPtr.Zero); // SHCNE_UPDATEDIR | SHCNF_PATHW | SHCNF_FLUSH
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(pPath);
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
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

        public static Dictionary<string, System.Drawing.Point> CaptureAllDesktopIconPositions()
        {
            Dictionary<string, System.Drawing.Point> map = new Dictionary<string, System.Drawing.Point>(StringComparer.OrdinalIgnoreCase);
            IntPtr lv = GetDesktopListViewHandle();
            if (lv == IntPtr.Zero) return map;

            int count = SendMessage(lv, LVM_GETITEMCOUNT, IntPtr.Zero, IntPtr.Zero).ToInt32();
            if (count <= 0) return map;

            uint pid;
            GetWindowThreadProcessId(lv, out pid);
            IntPtr hProc = OpenProcess(PROCESS_VM_OPERATION | PROCESS_VM_READ | PROCESS_VM_WRITE, false, pid);
            if (hProc == IntPtr.Zero) return map;

            IntPtr remoteMem = IntPtr.Zero;
            try
            {
                int lviSize = Marshal.SizeOf(typeof(LVITEMW));
                int textBytes = 520;
                int ptSize = Marshal.SizeOf(typeof(POINT));
                int totalBytes = lviSize + textBytes + ptSize + 16;

                remoteMem = VirtualAllocEx(hProc, IntPtr.Zero, new IntPtr(totalBytes), MEM_COMMIT, PAGE_READWRITE);
                if (remoteMem == IntPtr.Zero) return map;

                IntPtr remoteText = new IntPtr(remoteMem.ToInt64() + lviSize);
                IntPtr remotePt = new IntPtr(remoteText.ToInt64() + textBytes);

                byte[] lviBuf = new byte[lviSize];
                byte[] textBuf = new byte[textBytes];
                byte[] ptBuf = new byte[ptSize];

                for (int i = 0; i < count; i++)
                {
                    LVITEMW lvi = new LVITEMW();
                    lvi.mask = LVIF_TEXT;
                    lvi.iItem = i;
                    lvi.iSubItem = 0;
                    lvi.pszText = remoteText;
                    lvi.cchTextMax = 256;

                    IntPtr localPtr = Marshal.AllocHGlobal(lviSize);
                    try
                    {
                        Marshal.StructureToPtr(lvi, localPtr, false);
                        Marshal.Copy(localPtr, lviBuf, 0, lviSize);
                    }
                    finally { Marshal.FreeHGlobal(localPtr); }

                    IntPtr written;
                    WriteProcessMemory(hProc, remoteMem, lviBuf, new IntPtr(lviSize), out written);
                    int chars = SendMessage(lv, LVM_GETITEMTEXTW, new IntPtr(i), remoteMem).ToInt32();

                    string name = "";
                    if (chars > 0)
                    {
                        IntPtr read;
                        if (ReadProcessMemory(hProc, remoteText, textBuf, new IntPtr(Math.Min(textBytes, chars * 2)), out read))
                        {
                            name = Encoding.Unicode.GetString(textBuf, 0, Math.Min(textBytes, chars * 2)).TrimEnd('\0');
                        }
                    }

                    SendMessage(lv, LVM_GETITEMPOSITION, new IntPtr(i), remotePt);
                    IntPtr readPt;
                    if (!string.IsNullOrEmpty(name) && ReadProcessMemory(hProc, remotePt, ptBuf, new IntPtr(ptSize), out readPt))
                    {
                        int x = BitConverter.ToInt32(ptBuf, 0);
                        int y = BitConverter.ToInt32(ptBuf, 4);
                        if (!map.ContainsKey(name))
                        {
                            map[name] = new System.Drawing.Point(x, y);
                        }
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            finally
            {
                if (remoteMem != IntPtr.Zero) VirtualFreeEx(hProc, remoteMem, IntPtr.Zero, MEM_RELEASE);
                CloseHandle(hProc);
            }
            return map;
        }

        private static int FindRestoredListViewIndex(Dictionary<string, int> nameToIdx, DockItemConfig item)
        {
            if (nameToIdx == null || item == null) return -1;
            int idx;
            if (!string.IsNullOrEmpty(item.Name) && nameToIdx.TryGetValue(item.Name, out idx)) return idx;
            if (!string.IsNullOrEmpty(item.Name) && nameToIdx.TryGetValue(item.Name + ".exe", out idx)) return idx;
            if (!string.IsNullOrEmpty(item.OriginalDesktopPath))
            {
                string noExt = Path.GetFileNameWithoutExtension(item.OriginalDesktopPath);
                if (!string.IsNullOrEmpty(noExt) && nameToIdx.TryGetValue(noExt, out idx)) return idx;
                string fn = Path.GetFileName(item.OriginalDesktopPath);
                if (!string.IsNullOrEmpty(fn) && nameToIdx.TryGetValue(fn, out idx)) return idx;
            }
            if (!string.IsNullOrEmpty(item.Path))
            {
                string noExt = Path.GetFileNameWithoutExtension(item.Path);
                if (!string.IsNullOrEmpty(noExt) && nameToIdx.TryGetValue(noExt, out idx)) return idx;
                string fn = Path.GetFileName(item.Path);
                if (!string.IsNullOrEmpty(fn) && nameToIdx.TryGetValue(fn, out idx)) return idx;
            }
            return -1;
        }

        private static void ReadDesktopListViewSnapshot(
            IntPtr lv, IntPtr hProc, IntPtr remoteMem, IntPtr remoteText, IntPtr remotePt,
            int lviSize, int textBytes, int ptSize,
            out Dictionary<string, int> nameToIdx,
            out Dictionary<int, System.Drawing.Point> idxToPos)
        {
            nameToIdx = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            idxToPos = new Dictionary<int, System.Drawing.Point>();

            int count = SendMessage(lv, LVM_GETITEMCOUNT, IntPtr.Zero, IntPtr.Zero).ToInt32();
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
                string name = "";
                if (chars > 0)
                {
                    IntPtr read;
                    if (ReadProcessMemory(hProc, remoteText, textBuf, new IntPtr(Math.Min(textBytes, chars * 2)), out read))
                    {
                        name = Encoding.Unicode.GetString(textBuf, 0, Math.Min(textBytes, chars * 2)).TrimEnd('\0');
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

                idxToPos[i] = new System.Drawing.Point(x, y);
                if (!string.IsNullOrEmpty(name) && !nameToIdx.ContainsKey(name))
                {
                    nameToIdx[name] = i;
                }
            }
        }

        private static void ApplyPosition(IntPtr lv, IntPtr hProc, IntPtr remotePt, int lvIdx, int x, int y)
        {
            byte[] setBuf = new byte[8];
            Array.Copy(BitConverter.GetBytes(x), 0, setBuf, 0, 4);
            Array.Copy(BitConverter.GetBytes(y), 0, setBuf, 4, 4);
            IntPtr wr;
            WriteProcessMemory(hProc, remotePt, setBuf, new IntPtr(8), out wr);
            SendMessage(lv, LVM_SETITEMPOSITION32, new IntPtr(lvIdx), remotePt);
        }

        public static void RestorePositionsOnDesktop(List<DockItemConfig> restoredItems)
        {
            RestorePositionsOnDesktop(restoredItems, null);
        }

        public static void RestorePositionsOnDesktop(List<DockItemConfig> restoredItems, List<string> actualRestoredPaths)
        {
            DesktopLayoutManager.RestoreDesktopLayoutStrict(restoredItems, actualRestoredPaths);
        }
    }
}
