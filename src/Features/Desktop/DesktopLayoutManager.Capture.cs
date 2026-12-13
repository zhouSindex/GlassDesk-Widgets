using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using Forms = System.Windows.Forms;

namespace GlassDesk
{
    public static partial class DesktopLayoutManager
    {
        #region Capture & Snapshot Merging

        private static List<LiveDesktopIcon> CaptureLiveIconsAny(out int cellW, out int cellH, out bool usedCom)
        {
            cellW = 76;
            cellH = 98;
            usedCom = false;
            using (ComDesktopView view = TryAcquireDesktopView())
            {
                if (view != null)
                {
                    List<LiveDesktopIcon> comIcons = EnumerateComIcons(view, out cellW, out cellH);
                    if (comIcons.Count > 0)
                    {
                        // Caller only needs metadata/coords; free PIDLs immediately
                        for (int i = 0; i < comIcons.Count; i++)
                        {
                            if (comIcons[i].Pidl != IntPtr.Zero)
                            {
                                Marshal.FreeCoTaskMem(comIcons[i].Pidl);
                                comIcons[i].Pidl = IntPtr.Zero;
                            }
                        }
                        usedCom = true;
                        return comIcons;
                    }
                    FreeLiveIcons(comIcons);
                }
            }

            IntPtr lv = GetDesktopListViewHandle();
            return EnumerateListViewIcons(lv, out cellW, out cellH);
        }

        private static void AssignColumnMajorOrder(List<DesktopIconRecord> entries, int cellW)
        {
            if (entries == null || entries.Count == 0) return;
            int colSnap = Math.Max(32, cellW / 2);
            List<DesktopIconRecord> sorted = new List<DesktopIconRecord>(entries);
            sorted.Sort(delegate(DesktopIconRecord a, DesktopIconRecord b)
            {
                int colA = (int)Math.Round((double)a.X / colSnap);
                int colB = (int)Math.Round((double)b.X / colSnap);
                if (Math.Abs(a.X - b.X) <= colSnap) colA = colB;
                int cmpCol = colA.CompareTo(colB);
                if (cmpCol != 0) return cmpCol;
                int cmpY = a.Y.CompareTo(b.Y);
                if (cmpY != 0) return cmpY;
                return a.X.CompareTo(b.X);
            });
            for (int i = 0; i < sorted.Count; i++)
            {
                sorted[i].OrderIndex = i;
            }
        }

        private static DesktopIconRecord FindRecordForLive(DesktopLayoutSnapshot snap, LiveDesktopIcon live)
        {
            if (snap == null || snap.Entries == null || live == null) return null;
            // 1. Exact full parsing path (distinguishes CLSIDs, user vs public desktop)
            if (!string.IsNullOrEmpty(live.ParsingPath))
            {
                for (int i = 0; i < snap.Entries.Count; i++)
                {
                    if (string.Equals(snap.Entries[i].ParsingPath, live.ParsingPath, StringComparison.OrdinalIgnoreCase))
                        return snap.Entries[i];
                }
            }
            // 2. Exact filename with extension (survives Public Desktop -> User Desktop fallback!)
            if (!string.IsNullOrEmpty(live.FileName))
            {
                for (int i = 0; i < snap.Entries.Count; i++)
                {
                    if (string.Equals(snap.Entries[i].FileName, live.FileName, StringComparison.OrdinalIgnoreCase))
                        return snap.Entries[i];
                }
            }
            // 3. Exact display name
            if (!string.IsNullOrEmpty(live.DisplayName))
            {
                for (int i = 0; i < snap.Entries.Count; i++)
                {
                    DesktopIconRecord r = snap.Entries[i];
                    if (string.Equals(r.DisplayName, live.DisplayName, StringComparison.OrdinalIgnoreCase))
                        return r;
                    if (!string.IsNullOrEmpty(r.FileName))
                    {
                        string noExt = Path.GetFileNameWithoutExtension(r.FileName);
                        if (string.Equals(noExt, live.DisplayName, StringComparison.OrdinalIgnoreCase))
                            return r;
                    }
                }
            }
            return null;
        }

        public static DesktopIconRecord FindRecordForDockItem(DesktopLayoutSnapshot snap, DockItemConfig item)
        {
            if (snap == null || snap.Entries == null || item == null || !item.IsFileSystem) return null;
            string origPath = item.OriginalDesktopPath ?? "";
            string origFile = !string.IsNullOrEmpty(origPath) ? Path.GetFileName(origPath) : "";
            string managedFile = !string.IsNullOrEmpty(item.Path) ? Path.GetFileName(item.Path) : "";
            string cleanName = item.Name ?? "";

            // 1. Exact original desktop path
            if (!string.IsNullOrEmpty(origPath))
            {
                for (int i = 0; i < snap.Entries.Count; i++)
                {
                    if (string.Equals(snap.Entries[i].ParsingPath, origPath, StringComparison.OrdinalIgnoreCase))
                        return snap.Entries[i];
                }
            }
            // 2. Exact filename (e.g. Antigravity.lnk or ksolaunch.exe.lnk)
            for (int i = 0; i < snap.Entries.Count; i++)
            {
                string rf = snap.Entries[i].FileName;
                if (string.IsNullOrEmpty(rf)) continue;
                if ((!string.IsNullOrEmpty(origFile) && string.Equals(rf, origFile, StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrEmpty(managedFile) && string.Equals(rf, managedFile, StringComparison.OrdinalIgnoreCase)))
                {
                    return snap.Entries[i];
                }
            }
            // 3. Display name or basename
            for (int i = 0; i < snap.Entries.Count; i++)
            {
                DesktopIconRecord r = snap.Entries[i];
                if (!string.IsNullOrEmpty(cleanName) &&
                    (string.Equals(r.DisplayName, cleanName, StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(r.DisplayName, cleanName + ".exe", StringComparison.OrdinalIgnoreCase)))
                {
                    return r;
                }
                if (!string.IsNullOrEmpty(origFile))
                {
                    string noExt = Path.GetFileNameWithoutExtension(origFile);
                    if (string.Equals(r.DisplayName, noExt, StringComparison.OrdinalIgnoreCase)) return r;
                }
                if (!string.IsNullOrEmpty(managedFile))
                {
                    string noExt = Path.GetFileNameWithoutExtension(managedFile);
                    if (string.Equals(r.DisplayName, noExt, StringComparison.OrdinalIgnoreCase)) return r;
                }
            }
            return null;
        }

        private static bool MatchesLiveToDockItem(LiveDesktopIcon live, DockItemConfig item, string actualRestoredPath)
        {
            if (live == null || item == null) return false;
            if (!string.IsNullOrEmpty(actualRestoredPath) && !string.IsNullOrEmpty(live.ParsingPath))
            {
                if (string.Equals(live.ParsingPath, actualRestoredPath, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            if (!string.IsNullOrEmpty(item.OriginalDesktopPath) && !string.IsNullOrEmpty(live.ParsingPath))
            {
                if (string.Equals(live.ParsingPath, item.OriginalDesktopPath, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            string targetFile = !string.IsNullOrEmpty(actualRestoredPath)
                ? Path.GetFileName(actualRestoredPath)
                : (!string.IsNullOrEmpty(item.Path) ? Path.GetFileName(item.Path) : "");
            string origFile = !string.IsNullOrEmpty(item.OriginalDesktopPath) ? Path.GetFileName(item.OriginalDesktopPath) : "";
            if (!string.IsNullOrEmpty(live.FileName))
            {
                if ((!string.IsNullOrEmpty(targetFile) && string.Equals(live.FileName, targetFile, StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrEmpty(origFile) && string.Equals(live.FileName, origFile, StringComparison.OrdinalIgnoreCase)))
                {
                    return true;
                }
            }
            if (!string.IsNullOrEmpty(live.DisplayName))
            {
                if (!string.IsNullOrEmpty(item.Name) &&
                    (string.Equals(live.DisplayName, item.Name, StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(live.DisplayName, item.Name + ".exe", StringComparison.OrdinalIgnoreCase)))
                {
                    return true;
                }
                if (!string.IsNullOrEmpty(targetFile))
                {
                    string noExt = Path.GetFileNameWithoutExtension(targetFile);
                    if (string.Equals(live.DisplayName, noExt, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(live.DisplayName, targetFile, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
                if (!string.IsNullOrEmpty(origFile))
                {
                    string noExt = Path.GetFileNameWithoutExtension(origFile);
                    if (string.Equals(live.DisplayName, noExt, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary>
        /// Captures the full live desktop icon layout and merges into desktop_layout.json.
        /// When forcePinAll is false (automatic startup capture), existing pinned coordinates
        /// are NEVER overwritten by synthetic fallback slots or unchanged positions.
        /// </summary>
        public static DesktopLayoutSnapshot CaptureAndMergeSnapshot(bool forcePinAll, out int liveCount)
        {
            DesktopLayoutSnapshot snap = LoadSnapshot();
            int cellW, cellH;
            bool usedCom;
            List<LiveDesktopIcon> live = CaptureLiveIconsAny(out cellW, out cellH, out usedCom);
            liveCount = live.Count;
            if (live.Count == 0) return snap;

            snap.CellW = cellW;
            snap.CellH = cellH;
            snap.ScreenWidth = Forms.Screen.PrimaryScreen.WorkingArea.Width;
            snap.ScreenHeight = Forms.Screen.PrimaryScreen.WorkingArea.Height;
            snap.CapturedAtUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

            for (int i = 0; i < live.Count; i++)
            {
                LiveDesktopIcon ic = live[i];
                DesktopIconRecord rec = FindRecordForLive(snap, ic);
                if (rec == null)
                {
                    rec = new DesktopIconRecord();
                    rec.ParsingPath = ic.ParsingPath;
                    rec.FileName = ic.FileName;
                    rec.DisplayName = ic.DisplayName;
                    rec.X = ic.X;
                    rec.Y = ic.Y;
                    rec.IsPinnedOriginal = true;
                    rec.WasSyntheticFallback = false;
                    snap.Entries.Add(rec);
                }
                else
                {
                    // Refresh richer path metadata if COM provided it
                    if (!string.IsNullOrEmpty(ic.ParsingPath)) rec.ParsingPath = ic.ParsingPath;
                    if (!string.IsNullOrEmpty(ic.FileName)) rec.FileName = ic.FileName;
                    if (!string.IsNullOrEmpty(ic.DisplayName)) rec.DisplayName = ic.DisplayName;

                    if (forcePinAll)
                    {
                        rec.X = ic.X;
                        rec.Y = ic.Y;
                        rec.IsPinnedOriginal = true;
                        rec.WasSyntheticFallback = false;
                    }
                    else if (rec.WasSyntheticFallback)
                    {
                        // Only promote synthetic fallback to pinned if user moved it intentionally (>18px)
                        if (Math.Abs(ic.X - rec.LastSyntheticX) > 18 || Math.Abs(ic.Y - rec.LastSyntheticY) > 18)
                        {
                            rec.X = ic.X;
                            rec.Y = ic.Y;
                            rec.IsPinnedOriginal = true;
                            rec.WasSyntheticFallback = false;
                        }
                    }
                    else if (!rec.IsPinnedOriginal)
                    {
                        rec.X = ic.X;
                        rec.Y = ic.Y;
                        rec.IsPinnedOriginal = true;
                    }
                    else
                    {
                        // User intentionally rearranged desktop while GlassDesk was closed: update if moved cleanly
                        // (Wait: only if coordinate is inside visible work area so off-screen glitches never overwrite!)
                        if (ic.X >= -16 && ic.Y >= -16 &&
                            ic.X <= snap.ScreenWidth * 2 && ic.Y <= snap.ScreenHeight * 2)
                        {
                            // Preserve exact original coordinate unless moved to a distinctly different cell
                            if (Math.Abs(ic.X - rec.X) > 20 || Math.Abs(ic.Y - rec.Y) > 20)
                            {
                                rec.X = ic.X;
                                rec.Y = ic.Y;
                            }
                        }
                    }
                }
            }

            AssignColumnMajorOrder(snap.Entries, cellW);
            return SaveSnapshot(snap) ? snap : null;
        }

        public static void SyncDockItemsFromSnapshot(GlassDeskConfig cfg, DesktopLayoutSnapshot snap)
        {
            if (cfg == null || cfg.Docks == null || snap == null) return;
            for (int d = 0; d < cfg.Docks.Count; d++)
            {
                List<DockItemConfig> items = cfg.Docks[d].Items;
                if (items == null) continue;
                for (int i = 0; i < items.Count; i++)
                {
                    DockItemConfig it = items[i];
                    DesktopIconRecord rec = FindRecordForDockItem(snap, it);
                    if (rec != null && rec.IsPinnedOriginal)
                    {
                        it.OrigDesktopX = rec.X;
                        it.OrigDesktopY = rec.Y;
                        it.HasOrigPos = true;
                        if (string.IsNullOrEmpty(it.OriginalDesktopPath) &&
                            !string.IsNullOrEmpty(rec.ParsingPath) &&
                            rec.ParsingPath.IndexOf('\\') >= 0)
                        {
                            it.OriginalDesktopPath = rec.ParsingPath;
                        }
                    }
                }
            }
        }

        #endregion
    }
}
