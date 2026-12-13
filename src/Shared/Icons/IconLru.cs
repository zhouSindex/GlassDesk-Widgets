using System;
using System.Collections.Generic;
using System.Windows.Media.Imaging;

namespace GlassDesk
{
    internal sealed class IconLru
    {
        private class Entry
        {
            public string Key;
            public BitmapSource Image;
            public long Cost;
        }
        private readonly LinkedList<Entry> order = new LinkedList<Entry>();
        private readonly Dictionary<string, LinkedListNode<Entry>> index =
            new Dictionary<string, LinkedListNode<Entry>>(StringComparer.OrdinalIgnoreCase);
        private readonly long budget;
        internal long Bytes { get; private set; }
        internal int Hits { get; private set; }
        internal int Misses { get; private set; }
        internal IconLru(long budgetBytes) { budget = budgetBytes; }
        internal BitmapSource Get(string key)
        {
            LinkedListNode<Entry> node;
            if (!index.TryGetValue(key, out node)) { Misses++; return null; }
            Hits++;
            order.Remove(node);
            order.AddFirst(node);
            return node.Value.Image;
        }
        private void Remove(LinkedListNode<Entry> node)
        {
            order.Remove(node);
            index.Remove(node.Value.Key);
            Bytes -= node.Value.Cost;
        }
        internal void Add(string key, BitmapSource image)
        {
            if (image == null || !image.IsFrozen) return;
            long cost = 256L + (long)image.PixelWidth * image.PixelHeight * Math.Max(4, (image.Format.BitsPerPixel + 7) / 8);
            if (cost > budget) return;
            LinkedListNode<Entry> old;
            if (index.TryGetValue(key, out old)) Remove(old);
            while (Bytes + cost > budget) Remove(order.Last);
            index[key] = order.AddFirst(new Entry { Key = key, Image = image, Cost = cost });
            Bytes += cost;
        }
        internal void Clear() { index.Clear(); order.Clear(); Bytes = 0; }
    }
}
