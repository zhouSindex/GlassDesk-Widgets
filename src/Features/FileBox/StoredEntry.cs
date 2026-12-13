using System;

namespace GlassDesk
{
    internal class StoredEntry
    {
        public string FullPath { get; set; }
        public string Name { get; set; }
        public bool IsDirectory { get; set; }
        public DateTime LastWriteTime { get; set; }
        public long FileSize { get; set; }
    }
}
