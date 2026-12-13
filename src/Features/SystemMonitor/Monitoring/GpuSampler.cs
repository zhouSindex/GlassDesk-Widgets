using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;

namespace GlassDesk
{
    public sealed class GpuEngineSample
    {
        public int Pid;
        public string LuidKey;
        public int PhysIndex;
        public int EngIndex;
        public string EngType;
        public double Utilization;
    }

    /// <summary>
    /// Zero-dependency Windows GPU &amp; VRAM sampler combining:
    /// 1) DXGI (`CreateDXGIFactory1` -> `EnumAdapters1` -> `GetDesc1`) for true 64-bit VRAM totals,
    ///    hardware adapter names, Discrete vs Integrated classification, and exact LUID mapping.
    /// 2) Native PDH (`pdh.dll`) reading `\GPU Engine(*)\Utilization Percentage`,
    ///    `\GPU Adapter Memory(*)\Dedicated Usage`, and `\GPU Adapter Memory(*)\Shared Usage`.
    /// 3) Exact Task Manager aggregation: sums PIDs per physical `(LUID, phys, eng)` node first (clamped 0..100),
    ///    then takes the busiest engine node (`max`) per GPU — preventing multi-engine inflation.
    /// </summary>
    public sealed class GpuSampler : IDisposable
    {
        private const uint PDH_FMT_DOUBLE = 0x00000200u;
        private const uint PDH_FMT_LARGE = 0x00000400u;
        private const uint PDH_MORE_DATA = 0x800007D2u;
        private const uint PDH_CSTATUS_VALID_DATA = 0x00000000u;
        private const uint PDH_CSTATUS_NEW_DATA = 0x00000001u;
        private const uint DXGI_ADAPTER_FLAG_SOFTWARE = 2u;

        [StructLayout(LayoutKind.Explicit, Size = 24)]
        private struct PDH_FMT_COUNTERVALUE_ITEM_W
        {
            [FieldOffset(0)] public IntPtr szName;
            [FieldOffset(8)] public uint CStatus;
            [FieldOffset(16)] public double doubleValue;
            [FieldOffset(16)] public long largeValue;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DXGI_ADAPTER_DESC1
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string Description;
            public uint VendorId;
            public uint DeviceId;
            public uint SubSysId;
            public uint Revision;
            public UIntPtr DedicatedVideoMemory;
            public UIntPtr DedicatedSystemMemory;
            public UIntPtr SharedSystemMemory;
            public uint AdapterLuidLow;
            public int AdapterLuidHigh;
            public uint Flags;
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int EnumAdapters1Delegate(IntPtr factory, uint adapterIndex, out IntPtr adapter);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int GetDesc1Delegate(IntPtr adapter, out DXGI_ADAPTER_DESC1 desc);

        [DllImport("dxgi.dll")]
        private static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr ppFactory);

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhOpenQueryW(string dataSource, IntPtr userData, out IntPtr query);

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhAddEnglishCounterW(IntPtr query, string fullCounterPath, IntPtr userData, out IntPtr counter);

        [DllImport("pdh.dll")]
        private static extern uint PdhCollectQueryData(IntPtr query);

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhGetFormattedCounterArrayW(IntPtr counter, uint format, ref uint bufferSize, ref uint itemCount, IntPtr itemBuffer);

        [DllImport("pdh.dll")]
        private static extern uint PdhCloseQuery(IntPtr query);

        private sealed class StaticAdapterInfo
        {
            public string LuidKey;
            public string Name;
            public uint VendorId;
            public ulong DedicatedTotalBytes;
            public ulong SharedTotalBytes;
            public GpuAdapterKind Kind;
        }

        private readonly object _lock = new object();
        private IntPtr _query = IntPtr.Zero;
        private IntPtr _engCounter = IntPtr.Zero;
        private IntPtr _dedMemCounter = IntPtr.Zero;
        private IntPtr _shrMemCounter = IntPtr.Zero;
        private IntPtr _pdhBuffer = IntPtr.Zero;
        private int _pdhBufferCap = 0;
        private bool _pdhPrimed = false;
        private bool _pdhUnavailable = false;
        private DateTime _queryOpenedUtc = DateTime.MinValue;
        private List<StaticAdapterInfo> _adapters;
        private Dictionary<int, double> _lastPidGpuUtil = new Dictionary<int, double>();

        public static GpuAdapterKind ClassifyAdapterKind(uint vendorId, ulong dedicatedBytes, ulong maxHardwareDedicatedBytes)
        {
            const ulong MB512 = 536870912UL;
            const ulong GB1 = 1073741824UL;

            if (vendorId == 0x10DEu && dedicatedBytes >= 268435456UL) return GpuAdapterKind.Discrete; // NVIDIA dGPU
            if (dedicatedBytes >= GB1) return GpuAdapterKind.Discrete;
            if (vendorId == 0x8086u && dedicatedBytes < GB1) return GpuAdapterKind.Integrated;      // Intel iGPU
            if (vendorId == 0x1002u && dedicatedBytes < GB1 && (maxHardwareDedicatedBytes >= GB1 || dedicatedBytes <= MB512))
            {
                return GpuAdapterKind.Integrated; // AMD APU iGPU
            }
            return (dedicatedBytes >= MB512) ? GpuAdapterKind.Discrete : GpuAdapterKind.Integrated;
        }

        public static string FormatLuidKey(int highPart, uint lowPart)
        {
            return string.Format(CultureInfo.InvariantCulture, "luid_0x{0:X8}_0x{1:X8}", unchecked((uint)highPart), lowPart);
        }

        /// <summary>
        /// Parses PDH GPU Engine instance name, e.g.:
        /// `pid_10528_luid_0x00000000_0x0000F8E6_phys_0_eng_10_engtype_Copy`
        /// Directly unit-testable!
        /// </summary>
        public static bool ParseGpuEngineInstanceName(
            string instance,
            out int pid,
            out string luidKey,
            out int physIndex,
            out int engIndex,
            out string engType)
        {
            pid = 0;
            luidKey = "";
            physIndex = 0;
            engIndex = 0;
            engType = "";
            if (string.IsNullOrEmpty(instance)) return false;

            int luidPos = instance.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
            int physPos = instance.IndexOf("_phys_", StringComparison.OrdinalIgnoreCase);
            int engPos = instance.IndexOf("_eng_", StringComparison.OrdinalIgnoreCase);
            int typePos = instance.IndexOf("_engtype_", StringComparison.OrdinalIgnoreCase);
            if (luidPos < 0 || physPos <= luidPos || engPos <= physPos) return false;

            // Optional PID prefix: pid_10528_
            if (instance.StartsWith("pid_", StringComparison.OrdinalIgnoreCase))
            {
                int pidEnd = instance.IndexOf('_', 4);
                if (pidEnd > 4) int.TryParse(instance.Substring(4, pidEnd - 4), NumberStyles.Integer, CultureInfo.InvariantCulture, out pid);
            }

            luidKey = instance.Substring(luidPos, physPos - luidPos).ToLowerInvariant();
            string physStr = instance.Substring(physPos + 6, engPos - (physPos + 6));
            int.TryParse(physStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out physIndex);

            int engEnd = (typePos > engPos) ? typePos : instance.Length;
            string engStr = instance.Substring(engPos + 5, engEnd - (engPos + 5));
            if (!int.TryParse(engStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out engIndex)) return false;

            if (typePos > engPos && typePos + 9 < instance.Length)
            {
                engType = instance.Substring(typePos + 9);
            }
            return !string.IsNullOrEmpty(luidKey);
        }

        /// <summary>
        /// Parses PDH GPU Adapter Memory instance name, e.g. `luid_0x00000000_0x0000F8E6_phys_0`.
        /// </summary>
        public static bool ParseGpuMemoryInstanceName(string instance, out string luidKey, out int physIndex)
        {
            luidKey = "";
            physIndex = 0;
            if (string.IsNullOrEmpty(instance)) return false;
            int luidPos = instance.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
            if (luidPos < 0) return false;
            int physPos = instance.IndexOf("_phys_", luidPos, StringComparison.OrdinalIgnoreCase);
            if (physPos > luidPos)
            {
                luidKey = instance.Substring(luidPos, physPos - luidPos).ToLowerInvariant();
                int.TryParse(instance.Substring(physPos + 6), NumberStyles.Integer, CultureInfo.InvariantCulture, out physIndex);
            }
            else
            {
                luidKey = instance.Substring(luidPos).ToLowerInvariant();
            }
            return !string.IsNullOrEmpty(luidKey);
        }

        /// <summary>
        /// Aggregates GPU engine utilization matching Windows Task Manager semantics:
        /// 1) Sum all process utilization per physical engine node `(LUID, phys, eng)` (clamped 0..100).
        /// 2) Per GPU LUID, take the MAX across physical engine nodes (busiest engine represents GPU utilization).
        /// 3) Per PID, take the MAX across its physical engine nodes (for Top-5 GPU process leaderboard).
        /// Directly unit-testable!
        /// </summary>
        public static void AggregateGpuEngines(
            IEnumerable<GpuEngineSample> samples,
            out Dictionary<string, double> maxUtilByLuid,
            out Dictionary<string, string> busiestEngByLuid,
            out Dictionary<int, double> maxUtilByPid)
        {
            maxUtilByLuid = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            busiestEngByLuid = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            maxUtilByPid = new Dictionary<int, double>();
            if (samples == null) return;

            // Step 1: sum across PIDs sharing the exact physical engine node (luid, phys, eng)
            Dictionary<string, double> nodeSums = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> nodeLuid = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> nodeType = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, double> pidNodeSums = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, int> pidNodeOwner = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            foreach (GpuEngineSample s in samples)
            {
                if (s == null || string.IsNullOrEmpty(s.LuidKey)) continue;
                double u = s.Utilization;
                if (double.IsNaN(u) || double.IsInfinity(u) || u < 0.0) continue;

                string nodeKey = s.LuidKey + "|p" + s.PhysIndex.ToString(CultureInfo.InvariantCulture) + "|e" + s.EngIndex.ToString(CultureInfo.InvariantCulture);
                double cur;
                nodeSums[nodeKey] = nodeSums.TryGetValue(nodeKey, out cur) ? (cur + u) : u;
                nodeLuid[nodeKey] = s.LuidKey;
                if (!string.IsNullOrEmpty(s.EngType)) nodeType[nodeKey] = s.EngType;

                if (s.Pid > 0 && u > 0.0)
                {
                    string pKey = s.Pid.ToString(CultureInfo.InvariantCulture) + "|" + nodeKey;
                    double pCur;
                    pidNodeSums[pKey] = pidNodeSums.TryGetValue(pKey, out pCur) ? (pCur + u) : u;
                    pidNodeOwner[pKey] = s.Pid;
                }
            }

            // Step 2: per LUID, take busiest physical engine node (max, clamped 0..100)
            foreach (KeyValuePair<string, double> kv in nodeSums)
            {
                double clamped = Math.Max(0.0, Math.Min(100.0, kv.Value));
                string luid = nodeLuid[kv.Key];
                double existing;
                if (!maxUtilByLuid.TryGetValue(luid, out existing) || clamped > existing)
                {
                    maxUtilByLuid[luid] = Math.Round(clamped, 1);
                    string et;
                    busiestEngByLuid[luid] = nodeType.TryGetValue(kv.Key, out et) ? et : "";
                }
            }

            // Step 3: per PID, take busiest engine node utilization (clamped 0..100)
            foreach (KeyValuePair<string, double> kv in pidNodeSums)
            {
                double clamped = Math.Max(0.0, Math.Min(100.0, kv.Value));
                int pid = pidNodeOwner[kv.Key];
                double existing;
                if (!maxUtilByPid.TryGetValue(pid, out existing) || clamped > existing)
                {
                    maxUtilByPid[pid] = Math.Round(clamped, 1);
                }
            }
        }

        /// <summary>
        /// Selects the displayed primary GPU according to user preference ("auto" | "discrete" | "integrated").
        /// Directly unit-testable!
        /// </summary>
        public static GpuAdapterMetrics SelectPrimaryGpu(List<GpuAdapterMetrics> adapters, string selectionMode)
        {
            if (adapters == null || adapters.Count == 0) return null;
            string mode = SystemMonitorWidgetSettings.NormalizeGpuSelectionMode(selectionMode);

            if (mode == "discrete")
            {
                GpuAdapterMetrics best = null;
                for (int i = 0; i < adapters.Count; i++)
                {
                    if (adapters[i].Kind != GpuAdapterKind.Discrete) continue;
                    if (best == null
                        || adapters[i].UtilizationPercent > best.UtilizationPercent
                        || (adapters[i].UtilizationPercent == best.UtilizationPercent && adapters[i].DedicatedUsedBytes > best.DedicatedUsedBytes)
                        || (adapters[i].UtilizationPercent == best.UtilizationPercent && adapters[i].DedicatedUsedBytes == best.DedicatedUsedBytes && adapters[i].DedicatedTotalBytes > best.DedicatedTotalBytes))
                    {
                        best = adapters[i];
                    }
                }
                if (best != null) return best;
            }
            else if (mode == "integrated")
            {
                GpuAdapterMetrics best = null;
                for (int i = 0; i < adapters.Count; i++)
                {
                    if (adapters[i].Kind != GpuAdapterKind.Integrated) continue;
                    if (best == null
                        || adapters[i].UtilizationPercent > best.UtilizationPercent
                        || (adapters[i].UtilizationPercent == best.UtilizationPercent && adapters[i].DedicatedUsedBytes > best.DedicatedUsedBytes))
                    {
                        best = adapters[i];
                    }
                }
                if (best != null) return best;
            }

            // "auto" (or fallback): pick busiest active GPU (>= 1.0%); if all idle, prefer discrete GPU with active VRAM usage then largest VRAM.
            GpuAdapterMetrics busiest = null;
            GpuAdapterMetrics preferredIdle = null;
            for (int i = 0; i < adapters.Count; i++)
            {
                GpuAdapterMetrics a = adapters[i];
                if (a.UtilizationPercent >= 1.0)
                {
                    if (busiest == null || a.UtilizationPercent > busiest.UtilizationPercent
                        || (a.UtilizationPercent == busiest.UtilizationPercent && a.DedicatedUsedBytes > busiest.DedicatedUsedBytes))
                    {
                        busiest = a;
                    }
                }
                if (preferredIdle == null
                    || (a.Kind == GpuAdapterKind.Discrete && preferredIdle.Kind != GpuAdapterKind.Discrete)
                    || (a.Kind == preferredIdle.Kind && a.DedicatedUsedBytes > preferredIdle.DedicatedUsedBytes)
                    || (a.Kind == preferredIdle.Kind && a.DedicatedUsedBytes == preferredIdle.DedicatedUsedBytes && a.DedicatedTotalBytes > preferredIdle.DedicatedTotalBytes))
                {
                    preferredIdle = a;
                }
            }
            return busiest ?? preferredIdle ?? adapters[0];
        }

        public Dictionary<int, double> GetLastPidGpuUtilizationSnapshot()
        {
            lock (_lock)
            {
                return new Dictionary<int, double>(_lastPidGpuUtil);
            }
        }

        public bool TrySample(string selectionMode, out GpuAdapterMetrics primary, out List<GpuAdapterMetrics> allAdapters)
        {
            primary = null;
            allAdapters = new List<GpuAdapterMetrics>();

            lock (_lock)
            {
                EnsureAdaptersEnumeratedLocked();
                if (_pdhUnavailable) return false;

                // Periodically recycle PDH query every 30 min to keep internal PDH caches bounded
                if (_query != IntPtr.Zero && (DateTime.UtcNow - _queryOpenedUtc).TotalMinutes >= 30.0)
                {
                    ReleaseQueryLocked();
                }
                if (_query == IntPtr.Zero)
                {
                    if (!OpenQueryLocked()) return false;
                }

                uint colStatus = PdhCollectQueryData(_query);
                if (colStatus != 0u)
                {
                    ReleaseQueryLocked();
                    return false;
                }
                if (!_pdhPrimed)
                {
                    _pdhPrimed = true;
                    // Return metadata + live VRAM immediately while GPU utilization primes on next tick
                }

                List<GpuEngineSample> engSamples = ReadEngineSamplesLocked();
                Dictionary<string, double> utilByLuid;
                Dictionary<string, string> engByLuid;
                Dictionary<int, double> utilByPid;
                AggregateGpuEngines(engSamples, out utilByLuid, out engByLuid, out utilByPid);
                _lastPidGpuUtil = utilByPid;

                Dictionary<string, ulong> dedUsedByLuid = ReadMemoryCounterByLuidLocked(_dedMemCounter);
                Dictionary<string, ulong> shrUsedByLuid = ReadMemoryCounterByLuidLocked(_shrMemCounter);

                HashSet<string> seenLuids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (_adapters != null)
                {
                    for (int i = 0; i < _adapters.Count; i++)
                    {
                        StaticAdapterInfo info = _adapters[i];
                        seenLuids.Add(info.LuidKey);
                        GpuAdapterMetrics m = BuildAdapterMetrics(info.LuidKey, info.Name, info.VendorId, info.Kind, info.DedicatedTotalBytes, utilByLuid, engByLuid, dedUsedByLuid, shrUsedByLuid);
                        allAdapters.Add(m);
                    }
                }

                // Include any PDH-reported LUID missing from DXGI (rare fallback)
                foreach (string luid in utilByLuid.Keys)
                {
                    if (seenLuids.Contains(luid)) continue;
                    seenLuids.Add(luid);
                    GpuAdapterMetrics m = BuildAdapterMetrics(luid, "GPU", 0u, GpuAdapterKind.Unknown, 0UL, utilByLuid, engByLuid, dedUsedByLuid, shrUsedByLuid);
                    allAdapters.Add(m);
                }

                primary = SelectPrimaryGpu(allAdapters, selectionMode);
                return primary != null;
            }
        }

        private GpuAdapterMetrics BuildAdapterMetrics(
            string luidKey,
            string name,
            uint vendorId,
            GpuAdapterKind kind,
            ulong dedTotal,
            Dictionary<string, double> utilByLuid,
            Dictionary<string, string> engByLuid,
            Dictionary<string, ulong> dedUsedByLuid,
            Dictionary<string, ulong> shrUsedByLuid)
        {
            double util;
            bool hasUtil = utilByLuid.TryGetValue(luidKey, out util);
            string engName;
            engByLuid.TryGetValue(luidKey, out engName);
            ulong dedUsed;
            dedUsedByLuid.TryGetValue(luidKey, out dedUsed);
            ulong shrUsed;
            shrUsedByLuid.TryGetValue(luidKey, out shrUsed);

            double vramPct = -1.0;
            if (dedTotal > 0UL)
            {
                vramPct = Math.Round(Math.Max(0.0, Math.Min(100.0, ((double)dedUsed / (double)dedTotal) * 100.0)), 1);
            }

            return new GpuAdapterMetrics
            {
                LuidKey = luidKey,
                Name = name ?? "GPU",
                VendorId = vendorId,
                Kind = kind,
                UtilizationPercent = hasUtil ? util : (_pdhPrimed ? 0.0 : -1.0),
                DedicatedUsedBytes = dedUsed,
                DedicatedTotalBytes = dedTotal,
                SharedUsedBytes = shrUsed,
                VramPercent = vramPct,
                BusiestEngineName = engName ?? ""
            };
        }

        public void ReleaseQuery()
        {
            lock (_lock)
            {
                ReleaseQueryLocked();
            }
        }

        public void RefreshAdapterCatalog()
        {
            lock (_lock)
            {
                _adapters = null;
            }
        }

        public void Dispose()
        {
            ReleaseQuery();
        }

        private void EnsureAdaptersEnumeratedLocked()
        {
            if (_adapters != null) return;
            _adapters = EnumerateHardwareAdaptersViaDxgi();
        }

        private static List<StaticAdapterInfo> EnumerateHardwareAdaptersViaDxgi()
        {
            List<StaticAdapterInfo> list = new List<StaticAdapterInfo>();
            IntPtr factoryPtr = IntPtr.Zero;
            try
            {
                Guid iidFactory1 = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
                int hr = CreateDXGIFactory1(ref iidFactory1, out factoryPtr);
                if (hr < 0 || factoryPtr == IntPtr.Zero) return list;

                IntPtr factoryVtbl = Marshal.ReadIntPtr(factoryPtr);
                IntPtr enumPtr = Marshal.ReadIntPtr(factoryVtbl, 12 * IntPtr.Size); // IDXGIFactory1::EnumAdapters1
                EnumAdapters1Delegate enumAdapters1 = (EnumAdapters1Delegate)Marshal.GetDelegateForFunctionPointer(enumPtr, typeof(EnumAdapters1Delegate));

                ulong maxDed = 0UL;
                List<DXGI_ADAPTER_DESC1> rawDescs = new List<DXGI_ADAPTER_DESC1>();
                for (uint idx = 0; idx < 16u; idx++)
                {
                    IntPtr adapterPtr;
                    int ehr = enumAdapters1(factoryPtr, idx, out adapterPtr);
                    if (ehr < 0 || adapterPtr == IntPtr.Zero) break;
                    try
                    {
                        IntPtr adVtbl = Marshal.ReadIntPtr(adapterPtr);
                        IntPtr descPtr = Marshal.ReadIntPtr(adVtbl, 10 * IntPtr.Size); // IDXGIAdapter1::GetDesc1
                        GetDesc1Delegate getDesc1 = (GetDesc1Delegate)Marshal.GetDelegateForFunctionPointer(descPtr, typeof(GetDesc1Delegate));
                        DXGI_ADAPTER_DESC1 desc;
                        if (getDesc1(adapterPtr, out desc) >= 0)
                        {
                            if ((desc.Flags & DXGI_ADAPTER_FLAG_SOFTWARE) != 0u) continue;
                            if (desc.VendorId == 0u || desc.VendorId == 0x1414u) continue; // Skip Microsoft Basic Render
                            ulong ded = desc.DedicatedVideoMemory.ToUInt64();
                            if (ded > maxDed) maxDed = ded;
                            rawDescs.Add(desc);
                        }
                    }
                    finally
                    {
                        Marshal.Release(adapterPtr);
                    }
                }

                for (int i = 0; i < rawDescs.Count; i++)
                {
                    DXGI_ADAPTER_DESC1 d = rawDescs[i];
                    ulong ded = d.DedicatedVideoMemory.ToUInt64();
                    ulong shr = d.SharedSystemMemory.ToUInt64();
                    list.Add(new StaticAdapterInfo
                    {
                        LuidKey = FormatLuidKey(d.AdapterLuidHigh, d.AdapterLuidLow).ToLowerInvariant(),
                        Name = (d.Description ?? "GPU").Trim(),
                        VendorId = d.VendorId,
                        DedicatedTotalBytes = ded,
                        SharedTotalBytes = shr,
                        Kind = ClassifyAdapterKind(d.VendorId, ded, maxDed)
                    });
                }
            }
            catch (Exception _swEx)
            {
                AppLog.Swallow(_swEx, "GpuSampler.DXGI");
            }
            finally
            {
                if (factoryPtr != IntPtr.Zero)
                {
                    try { Marshal.Release(factoryPtr); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "GpuSampler.DXGI"); }
                }
            }
            return list;
        }

        private bool OpenQueryLocked()
        {
            ReleaseQueryLocked();
            try
            {
                if (PdhOpenQueryW(null, IntPtr.Zero, out _query) != 0u || _query == IntPtr.Zero)
                {
                    _pdhUnavailable = true;
                    return false;
                }
                if (PdhAddEnglishCounterW(_query, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out _engCounter) != 0u)
                {
                    ReleaseQueryLocked();
                    _pdhUnavailable = true;
                    return false;
                }
                // Adapter Memory counters are optional on very old WDDM drivers
                PdhAddEnglishCounterW(_query, @"\GPU Adapter Memory(*)\Dedicated Usage", IntPtr.Zero, out _dedMemCounter);
                PdhAddEnglishCounterW(_query, @"\GPU Adapter Memory(*)\Shared Usage", IntPtr.Zero, out _shrMemCounter);

                PdhCollectQueryData(_query); // Initial priming collect
                _pdhPrimed = false;
                _queryOpenedUtc = DateTime.UtcNow;
                return true;
            }
            catch (Exception _swEx)
            {
                AppLog.Swallow(_swEx, "GpuSampler.PDH");
                ReleaseQueryLocked();
                _pdhUnavailable = true;
                return false;
            }
        }

        private void ReleaseQueryLocked()
        {
            if (_query != IntPtr.Zero)
            {
                try { PdhCloseQuery(_query); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "GpuSampler.PDH"); }
                _query = IntPtr.Zero;
            }
            _engCounter = IntPtr.Zero;
            _dedMemCounter = IntPtr.Zero;
            _shrMemCounter = IntPtr.Zero;
            _pdhPrimed = false;
            if (_pdhBuffer != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(_pdhBuffer);
                _pdhBuffer = IntPtr.Zero;
                _pdhBufferCap = 0;
            }
        }

        private bool EnsurePdhBufferLocked(int neededBytes)
        {
            if (neededBytes <= 0 || neededBytes > 8 * 1024 * 1024) return false;
            if (_pdhBuffer != IntPtr.Zero && _pdhBufferCap >= neededBytes) return true;
            if (_pdhBuffer != IntPtr.Zero) Marshal.FreeHGlobal(_pdhBuffer);
            int alloc = Math.Max(neededBytes, 32768);
            _pdhBuffer = Marshal.AllocHGlobal(alloc);
            _pdhBufferCap = alloc;
            return _pdhBuffer != IntPtr.Zero;
        }

        private List<GpuEngineSample> ReadEngineSamplesLocked()
        {
            List<GpuEngineSample> list = new List<GpuEngineSample>();
            if (_engCounter == IntPtr.Zero) return list;
            uint bufSize = 0u;
            uint itemCount = 0u;
            uint st = PdhGetFormattedCounterArrayW(_engCounter, PDH_FMT_DOUBLE, ref bufSize, ref itemCount, IntPtr.Zero);
            if (st != PDH_MORE_DATA || bufSize == 0u) return list;
            if (!EnsurePdhBufferLocked((int)bufSize)) return list;

            st = PdhGetFormattedCounterArrayW(_engCounter, PDH_FMT_DOUBLE, ref bufSize, ref itemCount, _pdhBuffer);
            if (st != 0u || itemCount == 0u) return list;

            int itemSize = Marshal.SizeOf(typeof(PDH_FMT_COUNTERVALUE_ITEM_W));
            for (uint i = 0; i < itemCount; i++)
            {
                IntPtr ptr = new IntPtr(_pdhBuffer.ToInt64() + (long)i * itemSize);
                PDH_FMT_COUNTERVALUE_ITEM_W item = (PDH_FMT_COUNTERVALUE_ITEM_W)Marshal.PtrToStructure(ptr, typeof(PDH_FMT_COUNTERVALUE_ITEM_W));
                if (item.CStatus != PDH_CSTATUS_VALID_DATA && item.CStatus != PDH_CSTATUS_NEW_DATA) continue;
                if (item.szName == IntPtr.Zero) continue;
                string inst = Marshal.PtrToStringUni(item.szName);
                int pid, phys, eng;
                string luid, engType;
                if (!ParseGpuEngineInstanceName(inst, out pid, out luid, out phys, out eng, out engType)) continue;
                list.Add(new GpuEngineSample
                {
                    Pid = pid,
                    LuidKey = luid,
                    PhysIndex = phys,
                    EngIndex = eng,
                    EngType = engType,
                    Utilization = item.doubleValue
                });
            }
            return list;
        }

        private Dictionary<string, ulong> ReadMemoryCounterByLuidLocked(IntPtr counter)
        {
            Dictionary<string, ulong> map = new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase);
            if (counter == IntPtr.Zero) return map;

            uint bufSize = 0u;
            uint itemCount = 0u;
            uint st = PdhGetFormattedCounterArrayW(counter, PDH_FMT_LARGE, ref bufSize, ref itemCount, IntPtr.Zero);
            if (st != PDH_MORE_DATA || bufSize == 0u) return map;
            if (!EnsurePdhBufferLocked((int)bufSize)) return map;

            st = PdhGetFormattedCounterArrayW(counter, PDH_FMT_LARGE, ref bufSize, ref itemCount, _pdhBuffer);
            if (st != 0u || itemCount == 0u) return map;

            int itemSize = Marshal.SizeOf(typeof(PDH_FMT_COUNTERVALUE_ITEM_W));
            for (uint i = 0; i < itemCount; i++)
            {
                IntPtr ptr = new IntPtr(_pdhBuffer.ToInt64() + (long)i * itemSize);
                PDH_FMT_COUNTERVALUE_ITEM_W item = (PDH_FMT_COUNTERVALUE_ITEM_W)Marshal.PtrToStructure(ptr, typeof(PDH_FMT_COUNTERVALUE_ITEM_W));
                if (item.CStatus != PDH_CSTATUS_VALID_DATA && item.CStatus != PDH_CSTATUS_NEW_DATA) continue;
                if (item.szName == IntPtr.Zero || item.largeValue < 0L) continue;
                string inst = Marshal.PtrToStringUni(item.szName);
                string luid;
                int phys;
                if (!ParseGpuMemoryInstanceName(inst, out luid, out phys)) continue;
                ulong val = (ulong)item.largeValue;
                ulong cur;
                map[luid] = map.TryGetValue(luid, out cur) ? Math.Max(cur, val) : val;
            }
            return map;
        }
    }
}
