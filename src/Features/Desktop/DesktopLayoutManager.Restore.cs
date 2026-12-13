using System;
using System.Collections.Generic;
using System.Threading;
using Forms = System.Windows.Forms;

namespace GlassDesk
{
    public static partial class DesktopLayoutManager
    {
        #region Strict Atomic Desktop Layout Restoration

        // Attribute-only imports keep the same desktop file. Use exact parsing paths and
        // never change Explorer's arrange/snap settings, move unrelated icons or flush
        // the global icon cache for these operations.
        internal static void UpdateShortcutPositions(List<DockItemConfig> items, bool restore)
        {
            if (UserDesktopOverride != null || items == null || items.Count == 0) return;
            try
            {
                var byPath = new Dictionary<string, DockItemConfig>(StringComparer.OrdinalIgnoreCase);
                foreach (var item in items)
                    if (!string.IsNullOrEmpty(item.OriginalDesktopPath) && (!restore || item.HasOrigPos))
                        byPath[item.OriginalDesktopPath] = item;
                if (byPath.Count == 0) return;
                if (restore) NotifyPath(SHCNE_UPDATEDIR, SHCNF_PATHW | SHCNF_FLUSH, GetLiveUserDesktop());
                using (var view = TryAcquireDesktopView())
                {
                    if (view == null || view.FolderView == null) return;
                    uint flags;
                    if (restore && (view.FolderView2 == null || view.FolderView2.GetCurrentFolderFlags(out flags) != 0
                        || (flags & FWF_AUTOARRANGE) != 0)) return;
                    int width, height;
                    var live = EnumerateComIcons(view, out width, out height);
                    try
                    {
                        var handles = new List<IntPtr>();
                        var points = new List<POINT>();
                        foreach (var icon in live)
                        {
                            DockItemConfig item;
                            if (!byPath.TryGetValue(icon.ParsingPath, out item)) continue;
                            if (!restore)
                            {
                                item.HasOrigPos = true;
                                item.OrigDesktopX = icon.X;
                                item.OrigDesktopY = icon.Y;
                                continue;
                            }
                            int x, y;
                            ComputeClampedDesktopPosition(item.OrigDesktopX, item.OrigDesktopY, out x, out y);
                            if (icon.X == x && icon.Y == y) continue;
                            bool occupied = live.Exists(delegate(LiveDesktopIcon other)
                            {
                                return other != icon && Math.Abs(other.X - x) < width / 2 && Math.Abs(other.Y - y) < height / 2;
                            });
                            if (occupied) continue;
                            handles.Add(icon.Pidl);
                            points.Add(new POINT { X = x, Y = y });
                        }
                        if (handles.Count > 0)
                            view.FolderView.SelectAndPositionItems((uint)handles.Count, handles.ToArray(), points.ToArray(), SVSI_POSITIONITEM);
                    }
                    finally { FreeLiveIcons(live); }
                }
            }
            catch (Exception ex) { AppLog.Swallow(ex, "Shortcut.Positions"); }
        }

        public static void RestoreDesktopLayoutStrict(List<DockItemConfig> restoredItems, List<string> actualRestoredPaths)
        {
            if (restoredItems == null || restoredItems.Count == 0) return;
            if (restoredItems.TrueForAll(delegate(DockItemConfig it)
                { return it != null && !it.CreatedOnLastRestore && it.RestoreStatus == "restored"; }))
            {
                UpdateShortcutPositions(restoredItems, true);
                return;
            }

            DesktopLayoutSnapshot snap = LoadSnapshot();
            NotifyFilesCreated(actualRestoredPaths);

            // Try official Windows Shell IFolderView2 COM API first (exact parsing path + atomic batch + Win11 IconLayouts aware!)
            bool comOk = TryRestoreViaCom(snap, restoredItems, actualRestoredPaths);
            if (!comOk)
            {
                // Fallback to SysListView32 direct placement (NO off-screen screenW+500 eviction!)
                RestoreViaListViewFallback(snap, restoredItems, actualRestoredPaths);
            }

            SaveSnapshot(snap);
        }

        private static bool TryRestoreViaCom(DesktopLayoutSnapshot snap, List<DockItemConfig> restoredItems, List<string> actualRestoredPaths)
        {
            using (ComDesktopView view = TryAcquireDesktopView())
            {
                if (view == null || view.FolderView == null) return false;

                int cellW = snap.CellW, cellH = snap.CellH;
                List<LiveDesktopIcon> live = null;
                int lastFound = -1;
                int stableTicks = 0;

                // Poll Explorer cleanly until all restored files are registered in Desktop ShellView
                for (int attempt = 0; attempt < 30; attempt++)
                {
                    Thread.Sleep(attempt == 0 ? 200 : 120);
                    FreeLiveIcons(live);
                    live = EnumerateComIcons(view, out cellW, out cellH);

                    int found = CountFoundRestored(live, restoredItems, actualRestoredPaths);
                    if (found >= restoredItems.Count)
                    {
                        Thread.Sleep(180);
                        FreeLiveIcons(live);
                        live = EnumerateComIcons(view, out cellW, out cellH);
                        break;
                    }
                    if (found == lastFound && found > 0)
                    {
                        stableTicks++;
                        if (stableTicks >= 7) break;
                    }
                    else
                    {
                        lastFound = found;
                        stableTicks = 0;
                    }
                }

                if (live == null || live.Count == 0)
                {
                    FreeLiveIcons(live);
                    return false;
                }

                // Disable Windows "Auto Arrange Icons" if enabled so exact coordinates lock strictly (per user preference)
                bool hadSnapToGrid = false;
                if (view.FolderView2 != null)
                {
                    uint curFlags;
                    if (view.FolderView2.GetCurrentFolderFlags(out curFlags) == 0)
                    {
                        hadSnapToGrid = (curFlags & FWF_SNAPTOGRID) != 0;
                        if ((curFlags & FWF_AUTOARRANGE) != 0)
                        {
                            view.FolderView2.SetCurrentFolderFlags(FWF_AUTOARRANGE, 0);
                        }
                        if (hadSnapToGrid)
                        {
                            view.FolderView2.SetCurrentFolderFlags(FWF_SNAPTOGRID, 0);
                        }
                    }
                }

                try
                {
                    // Pass 1: Atomic single-call positioning of ALL desktop icons (zero off-screen eviction, zero collision bounce!)
                    ApplyComBatchPositions(view, snap, live, restoredItems, actualRestoredPaths, cellW, cellH, true);

                    // Flush Shell icon cache so zero blank white icons remain (even without pressing F5!)
                    Thread.Sleep(120);
                    RefreshRestoredShortcutIcons(actualRestoredPaths);

                    // Pass 2: Verify & re-assert if SHCNE_ASSOCCHANGED / ie4uinit nudged any icon by >4px
                    Thread.Sleep(260);
                    FreeLiveIcons(live);
                    live = EnumerateComIcons(view, out cellW, out cellH);
                    if (live.Count > 0 && HasAnyDrift(snap, live, restoredItems, actualRestoredPaths, 4))
                    {
                        ApplyComBatchPositions(view, snap, live, restoredItems, actualRestoredPaths, cellW, cellH, false);
                    }

                    // Restore Snap-to-Grid cleanly if it was originally enabled
                    if (hadSnapToGrid && view.FolderView2 != null)
                    {
                        view.FolderView2.SetCurrentFolderFlags(FWF_SNAPTOGRID, FWF_SNAPTOGRID);
                        Thread.Sleep(140);
                        FreeLiveIcons(live);
                        live = EnumerateComIcons(view, out cellW, out cellH);
                        // If re-enabling snap-to-grid caused a major slot jump (e.g. off-grid saved coords), restore exact coordinates
                        if (live.Count > 0 && HasAnyDrift(snap, live, restoredItems, actualRestoredPaths, Math.Max(22, cellW / 2)))
                        {
                            view.FolderView2.SetCurrentFolderFlags(FWF_SNAPTOGRID, 0);
                            ApplyComBatchPositions(view, snap, live, restoredItems, actualRestoredPaths, cellW, cellH, false);
                        }
                    }

                    IntPtr lv = GetDesktopListViewHandle();
                    if (lv != IntPtr.Zero)
                    {
                        int cnt = SendMessage(lv, LVM_GETITEMCOUNT, IntPtr.Zero, IntPtr.Zero).ToInt32();
                        if (cnt > 0) SendMessage(lv, LVM_REDRAWITEMS, IntPtr.Zero, new IntPtr(cnt - 1));
                        InvalidateRect(lv, IntPtr.Zero, true);
                        UpdateWindow(lv);
                    }
                    return true;
                }
                finally
                {
                    FreeLiveIcons(live);
                }
            }
        }

        private static void ApplyComBatchPositions(
            ComDesktopView view,
            DesktopLayoutSnapshot snap,
            List<LiveDesktopIcon> live,
            List<DockItemConfig> restoredItems,
            List<string> actualRestoredPaths,
            int cellW,
            int cellH,
            bool recordSynthetic)
        {
            List<POINT> targets = ComputeAllTargetPositions(snap, live, restoredItems, actualRestoredPaths, cellW, cellH, recordSynthetic);
            int n = live.Count;
            if (n <= 0 || targets.Count != n) return;

            IntPtr[] pidls = new IntPtr[n];
            POINT[] pts = new POINT[n];
            for (int i = 0; i < n; i++)
            {
                pidls[i] = live[i].Pidl;
                pts[i] = targets[i];
            }

            // SVSI_POSITIONITEM moves every desktop icon in ONE atomic ShellView transaction!
            view.FolderView.SelectAndPositionItems((uint)n, pidls, pts, SVSI_POSITIONITEM | SVSI_DESELECT);
        }

        private static void RestoreViaListViewFallback(DesktopLayoutSnapshot snap, List<DockItemConfig> restoredItems, List<string> actualRestoredPaths)
        {
            IntPtr lv = GetDesktopListViewHandle();
            if (lv == IntPtr.Zero)
            {
                RefreshRestoredShortcutIcons(actualRestoredPaths);
                return;
            }

            int cellW = snap.CellW, cellH = snap.CellH;
            List<LiveDesktopIcon> live = null;
            int lastFound = -1;
            int stableTicks = 0;

            for (int attempt = 0; attempt < 26; attempt++)
            {
                Thread.Sleep(attempt == 0 ? 220 : 120);
                live = EnumerateListViewIcons(lv, out cellW, out cellH);
                int found = CountFoundRestored(live, restoredItems, actualRestoredPaths);
                if (found >= restoredItems.Count)
                {
                    Thread.Sleep(180);
                    live = EnumerateListViewIcons(lv, out cellW, out cellH);
                    break;
                }
                if (found == lastFound && found > 0)
                {
                    stableTicks++;
                    if (stableTicks >= 6) break;
                }
                else
                {
                    lastFound = found;
                    stableTicks = 0;
                }
            }

            if (live == null || live.Count == 0)
            {
                RefreshRestoredShortcutIcons(actualRestoredPaths);
                return;
            }

            // Disable LVS_AUTOARRANGE if enabled
            int style = NativeMethods.GetWindowLong(lv, GWL_STYLE);
            if ((style & LVS_AUTOARRANGE) != 0)
            {
                NativeMethods.SetWindowLong(lv, GWL_STYLE, style & ~LVS_AUTOARRANGE);
            }

            int origEx = SendMessage(lv, LVM_GETEXTENDEDLISTVIEWSTYLE, IntPtr.Zero, IntPtr.Zero).ToInt32();
            bool hadSnap = (origEx & LVS_EX_SNAPTOGRID) != 0;
            if (hadSnap)
            {
                SendMessage(lv, LVM_SETEXTENDEDLISTVIEWSTYLE, new IntPtr(LVS_EX_SNAPTOGRID), IntPtr.Zero);
            }

            try
            {
                // Direct placement with snap-to-grid disabled (NO off-screen screenW+500 eviction!)
                WriteListViewBatchPositions(lv, snap, live, restoredItems, actualRestoredPaths, cellW, cellH, true);

                Thread.Sleep(120);
                RefreshRestoredShortcutIcons(actualRestoredPaths);

                Thread.Sleep(260);
                live = EnumerateListViewIcons(lv, out cellW, out cellH);
                if (live.Count > 0 && HasAnyDrift(snap, live, restoredItems, actualRestoredPaths, 4))
                {
                    WriteListViewBatchPositions(lv, snap, live, restoredItems, actualRestoredPaths, cellW, cellH, false);
                }

                if (hadSnap)
                {
                    SendMessage(lv, LVM_SETEXTENDEDLISTVIEWSTYLE, new IntPtr(LVS_EX_SNAPTOGRID), new IntPtr(LVS_EX_SNAPTOGRID));
                    Thread.Sleep(140);
                    live = EnumerateListViewIcons(lv, out cellW, out cellH);
                    if (live.Count > 0 && HasAnyDrift(snap, live, restoredItems, actualRestoredPaths, Math.Max(22, cellW / 2)))
                    {
                        SendMessage(lv, LVM_SETEXTENDEDLISTVIEWSTYLE, new IntPtr(LVS_EX_SNAPTOGRID), IntPtr.Zero);
                        WriteListViewBatchPositions(lv, snap, live, restoredItems, actualRestoredPaths, cellW, cellH, false);
                    }
                }

                SendMessage(lv, LVM_REDRAWITEMS, IntPtr.Zero, new IntPtr(Math.Max(0, live.Count - 1)));
                InvalidateRect(lv, IntPtr.Zero, true);
                UpdateWindow(lv);
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }
        }

        private static void WriteListViewBatchPositions(
            IntPtr lv,
            DesktopLayoutSnapshot snap,
            List<LiveDesktopIcon> live,
            List<DockItemConfig> restoredItems,
            List<string> actualRestoredPaths,
            int cellW,
            int cellH,
            bool recordSynthetic)
        {
            List<POINT> targets = ComputeAllTargetPositions(snap, live, restoredItems, actualRestoredPaths, cellW, cellH, recordSynthetic);
            if (targets.Count != live.Count) return;

            uint pid;
            GetWindowThreadProcessId(lv, out pid);
            IntPtr hProc = OpenProcess(PROCESS_VM_OPERATION | PROCESS_VM_WRITE, false, pid);
            if (hProc == IntPtr.Zero) return;

            IntPtr remotePt = IntPtr.Zero;
            try
            {
                remotePt = VirtualAllocEx(hProc, IntPtr.Zero, new IntPtr(16), MEM_COMMIT, PAGE_READWRITE);
                if (remotePt == IntPtr.Zero) return;
                byte[] buf = new byte[8];
                for (int i = 0; i < live.Count; i++)
                {
                    Array.Copy(BitConverter.GetBytes(targets[i].X), 0, buf, 0, 4);
                    Array.Copy(BitConverter.GetBytes(targets[i].Y), 0, buf, 4, 4);
                    IntPtr wr;
                    WriteProcessMemory(hProc, remotePt, buf, new IntPtr(8), out wr);
                    SendMessage(lv, LVM_SETITEMPOSITION32, new IntPtr(live[i].ListViewIndex), remotePt);
                }
            }
            finally
            {
                if (remotePt != IntPtr.Zero) VirtualFreeEx(hProc, remotePt, IntPtr.Zero, MEM_RELEASE);
                CloseHandle(hProc);
            }
        }

        private static int CountFoundRestored(List<LiveDesktopIcon> live, List<DockItemConfig> restoredItems, List<string> actualRestoredPaths)
        {
            if (live == null || restoredItems == null) return 0;
            int found = 0;
            for (int r = 0; r < restoredItems.Count; r++)
            {
                string ap = (actualRestoredPaths != null && r < actualRestoredPaths.Count) ? actualRestoredPaths[r] : null;
                for (int i = 0; i < live.Count; i++)
                {
                    if (MatchesLiveToDockItem(live[i], restoredItems[r], ap))
                    {
                        found++;
                        break;
                    }
                }
            }
            return found;
        }

        private static bool ResolveExactSavedCoord(
            DesktopLayoutSnapshot snap,
            LiveDesktopIcon live,
            DockItemConfig matchedDockItem,
            out int x,
            out int y,
            out int orderIndex)
        {
            x = 0;
            y = 0;
            orderIndex = int.MaxValue;

            DesktopIconRecord rec = FindRecordForLive(snap, live);
            if (rec == null && matchedDockItem != null)
            {
                rec = FindRecordForDockItem(snap, matchedDockItem);
            }
            if (rec != null && rec.IsPinnedOriginal)
            {
                x = rec.X;
                y = rec.Y;
                orderIndex = rec.OrderIndex;
                return true;
            }
            if (matchedDockItem != null && matchedDockItem.HasOrigPos)
            {
                x = matchedDockItem.OrigDesktopX;
                y = matchedDockItem.OrigDesktopY;
                orderIndex = int.MaxValue - 1;
                return true;
            }
            return false;
        }

        private static bool HasAnyDrift(
            DesktopLayoutSnapshot snap,
            List<LiveDesktopIcon> live,
            List<DockItemConfig> restoredItems,
            List<string> actualRestoredPaths,
            int tolerancePx)
        {
            System.Drawing.Rectangle wa = Forms.Screen.PrimaryScreen.WorkingArea;
            for (int i = 0; i < live.Count; i++)
            {
                DockItemConfig matched = FindMatchedDockItem(live[i], restoredItems, actualRestoredPaths);
                int tx, ty, ord;
                if (ResolveExactSavedCoord(snap, live[i], matched, out tx, out ty, out ord))
                {
                    // Skip off-screen check if monitor shrunk
                    if (tx < wa.Left - 32 || tx > wa.Right - 16 || ty < wa.Top - 32 || ty > wa.Bottom - 16) continue;
                    if (Math.Abs(live[i].X - tx) > tolerancePx || Math.Abs(live[i].Y - ty) > tolerancePx)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private static DockItemConfig FindMatchedDockItem(LiveDesktopIcon live, List<DockItemConfig> restoredItems, List<string> actualRestoredPaths)
        {
            if (restoredItems == null) return null;
            for (int r = 0; r < restoredItems.Count; r++)
            {
                string ap = (actualRestoredPaths != null && r < actualRestoredPaths.Count) ? actualRestoredPaths[r] : null;
                if (MatchesLiveToDockItem(live, restoredItems[r], ap)) return restoredItems[r];
            }
            return null;
        }

        private static List<POINT> ComputeAllTargetPositions(
            DesktopLayoutSnapshot snap,
            List<LiveDesktopIcon> live,
            List<DockItemConfig> restoredItems,
            List<string> actualRestoredPaths,
            int cellW,
            int cellH,
            bool recordSynthetic)
        {
            int n = live.Count;
            POINT[] result = new POINT[n];
            bool[] assigned = new bool[n];
            List<POINT> occupied = new List<POINT>();

            System.Drawing.Rectangle wa = Forms.Screen.PrimaryScreen.WorkingArea;
            System.Drawing.Rectangle virt = Forms.SystemInformation.VirtualScreen;
            int minX = int.MaxValue, minY = int.MaxValue;

            // Step 1: Place every icon that has an authoritative pinned original coordinate FIRST
            List<int> pinnedIndices = new List<int>();
            int[] savedX = new int[n];
            int[] savedY = new int[n];
            int[] savedOrder = new int[n];
            DockItemConfig[] matchedDock = new DockItemConfig[n];

            for (int i = 0; i < n; i++)
            {
                matchedDock[i] = FindMatchedDockItem(live[i], restoredItems, actualRestoredPaths);
                int sx, sy, ord;
                if (ResolveExactSavedCoord(snap, live[i], matchedDock[i], out sx, out sy, out ord))
                {
                    savedX[i] = sx;
                    savedY[i] = sy;
                    savedOrder[i] = ord;
                    pinnedIndices.Add(i);
                    if (sx >= 0 && sx < minX) minX = sx;
                    if (sy >= 0 && sy < minY) minY = sy;
                }
                else if (matchedDock[i] == null)
                {
                    if (live[i].X >= 0 && live[i].X < minX) minX = live[i].X;
                    if (live[i].Y >= 0 && live[i].Y < minY) minY = live[i].Y;
                }
            }

            pinnedIndices.Sort(delegate(int a, int b)
            {
                int cmp = savedOrder[a].CompareTo(savedOrder[b]);
                if (cmp != 0) return cmp;
                int cx = savedX[a].CompareTo(savedX[b]);
                if (cx != 0) return cx;
                return savedY[a].CompareTo(savedY[b]);
            });

            int startX = (minX >= 0 && minX < 180) ? minX : 21;
            int startY = (minY >= 0 && minY < 180) ? minY : 2;
            int rowsPerCol = Math.Max(4, (wa.Height - startY - 12) / Math.Max(40, cellH));
            int maxCols = Math.Max(4, (wa.Width - startX - 12) / Math.Max(40, cellW));

            for (int p = 0; p < pinnedIndices.Count; p++)
            {
                int idx = pinnedIndices[p];
                int tx = savedX[idx];
                int ty = savedY[idx];
                bool inVirtualBounds = (tx >= virt.Left - 24 && tx <= virt.Right - 24 && ty >= virt.Top - 24 && ty <= virt.Bottom - 24);
                POINT target;
                if (inVirtualBounds && !IsSlotOccupied(occupied, tx, ty, cellW, cellH))
                {
                    target = new POINT { X = tx, Y = ty };
                }
                else
                {
                    target = FindNextFreeSlot(occupied, startX, startY, cellW, cellH, rowsPerCol, maxCols);
                }
                result[idx] = target;
                assigned[idx] = true;
                occupied.Add(target);
            }

            // Step 2: Keep pre-existing unpinned desktop icons (e.g. brand-new user folders) right where they are if free
            for (int i = 0; i < n; i++)
            {
                if (assigned[i] || matchedDock[i] != null) continue;
                int cx = live[i].X;
                int cy = live[i].Y;
                POINT target = !IsSlotOccupied(occupied, cx, cy, cellW, cellH)
                    ? new POINT { X = cx, Y = cy }
                    : FindNextFreeSlot(occupied, startX, startY, cellW, cellH, rowsPerCol, maxCols);
                result[i] = target;
                assigned[i] = true;
                occupied.Add(target);
            }

            // Step 3: Place legacy unpinned restored items strictly in conveyor order into clean free slots
            List<int> unpinnedRestored = new List<int>();
            for (int i = 0; i < n; i++)
            {
                if (!assigned[i]) unpinnedRestored.Add(i);
            }
            unpinnedRestored.Sort(delegate(int a, int b)
            {
                int ia = (matchedDock[a] != null) ? restoredItems.IndexOf(matchedDock[a]) : int.MaxValue;
                int ib = (matchedDock[b] != null) ? restoredItems.IndexOf(matchedDock[b]) : int.MaxValue;
                return ia.CompareTo(ib);
            });

            for (int u = 0; u < unpinnedRestored.Count; u++)
            {
                int idx = unpinnedRestored[u];
                POINT target = FindNextFreeSlot(occupied, startX, startY, cellW, cellH, rowsPerCol, maxCols);
                result[idx] = target;
                assigned[idx] = true;
                occupied.Add(target);

                if (recordSynthetic && snap != null)
                {
                    DesktopIconRecord rec = FindRecordForLive(snap, live[idx]);
                    if (rec == null)
                    {
                        rec = new DesktopIconRecord
                        {
                            ParsingPath = live[idx].ParsingPath,
                            FileName = live[idx].FileName,
                            DisplayName = live[idx].DisplayName,
                            X = target.X,
                            Y = target.Y,
                            IsPinnedOriginal = false,
                            WasSyntheticFallback = true,
                            LastSyntheticX = target.X,
                            LastSyntheticY = target.Y
                        };
                        snap.Entries.Add(rec);
                    }
                    else if (!rec.IsPinnedOriginal)
                    {
                        rec.WasSyntheticFallback = true;
                        rec.LastSyntheticX = target.X;
                        rec.LastSyntheticY = target.Y;
                    }
                }
            }

            return new List<POINT>(result);
        }

        private static bool IsSlotOccupied(List<POINT> occupied, int x, int y, int cellW, int cellH)
        {
            int threshX = Math.Max(26, cellW / 2);
            int threshY = Math.Max(26, cellH / 2);
            for (int i = 0; i < occupied.Count; i++)
            {
                if (Math.Abs(occupied[i].X - x) < threshX && Math.Abs(occupied[i].Y - y) < threshY)
                {
                    return true;
                }
            }
            return false;
        }

        private static POINT FindNextFreeSlot(List<POINT> occupied, int startX, int startY, int cellW, int cellH, int rowsPerCol, int maxCols)
        {
            for (int col = 0; col < maxCols; col++)
            {
                for (int row = 0; row < rowsPerCol; row++)
                {
                    int cx = startX + col * cellW;
                    int cy = startY + row * cellH;
                    if (!IsSlotOccupied(occupied, cx, cy, cellW, cellH))
                    {
                        return new POINT { X = cx, Y = cy };
                    }
                }
            }
            return new POINT { X = startX, Y = startY };
        }

        #endregion
    }
}
