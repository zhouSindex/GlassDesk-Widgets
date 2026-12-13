using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace GlassDesk
{
    internal static class SystemItems
    {
        internal const string Computer = "ThisPC", Bin = "RecycleBin";
        internal static readonly string[] Kinds = { Computer, Bin };
        internal static bool Known(string kind) { return kind == Computer || kind == Bin; }
        internal static string Label(string kind)
        {
            return L.T(kind == Computer ? "sys_computer" : kind == Bin ? "sys_bin" : "sys_unknown");
        }
        internal static bool Has(DockSettings dock, string kind)
        {
            return dock != null && dock.Items != null && dock.Items.Exists(delegate(DockItemConfig it)
                { return it != null && it.Kind == kind; });
        }
        internal static bool Set(DockSettings dock, string kind, bool enabled)
        {
            if (!Known(kind) || dock == null || dock.Items == null || Has(dock, kind) == enabled) return false;
            if (enabled) dock.Items.Add(new DockItemConfig { Kind = kind });
            else dock.Items.RemoveAll(delegate(DockItemConfig it) { return it != null && it.Kind == kind; });
            return true;
        }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        internal struct ExecuteInfo
        {
            public int Size, Mask;
            public IntPtr Window;
            [MarshalAs(UnmanagedType.LPWStr)] public string Verb;
            public IntPtr File, Parameters, Directory;
            public int Show;
            public IntPtr Instance, IdList, Class, ClassKey;
            public uint HotKey;
            public IntPtr Icon, Process;
        }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct StockIcon
        {
            public int Size;
            public IntPtr Icon;
            public int SystemIndex, IconIndex;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=260)] public string Path;
        }
        [DllImport("shell32.dll")]
        private static extern int SHGetKnownFolderIDList(ref Guid folder, uint flags, IntPtr token, out IntPtr pidl);
        [DllImport("shell32.dll", ExactSpelling = true, SetLastError = true)]
        private static extern bool ShellExecuteExW(ref ExecuteInfo info);
        [DllImport("shell32.dll")]
        private static extern int SHGetStockIconInfo(int id, uint flags, ref StockIcon icon);

        internal static IntPtr Folder(string kind)
        {
            if (!Known(kind)) return IntPtr.Zero;
            Guid id = new Guid(kind == Computer ? "0AC0837C-BBF8-452A-850D-79D08E667CA7" : "B7534046-3ECB-4C18-BE4E-64CD4CB7D6AC");
            IntPtr pidl;
            Marshal.ThrowExceptionForHR(SHGetKnownFolderIDList(ref id, 0, IntPtr.Zero, out pidl));
            return pidl;
        }
        internal static bool Open(string kind)
        {
            return Open(kind, ExecuteFolder, StartExplorer);
        }

        private static bool ExecuteFolder(ExecuteInfo request)
        {
            if (!ShellExecuteExW(ref request)) throw new Win32Exception(Marshal.GetLastWin32Error());
            return true;
        }

        private static bool StartExplorer(ProcessStartInfo start)
        {
            using (var process = Process.Start(start)) return process != null;
        }

        internal static bool Open(string kind, Func<ExecuteInfo, bool> execute, Func<ProcessStartInfo, bool> start)
        {
            if (!Known(kind)) return false;
            // These virtual folders have no file path. Tell the shell to use the PIDL
            // and finish the handoff before we free it or try the Explorer fallback.
            const int SeeMaskIdList = 0x00000004, SeeMaskNoAsync = 0x00000100, SeeMaskFlagNoUi = 0x00000400;
            IntPtr pidl = IntPtr.Zero;
            try
            {
                pidl = Folder(kind);
                if (pidl != IntPtr.Zero && execute(new ExecuteInfo
                {
                    Size = Marshal.SizeOf(typeof(ExecuteInfo)),
                    Mask = SeeMaskIdList | SeeMaskNoAsync | SeeMaskFlagNoUi,
                    Verb = "open",
                    Show = 1,
                    IdList = pidl
                })) return true;
            }
            catch (Exception ex) { AppLog.Warn("SystemItem.Open", kind, ex); }
            finally { if (pidl != IntPtr.Zero) Marshal.FreeCoTaskMem(pidl); }

            // Keep the fallback independent of the configured shortcut, PATH and file associations.
            try
            {
                string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                if (string.IsNullOrEmpty(windows) || !Path.IsPathRooted(windows)) return false;
                return start(new ProcessStartInfo
                {
                    FileName = Path.Combine(windows, "explorer.exe"),
                    Arguments = kind == Computer ? "shell:MyComputerFolder" : "shell:RecycleBinFolder",
                    UseShellExecute = false
                });
            }
            catch (Exception ex) { AppLog.Warn("SystemItem.Explorer", kind, ex); return false; }
        }

        private static readonly Dictionary<string, BitmapSource> cache = new Dictionary<string, BitmapSource>();
        internal static BitmapSource Icon(string kind, double dpi, bool full)
        {
            int id = kind == Computer ? 94 : kind == Bin ? (full ? 32 : 31) : 0;
            int size = (int)Math.Ceiling(48 * dpi);
            string key = id + "/" + size + "/" + dpi;
            BitmapSource image;
            if (cache.TryGetValue(key, out image)) return image;
            var stock = new StockIcon { Size = Marshal.SizeOf(typeof(StockIcon)) };
            try
            {
                if (SHGetStockIconInfo(id, 0x100, ref stock) != 0 || stock.Icon == IntPtr.Zero) return null;
                image = Imaging.CreateBitmapSourceFromHIcon(stock.Icon, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(size, size));
                image.Freeze();
                cache[key] = image;
                return image;
            }
            catch (Exception ex) { AppLog.Warn("SystemItem.Icon", kind, ex); return null; }
            finally { if (stock.Icon != IntPtr.Zero) NativeMethods.DestroyIcon(stock.Icon); }
        }
    }

    internal sealed class BinWatcher : IDisposable
    {
        // SHQUERYRBINFO uses native alignment. Packing fields at byte boundaries
        // makes cbSize 20 instead of 24 on x64, so every query fails with E_INVALIDARG.
        [StructLayout(LayoutKind.Sequential)]
        internal struct BinInfo { public int Size; public long Bytes, Items; }
        [StructLayout(LayoutKind.Sequential)]
        private struct Subscription { public IntPtr Folder; public int Recursive; }
        [DllImport("shell32.dll")]
        private static extern int SHQueryRecycleBinW(IntPtr root, ref BinInfo info);
        [DllImport("shell32.dll")]
        private static extern uint SHChangeNotifyRegister(IntPtr window, int source, int events, int message, int count, ref Subscription entry);
        [DllImport("shell32.dll")]
        private static extern bool SHChangeNotifyDeregister(uint id);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int RegisterWindowMessage(string name);
        private readonly int changed = RegisterWindowMessage("GlassDesk.RecycleChanged");
        private readonly int explorer = RegisterWindowMessage("TaskbarCreated");
        private readonly HwndSource source;
        private readonly Action refresh;
        private readonly Dispatcher dispatcher;
        private readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        private uint registration;
        private bool disposed, querying;
        internal bool Full { get; private set; }

        internal BinWatcher(HwndSource source, Action refresh)
        {
            dispatcher = source.Dispatcher;
            this.source = source;
            this.refresh = refresh;
            timer.Tick += Query;
            source.AddHook(Hook);
            Register();
        }
        private void Register()
        {
            IntPtr folder = IntPtr.Zero;
            try
            {
                if (registration != 0) SHChangeNotifyDeregister(registration);
                folder = SystemItems.Folder(SystemItems.Bin);
                var entry = new Subscription { Folder = folder, Recursive = 1 };
                registration = SHChangeNotifyRegister(source.Handle, 3, 0x7FFFFFFF, changed, 1, ref entry);
            }
            catch (Exception ex) { AppLog.Swallow(ex, "Recycle.Register"); }
            finally { if (folder != IntPtr.Zero) Marshal.FreeCoTaskMem(folder); }
            timer.Start();
        }
        private IntPtr Hook(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == explorer && msg != 0) Register();
            else if (msg == changed && msg != 0) { timer.Stop(); timer.Start(); }
            return IntPtr.Zero;
        }
        internal static bool? ReadState()
        {
            var info = new BinInfo { Size = Marshal.SizeOf(typeof(BinInfo)) };
            return SHQueryRecycleBinW(IntPtr.Zero, ref info) == 0 ? (bool?)(info.Items > 0) : null;
        }
        internal static bool Resolve(bool oldValue, bool? result) { return result ?? oldValue; }
        private void Query(object sender, EventArgs e)
        {
            if (querying) return;
            timer.Stop();
            querying = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool? result = null;
                try { result = ReadState(); }
                catch (Exception ex) { AppLog.Swallow(ex, "Recycle.Query"); }
                if (dispatcher.HasShutdownStarted) return;
                dispatcher.BeginInvoke(new Action(delegate
                {
                    querying = false;
                    if (disposed || Resolve(Full, result) == Full) return;
                    Full = !Full;
                    refresh();
                }));
            });
        }
        public void Dispose()
        {
            disposed = true;
            timer.Stop();
            source.RemoveHook(Hook);
            if (registration != 0) SHChangeNotifyDeregister(registration);
        }
    }
}
