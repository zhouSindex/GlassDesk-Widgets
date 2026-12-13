using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using GlassDesk;

namespace GlassDeskTests
{
    internal static class SystemItemTests
    {
        [DllImport("shell32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
        private static extern int SHParseDisplayName(string name, IntPtr bindContext, out IntPtr pidl, uint flags, IntPtr attributes);
        [DllImport("shell32.dll", ExactSpelling=true)]
        private static extern bool ILIsEqual(IntPtr left, IntPtr right);

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        // Only the last call into the interactive shell is replaced. Resolve real folder IDs and
        // parse the alternative Explorer addresses without actually opening windows during CI.
        public static void Run()
        {
            // SHQUERYRBINFO aligns both 64-bit fields on eight-byte boundaries on x64.
            if (IntPtr.Size == 8)
                Check(Marshal.SizeOf(typeof(BinWatcher.BinInfo)) == 24 &&
                      Marshal.OffsetOf(typeof(BinWatcher.BinInfo), "Items").ToInt32() == 16,
                      "Recycle Bin query layout");
            foreach (string kind in new[] { "ThisPC", "RecycleBin" })
            {
                string clsid = kind == "ThisPC" ? "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}" : "::{645FF040-5081-101B-9F08-00AA002F954E}";
                IntPtr expected;
                Marshal.ThrowExceptionForHR(SHParseDisplayName(clsid, IntPtr.Zero, out expected, 0, IntPtr.Zero));
                try
                {
                    int calls = 0, fallbacks = 0;
                    bool primary = true, secondary = true;
                    var request = new SystemItems.ExecuteInfo();
                    bool correctFolder = false;
                    ProcessStartInfo explorer = null;
                    Func<SystemItems.ExecuteInfo,bool> execute = delegate(SystemItems.ExecuteInfo info)
                    {
                        calls++;
                        request = info;
                        correctFolder = info.IdList != IntPtr.Zero && ILIsEqual(info.IdList, expected);
                        return primary;
                    };
                    Func<ProcessStartInfo,bool> fallback = delegate(ProcessStartInfo info)
                    {
                        fallbacks++;
                        explorer = info;
                        return secondary;
                    };
                    Check(SystemItems.Open(kind,execute,fallback) && calls == 1 && fallbacks == 0, kind + " duplicate launch");
                    Check(correctFolder && request.Size == (IntPtr.Size == 8 ? 112 : 60), kind + " shell target / native layout");
                    Check((request.Mask & 4) != 0 && (request.Mask & 3) == 0, kind + " PIDL ignored by shell");
                    Check((request.Mask & 0x500) == 0x500, kind + " shell handoff must finish before recovery");
                    Check(request.Verb == "open" && request.Show == 1, kind + " verb or visibility");
                    primary = false;
                    Check(SystemItems.Open(kind,execute,fallback) && calls == 2 && fallbacks == 1, kind + " recovery path");
                    Check(!explorer.UseShellExecute && Path.IsPathRooted(explorer.FileName) &&
                        Path.GetFileName(explorer.FileName) == "explorer.exe" && File.Exists(explorer.FileName), "Explorer path");
                    IntPtr alternative;
                    Marshal.ThrowExceptionForHR(SHParseDisplayName(explorer.Arguments, IntPtr.Zero, out alternative, 0, IntPtr.Zero));
                    try { Check(ILIsEqual(alternative,expected), kind + " Explorer fallback opens wrong location"); }
                    finally { Marshal.FreeCoTaskMem(alternative); }
                    secondary = false;
                    Check(!SystemItems.Open(kind,execute,fallback) && calls == 3 && fallbacks == 2, kind + " false success");
                    Check(!SystemItems.Open("other",execute,fallback) && calls == 3 && fallbacks == 2, "unrecognized kind reached shell");
                }
                finally { Marshal.FreeCoTaskMem(expected); }
            }

            // The order dialog should use its dock's current DPI and Recycle Bin state.
            var items = new List<DockItemConfig> {
                new DockItemConfig { Kind = SystemItems.Computer },
                new DockItemConfig { Kind = SystemItems.Bin }
            };
            var requested = new HashSet<DockItemConfig>();
            var order = new OrderManagerWindow(items, null, null, delegate(DockItemConfig item)
            {
                requested.Add(item);
                return SystemItems.Icon(item.Kind, 1.25, true);
            });
            try { Check(requested.SetEquals(items), "Order manager ignored current system icons"); }
            finally { order.Close(); }
        }
    }
}
