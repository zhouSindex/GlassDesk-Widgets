using System.Collections.Generic;
using System.Windows;
using System.Windows.Media.Imaging;

namespace GlassDesk
{
    public partial class ConveyorWindow
    {
        private BinWatcher _binWatcher;
        private void UpdateBinWatcher()
        {
            if (_hwndSource == null) return;
            if (SystemItems.Has(_dockCfg, SystemItems.Bin))
            {
                if (_binWatcher == null)
                    _binWatcher = new BinWatcher(_hwndSource, delegate
                    {
                        _reflectionCache.Clear();
                        RebuildTrackPreservingScroll();
                    });
            }
            else if (_binWatcher != null) { _binWatcher.Dispose(); _binWatcher = null; }
        }

        internal BitmapSource GetCachedIconPublic(DockItemConfig item)
        {
            if (item == null) return null;
            if (item.IsFileSystem)
            {
                string iconPath=DockLaunchPlan.EntryOf(item);
                return string.IsNullOrEmpty(iconPath)?null:GetCachedIcon(iconPath);
            }
            double dx, dy;
            GetMonitorDpi(out dx, out dy);
            return SystemItems.Icon(item.Kind, dx, _binWatcher != null && _binWatcher.Full);
        }

        internal bool SetSystemItem(string kind, bool enabled)
        {
            var previous = new List<DockItemConfig>(_dockCfg.Items);
            if (!SystemItems.Set(_dockCfg, kind, enabled)) return SystemItems.Has(_dockCfg, kind) == enabled;
            string error;
            if (!AppDataStore.TrySave(_config, out error, true))
            {
                _dockCfg.Items.Clear();
                _dockCfg.Items.AddRange(previous);
                MessageBox.Show(L.T("commit_disk") + " " + error);
                return false;
            }
            RebuildTrackPreservingScroll();
            if (_allIconsPopup != null) _allIconsPopup.RefreshIfOpen();
            return true;
        }

        private BitmapSource GetCachedIcon(string path)
        {
            BitmapSource cached = _iconCache.Get(path);
            if (cached != null) return cached;
            BitmapSource bmp = NativeMethods.ExtractVisual(path, 96, true, false);
            _iconCache.Add(path, bmp);
            return bmp;
        }
    }
}
