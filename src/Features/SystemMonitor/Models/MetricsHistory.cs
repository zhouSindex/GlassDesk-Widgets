using System;

namespace GlassDesk
{
    /// <summary>
    /// Fixed-capacity circular ring buffer storing the latest 60 seconds/samples of CPU, GPU, RAM, and VRAM utilization.
    /// Zero per-push heap allocations — guarantees strictly bounded memory footprint.
    /// </summary>
    public sealed class MetricsHistory
    {
        public const int DefaultCapacity = 60;

        private readonly object _lock = new object();
        private readonly int _capacity;
        private readonly double[] _cpu;
        private readonly double[] _gpu;
        private readonly double[] _mem;
        private readonly double[] _vram;
        private int _head; // Next write index
        private int _count;

        public int Capacity { get { return _capacity; } }

        public int Count
        {
            get { lock (_lock) { return _count; } }
        }

        public MetricsHistory()
            : this(DefaultCapacity)
        {
        }

        public MetricsHistory(int capacity)
        {
            _capacity = Math.Max(4, Math.Min(600, capacity));
            _cpu = new double[_capacity];
            _gpu = new double[_capacity];
            _mem = new double[_capacity];
            _vram = new double[_capacity];
            _head = 0;
            _count = 0;
        }

        public void Push(double cpuPct, double gpuPct, double memPct, double vramPct)
        {
            lock (_lock)
            {
                _cpu[_head] = ClampMetric(cpuPct);
                _gpu[_head] = ClampMetric(gpuPct);
                _mem[_head] = ClampMetric(memPct);
                _vram[_head] = ClampMetric(vramPct);
                _head = (_head + 1) % _capacity;
                if (_count < _capacity) _count++;
            }
        }

        /// <summary>
        /// Copies samples in chronological order (oldest -> newest) into caller-provided buffers (zero heap allocation).
        /// Returns the number of valid samples copied.
        /// </summary>
        public int CopyChronological(double[] cpuDst, double[] gpuDst, double[] memDst, double[] vramDst)
        {
            lock (_lock)
            {
                if (_count == 0) return 0;
                int limit = _count;
                if (cpuDst != null && cpuDst.Length < limit) limit = cpuDst.Length;
                if (gpuDst != null && gpuDst.Length < limit) limit = gpuDst.Length;
                if (memDst != null && memDst.Length < limit) limit = memDst.Length;
                if (vramDst != null && vramDst.Length < limit) limit = vramDst.Length;

                int start = (_head - limit + _capacity) % _capacity;
                for (int i = 0; i < limit; i++)
                {
                    int idx = (start + i) % _capacity;
                    if (cpuDst != null) cpuDst[i] = _cpu[idx];
                    if (gpuDst != null) gpuDst[i] = _gpu[idx];
                    if (memDst != null) memDst[i] = _mem[idx];
                    if (vramDst != null) vramDst[i] = _vram[idx];
                }
                return limit;
            }
        }

        public void Clear()
        {
            lock (_lock)
            {
                _head = 0;
                _count = 0;
                Array.Clear(_cpu, 0, _capacity);
                Array.Clear(_gpu, 0, _capacity);
                Array.Clear(_mem, 0, _capacity);
                Array.Clear(_vram, 0, _capacity);
            }
        }

        private static double ClampMetric(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v) || v < 0.0) return -1.0;
            if (v > 100.0) return 100.0;
            return v;
        }
    }
}
