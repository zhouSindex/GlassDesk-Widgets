using System.Collections.Generic;

namespace GlassDesk
{
    // Updated only when the underlying group changes. Keep List.IndexOf first-match semantics.
    public sealed class DockOrderIndex
    {
        private readonly Dictionary<DockItemConfig, int> positions = new Dictionary<DockItemConfig, int>();
        public void Reset(List<DockItemConfig> items)
        {
            positions.Clear();
            for (int i = 0; i < items.Count; ++i)
            {
                DockItemConfig item = items[i];
                if (item != null && !positions.ContainsKey(item)) positions.Add(item, i);
            }
        }
        public int Find(DockItemConfig item)
        {
            int index;
            return item != null && positions.TryGetValue(item, out index) ? index : -1;
        }
    }
}
