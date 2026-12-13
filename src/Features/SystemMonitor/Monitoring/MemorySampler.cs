using System;
using System.Globalization;
using System.Runtime.InteropServices;

namespace GlassDesk
{
    /// <summary>
    /// Low-overhead physical memory sampler using Win32 GlobalMemoryStatusEx.
    /// Reports exact total, used, and available physical RAM (aligning with Windows Task Manager
    /// where Standby cache is already counted inside Available physical memory).
    /// </summary>
    public sealed class MemorySampler
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        public static void ComputeMemoryMetrics(ulong totalPhys, ulong availPhys, out ulong usedBytes, out double usedPercent)
        {
            if (totalPhys == 0UL)
            {
                usedBytes = 0UL;
                usedPercent = -1.0;
                return;
            }
            ulong clampedAvail = (availPhys > totalPhys) ? totalPhys : availPhys;
            usedBytes = totalPhys - clampedAvail;
            double pct = ((double)usedBytes / (double)totalPhys) * 100.0;
            if (pct < 0.0) pct = 0.0;
            if (pct > 100.0) pct = 100.0;
            usedPercent = Math.Round(pct, 1);
        }

        public bool TrySample(out ulong totalBytes, out ulong availableBytes, out ulong usedBytes, out double usedPercent)
        {
            totalBytes = 0UL;
            availableBytes = 0UL;
            usedBytes = 0UL;
            usedPercent = -1.0;

            try
            {
                MEMORYSTATUSEX ms = new MEMORYSTATUSEX();
                ms.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
                if (!GlobalMemoryStatusEx(ref ms)) return false;

                totalBytes = ms.ullTotalPhys;
                availableBytes = ms.ullAvailPhys;
                ComputeMemoryMetrics(totalBytes, availableBytes, out usedBytes, out usedPercent);
                return totalBytes > 0UL;
            }
            catch (Exception _swEx)
            {
                AppLog.Swallow(_swEx, "MemorySampler");
                return false;
            }
        }

        public static string FormatBytes(ulong bytes)
        {
            const double GB = 1073741824.0;
            const double MB = 1048576.0;
            if (bytes >= 1073741824UL)
            {
                return string.Format(CultureInfo.InvariantCulture, "{0:0.0} GB", bytes / GB);
            }
            return string.Format(CultureInfo.InvariantCulture, "{0:0} MB", Math.Round(bytes / MB));
        }

        public static string FormatSignedDeltaBytes(long deltaBytes)
        {
            long abs = (deltaBytes < 0L) ? -deltaBytes : deltaBytes;
            const double GB = 1073741824.0;
            const double MB = 1048576.0;
            if (abs >= 1073741824L)
            {
                return string.Format(CultureInfo.InvariantCulture, "{0:0.00} GB", abs / GB);
            }
            return string.Format(CultureInfo.InvariantCulture, "{0:0} MB", Math.Round(abs / MB));
        }
    }
}
