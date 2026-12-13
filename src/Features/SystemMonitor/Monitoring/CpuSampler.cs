using System;
using System.Runtime.InteropServices;

namespace GlassDesk
{
    /// <summary>
    /// Low-overhead Windows CPU total utilization sampler using Win32 GetSystemTimes.
    /// Explicitly accounts for the Windows invariant that KernelTime INCLUDES IdleTime,
    /// avoiding double counting and requiring zero WMI or PerformanceCounter allocations.
    /// </summary>
    public sealed class CpuSampler
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct FILETIME
        {
            public uint Low;
            public uint High;
            public ulong ToUInt64() { return ((ulong)High << 32) | Low; }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetSystemTimes(out FILETIME idleTime, out FILETIME kernelTime, out FILETIME userTime);

        private readonly object _lock = new object();
        private bool _hasBaseline = false;
        private ulong _prevIdle;
        private ulong _prevKernel;
        private ulong _prevUser;

        public void Reset()
        {
            lock (_lock)
            {
                _hasBaseline = false;
                _prevIdle = 0;
                _prevKernel = 0;
                _prevUser = 0;
            }
        }

        /// <summary>
        /// Pure deterministic CPU utilization calculation (0..100).
        /// Remember: Windows GetSystemTimes kernelTime ALREADY includes idleTime!
        /// Therefore total = dKernel + dUser, and busy = total - dIdle.
        /// Directly unit-testable.
        /// </summary>
        public static double ComputeCpuPercent(
            ulong prevIdle, ulong prevKernel, ulong prevUser,
            ulong curIdle, ulong curKernel, ulong curUser)
        {
            if (curKernel < prevKernel || curUser < prevUser || curIdle < prevIdle) return 0.0;
            ulong dIdle = curIdle - prevIdle;
            ulong dKernel = curKernel - prevKernel;
            ulong dUser = curUser - prevUser;
            ulong total = dKernel + dUser;
            if (total == 0UL) return 0.0;
            ulong busy = (total > dIdle) ? (total - dIdle) : 0UL;
            double pct = ((double)busy / (double)total) * 100.0;
            if (pct < 0.0) pct = 0.0;
            if (pct > 100.0) pct = 100.0;
            return Math.Round(pct, 1);
        }

        /// <summary>
        /// Samples total system CPU utilization.
        /// On the very first call after creation or Reset(), records the baseline and returns false (priming).
        /// </summary>
        public bool TrySample(out double cpuPercent)
        {
            cpuPercent = -1.0;
            FILETIME idleFt, kernelFt, userFt;
            if (!GetSystemTimes(out idleFt, out kernelFt, out userFt)) return false;

            ulong curIdle = idleFt.ToUInt64();
            ulong curKernel = kernelFt.ToUInt64();
            ulong curUser = userFt.ToUInt64();

            lock (_lock)
            {
                if (!_hasBaseline)
                {
                    _prevIdle = curIdle;
                    _prevKernel = curKernel;
                    _prevUser = curUser;
                    _hasBaseline = true;
                    return false;
                }
                cpuPercent = ComputeCpuPercent(_prevIdle, _prevKernel, _prevUser, curIdle, curKernel, curUser);
                _prevIdle = curIdle;
                _prevKernel = curKernel;
                _prevUser = curUser;
                return true;
            }
        }
    }
}
