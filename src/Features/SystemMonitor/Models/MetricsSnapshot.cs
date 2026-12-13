using System;
using System.Collections.Generic;

namespace GlassDesk
{
    public enum MetricAlertLevel
    {
        Normal = 0,
        Warning = 1,
        Critical = 2
    }

    public enum GpuAdapterKind
    {
        Unknown = 0,
        Integrated = 1,
        Discrete = 2
    }

    public enum MemoryOptimizeMode
    {
        Light = 0,
        Standard = 1
    }

    public sealed class GpuAdapterMetrics
    {
        public string LuidKey;
        public string Name;
        public uint VendorId;
        public GpuAdapterKind Kind;
        public double UtilizationPercent;     // 0..100, or -1 if unavailable
        public ulong DedicatedUsedBytes;
        public ulong DedicatedTotalBytes;
        public ulong SharedUsedBytes;
        public double VramPercent;            // 0..100, or -1 if DedicatedTotalBytes == 0
        public string BusiestEngineName;

        public GpuAdapterMetrics Clone()
        {
            return new GpuAdapterMetrics
            {
                LuidKey = LuidKey ?? "",
                Name = Name ?? "",
                VendorId = VendorId,
                Kind = Kind,
                UtilizationPercent = UtilizationPercent,
                DedicatedUsedBytes = DedicatedUsedBytes,
                DedicatedTotalBytes = DedicatedTotalBytes,
                SharedUsedBytes = SharedUsedBytes,
                VramPercent = VramPercent,
                BusiestEngineName = BusiestEngineName ?? ""
            };
        }
    }

    public sealed class ProcessUsageEntry
    {
        public int Pid;
        public string Name;
        public ulong WorkingSetBytes;
        public double CpuPercent;
        public double GpuPercent;
        public bool CanTrim;
    }

    public sealed class SystemMetricsSnapshot
    {
        public DateTime TimestampUtc;

        public double CpuPercent;             // 0..100, or -1 if uninitialized

        public double MemoryPercent;          // 0..100, or -1 if unavailable
        public ulong MemoryUsedBytes;
        public ulong MemoryTotalBytes;
        public ulong MemoryAvailableBytes;

        public double GpuPercent;             // 0..100, or -1 if unavailable
        public string ActiveGpuName;
        public GpuAdapterKind ActiveGpuKind;
        public string ActiveGpuLuid;
        public string ActiveGpuBusiestEngine;
        public ulong VramUsedBytes;
        public ulong VramTotalBytes;
        public double VramPercent;            // 0..100, or -1 if unavailable
        public List<GpuAdapterMetrics> AllGpus;

        public MetricAlertLevel CpuAlert;
        public MetricAlertLevel GpuAlert;
        public MetricAlertLevel MemoryAlert;

        public string SmartReminderMetric;    // "" | "cpu" | "gpu" | "memory"
        public double SmartReminderPercent;

        public static SystemMetricsSnapshot CreateEmpty(DateTime nowUtc)
        {
            return new SystemMetricsSnapshot
            {
                TimestampUtc = nowUtc,
                CpuPercent = -1.0,
                MemoryPercent = -1.0,
                GpuPercent = -1.0,
                VramPercent = -1.0,
                ActiveGpuName = "",
                ActiveGpuKind = GpuAdapterKind.Unknown,
                ActiveGpuLuid = "",
                ActiveGpuBusiestEngine = "",
                AllGpus = new List<GpuAdapterMetrics>(),
                CpuAlert = MetricAlertLevel.Normal,
                GpuAlert = MetricAlertLevel.Normal,
                MemoryAlert = MetricAlertLevel.Normal,
                SmartReminderMetric = "",
                SmartReminderPercent = 0.0
            };
        }

        public SystemMetricsSnapshot Clone()
        {
            List<GpuAdapterMetrics> gpus = new List<GpuAdapterMetrics>();
            if (AllGpus != null)
            {
                for (int i = 0; i < AllGpus.Count; i++)
                {
                    if (AllGpus[i] != null) gpus.Add(AllGpus[i].Clone());
                }
            }
            return new SystemMetricsSnapshot
            {
                TimestampUtc = TimestampUtc,
                CpuPercent = CpuPercent,
                MemoryPercent = MemoryPercent,
                MemoryUsedBytes = MemoryUsedBytes,
                MemoryTotalBytes = MemoryTotalBytes,
                MemoryAvailableBytes = MemoryAvailableBytes,
                GpuPercent = GpuPercent,
                ActiveGpuName = ActiveGpuName ?? "",
                ActiveGpuKind = ActiveGpuKind,
                ActiveGpuLuid = ActiveGpuLuid ?? "",
                ActiveGpuBusiestEngine = ActiveGpuBusiestEngine ?? "",
                VramUsedBytes = VramUsedBytes,
                VramTotalBytes = VramTotalBytes,
                VramPercent = VramPercent,
                AllGpus = gpus,
                CpuAlert = CpuAlert,
                GpuAlert = GpuAlert,
                MemoryAlert = MemoryAlert,
                SmartReminderMetric = SmartReminderMetric ?? "",
                SmartReminderPercent = SmartReminderPercent
            };
        }
    }

    public sealed class MemoryOptimizeResult
    {
        public MemoryOptimizeMode Mode;
        public bool Succeeded;
        public bool BlockedByCooldown;
        public int CooldownRemainingSeconds;
        public DateTime TimestampUtc;
        public ulong BeforeAvailableBytes;
        public ulong AfterAvailableBytes;
        public long AvailableGainBytes;
        public double BeforeUsedPercent;
        public double AfterUsedPercent;
        public int TrimmedProcessCount;
        public int SkippedProcessCount;
        public string ClearedCacheNote;
        public string ErrorMessage;
    }

    public sealed class MemoryReboundSnapshot
    {
        public int ElapsedSeconds;
        public ulong BeforeAvailableBytes;
        public ulong AfterOptimizeAvailableBytes;
        public ulong AfterReboundAvailableBytes;
        public long ImmediateGainBytes;
        public long NetAvailableGainBytes;
        public double ReboundRatioPercent; // 0..100+ (portion of immediate gain reclaimed by active workloads)
    }
}
