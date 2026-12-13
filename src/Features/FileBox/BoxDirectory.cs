using System;
using System.Collections.Generic;
using System.IO;

namespace GlassDesk
{
    internal static class BoxDirectory
    {
        internal static List<StoredEntry> Scan(string path, string mode, Func<bool> stale)
        {
            var list = new List<StoredEntry>();
            foreach (var info in new DirectoryInfo(path).EnumerateFileSystemInfos())
            {
                if (stale()) return null;
                try
                {
                    if ((info.Attributes & FileAttributes.Hidden) != 0) continue;
                    var file = info as FileInfo;
                    if (file != null && string.Equals(info.Name, "desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    list.Add(new StoredEntry { FullPath = info.FullName, Name = info.Name, IsDirectory = file == null,
                        LastWriteTime = info.LastWriteTime, FileSize = file == null ? 0 : file.Length });
                }
                catch (FileNotFoundException) { continue; }
                catch (DirectoryNotFoundException) { continue; }
            }
            if (!Directory.Exists(path)) throw new DirectoryNotFoundException(path);
            list.Sort(delegate(StoredEntry a, StoredEntry b) { return Compare(a, b, mode); });
            return list;
        }

        internal static List<StoredEntry> Patch(string root, string mode, List<StoredEntry> previous, string[] changes, Func<bool> stale)
        {
            if (changes == null || !Directory.Exists(root)) return Scan(root, mode, stale);
            var keys = new HashSet<string>(changes, StringComparer.OrdinalIgnoreCase);
            var added = new List<StoredEntry>();
            foreach (string path in keys)
            {
                if (stale()) return null;
                if (!string.Equals(Path.GetDirectoryName(path),root.TrimEnd(Path.DirectorySeparatorChar),StringComparison.OrdinalIgnoreCase))
                    return Scan(root,mode,stale);
                try
                {
                    var flags = File.GetAttributes(path);
                    if ((flags & FileAttributes.Hidden) != 0) continue;
                    bool dir = (flags & FileAttributes.Directory) != 0;
                    if (!dir && string.Equals(Path.GetFileName(path), "desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    FileSystemInfo info = dir ? (FileSystemInfo)new DirectoryInfo(path) : new FileInfo(path);
                    added.Add(new StoredEntry { FullPath = info.FullName, Name = info.Name, IsDirectory = dir,
                        LastWriteTime = info.LastWriteTime, FileSize = dir ? 0 : ((FileInfo)info).Length });
                }
                catch (FileNotFoundException) { }
                catch (DirectoryNotFoundException) { return Scan(root,mode,stale); }
            }
            added.Sort(delegate(StoredEntry a,StoredEntry b) { return Compare(a,b,mode); });
            var result = new List<StoredEntry>(previous.Count+added.Count);
            int i=0;
            foreach (StoredEntry e in previous)
            {
                if (keys.Contains(e.FullPath)) continue;
                while (i<added.Count && Compare(added[i],e,mode)<0) result.Add(added[i++]);
                result.Add(e);
            }
            while (i<added.Count) result.Add(added[i++]);
            return result;
        }

        internal static int Compare(StoredEntry a, StoredEntry b, string mode)
        {
            if (mode != "recent" && a.IsDirectory != b.IsDirectory) return a.IsDirectory ? -1 : 1;
            int n = 0;
            if (mode == "size_desc") n = b.FileSize.CompareTo(a.FileSize);
            else if (mode == "type") n = StringComparer.OrdinalIgnoreCase.Compare(Path.GetExtension(a.Name), Path.GetExtension(b.Name));
            else if (mode != "name" && mode != "name_asc") n = b.LastWriteTime.CompareTo(a.LastWriteTime);
            if (n == 0) n = StringComparer.CurrentCultureIgnoreCase.Compare(a.Name, b.Name);
            return n == 0 ? StringComparer.Ordinal.Compare(a.FullPath, b.FullPath) : n;
        }
    }
}
