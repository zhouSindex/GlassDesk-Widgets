using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace GlassDesk
{
    public static partial class DesktopLayoutManager
    {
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
    }
}
