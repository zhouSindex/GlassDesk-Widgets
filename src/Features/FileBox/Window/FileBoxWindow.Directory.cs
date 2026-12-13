using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace GlassDesk
{
    public partial class FileBoxWindow
    {
        private void SetupWatcher()
        {
            // Group E5: 300ms debounced FileSystemWatcher batch coalescer (64KB buffer + overflow full rescan)
            if (_watcherCoalescer != null)
            {
                _watcherCoalescer.Dispose();
                _watcherCoalescer = null;
            }
            var watcher = new FileWatcherCoalescer(300, null);
            _watcherCoalescer = watcher;
            watcher.OnPathsReady = delegate(string[] paths)
            {
                if (_closed || Dispatcher.HasShutdownStarted) return;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_watcherCoalescer == watcher) ReloadBatch(paths);
                }));
            };
            _watchedPath = _boxCfg.StoragePath;
            watcher.StartWatching(_watchedPath);
        }

        private void QueueLocalRefresh()
        {
            if (_watcherCoalescer == null) ReloadItems();
            else _watcherCoalescer.EnqueueSyntheticEvent(_boxCfg.StoragePath, WatcherChangeTypes.Changed);
        }

        private string _sortedMode;
        private bool _scanActive;
        private List<StoredEntry> _filterSource;

        public void ReloadItems() { ReloadBatch(null); }

        private void ReloadBatch(string[] paths)
        {
            if (_closed) return;
            string path = _boxCfg.StoragePath;
            if (_watchedPath != path) SetupWatcher();
            string mode = _boxCfg.SortMode;
            int version = ++_scanVersion;
            // A superseded batch might contain changes this event did not mention.
            if (_scanActive || _loadError != null || _sortedMode != mode || _displayPath != path) paths = null;
            _scanActive = true;
            var previous = _entries;
            if (_displayPath != path)
            {
                _entries = new List<StoredEntry>();
                _loadError = null;
                _displayPath = path;
                _selectedPath = null;
                RenderFilteredEntries();
            }
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                List<StoredEntry> result = null;
                string failure = null;
                try { result = BoxDirectory.Patch(path, mode, previous, paths, delegate { return _closed || version != _scanVersion; }); }
                catch (Exception ex) { failure = ex.Message; }
                if (_closed || version != _scanVersion || Dispatcher.HasShutdownStarted) return;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_closed || version != _scanVersion || path != _boxCfg.StoragePath) return;
                    _scanActive = false;
                    _sortedMode = mode;
                    _loadError = failure;
                    if (result != null) _entries = result;
                    RenderFilteredEntries();
                }));
            });
        }

        private void ApplyQuery()
        {
            _queryTimer.Stop();
            _searchQuery = (_searchBox.Text ?? "").Trim();
            RenderFilteredEntries();
        }

        private void RenderFilteredEntries()
        {
            string query = (_searchQuery ?? "").Trim();
            bool filtering = !string.IsNullOrEmpty(query);
            string[] terms = filtering ? query.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries) : null;

            // Only narrow an unchanged snapshot. Backspace, replacement and rescans use the full list.
            bool narrow = _filterSource == _entries && !string.IsNullOrEmpty(_lastQuery)
                && query.StartsWith(_lastQuery, StringComparison.OrdinalIgnoreCase);
            _filterSource = _entries;
            var source = narrow ? _filtered : _entries;
            var visible = filtering ? new List<StoredEntry>() : _entries;
            if (filtering)
            {
                foreach (StoredEntry entry in source)
                {
                    bool allMatch = true;
                    for (int t = 0; t < terms.Length; t++)
                    {
                        if (entry.Name.IndexOf(terms[t], StringComparison.OrdinalIgnoreCase) < 0)
                        {
                            allMatch = false;
                            break;
                        }
                    }
                    if (allMatch) visible.Add(entry);
                }
            }

            _countBadge.Text = filtering
                ? string.Format("{0}/{1}", visible.Count, _entries.Count)
                : _entries.Count.ToString();

            if (_loadError != null) _countBadge.Text = "⚠ " + _countBadge.Text;
            _countBadge.ToolTip = _loadError;
            _badgePill.ToolTip = _loadError;
            _filtered = visible;
            _gridPanel.Height = ((visible.Count + 2) / 3) * RowHeight;
            if (_lastQuery != query)
            {
                _lastQuery = query;
                _isSmoothScrolling = false;
                _currentScrollY = _targetScrollY = 0;
                _scrollViewer.ScrollToVerticalOffset(0);
            }
            RenderViewport(true);

            if (visible.Count == 0)
            {
                if (filtering)
                {
                    if (_emptyIconLbl != null) _emptyIconLbl.Text = "🔍";
                    if (_emptyLine1Lbl != null) _emptyLine1Lbl.Text = L.F("box_search_empty", query);
                    if (_emptyLine2Lbl != null) _emptyLine2Lbl.Text = L.T("box_search_clear_tip");
                }
                else
                {
                    if (_emptyIconLbl != null) _emptyIconLbl.Text = "＋";
                    if (_emptyLine1Lbl != null) _emptyLine1Lbl.Text = L.T("box_empty_1");
                    if (_emptyLine2Lbl != null) _emptyLine2Lbl.Text = L.T("box_empty_2");
                }
                if (_loadError != null)
                {
                    _emptyIconLbl.Text = "⚠";
                    _emptyLine1Lbl.Text = L.T("box_read_failed");
                    _emptyLine2Lbl.Text = _loadError;
                }
                _emptyPanel.Visibility = Visibility.Visible;
                return;
            }

            _emptyPanel.Visibility = Visibility.Collapsed;
        }

        private void RenderViewport(bool force)
        {
            if (_closed || _gridPanel == null || _scrollViewer == null) return;
            double width = _gridPanel.ActualWidth;
            int row = Math.Max(0, (int)(_scrollViewer.VerticalOffset / RowHeight));
            int rows = Math.Max(1, (int)Math.Ceiling(_scrollViewer.ViewportHeight / RowHeight) + 1);
            int last = Math.Min((_filtered.Count + 2) / 3, row + rows);
            if (!force && _firstRow == row && _lastRow == last && _lastWidth == width) return;
            _firstRow = row; _lastRow = last; _lastWidth = width;
            var retained = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var requests = new List<BoxIconQueue.Request>();
            var brush = ThemeEngine.Resolve(ActiveTheme).PrimaryTextBrush;
            _tileLabels.Clear();
            _selectedTileBorder = null;
            // Visible rows first, then one viewport of lookahead on either side.
            for (int pass = 0; pass < 2; pass++)
            {
                int start = pass == 0 ? row : Math.Max(0, row - rows);
                int end = pass == 0 ? last : last + rows;
                for (int i = start * 3; i < Math.Min(end * 3, _filtered.Count); i++)
                {
                    if (pass == 1 && i >= row * 3 && i < last * 3) continue;
                    var entry = _filtered[i];
                    string key = entry.FullPath + "|" + entry.LastWriteTime.Ticks + "|" + entry.FileSize + "|" + entry.IsDirectory;
                    string id = key + "|" + _lastStarryTileTag + "|" + L.CurrentLanguage;
                    retained.Add(id);
                    Border tile;
                    if (!_tiles.TryGetValue(id, out tile))
                    {
                        tile = (Border)CreateTileVisual(entry, brush, i);
                        _tiles.Add(id, tile);
                        _gridPanel.Children.Add(tile);
                    }
                    tile.Width = Math.Max(1, width / 3 - 6);
                    Canvas.SetTop(tile, (i / 3) * RowHeight);
                    Canvas.SetLeft(tile, (i % 3) * width / 3);
                    var parts = (TileParts)tile.Tag;
                    _tileLabels.Add(parts.Label);
                    if (string.Equals(_selectedPath, entry.FullPath, StringComparison.OrdinalIgnoreCase)) _selectedTileBorder = tile;
                    if (parts.Icon.Source != null) continue;
                    var cached = _iconCache.Get(key);
                    if (cached != null) { parts.Icon.Source = cached; continue; }
                    requests.Add(new BoxIconQueue.Request { Key = key, Item = entry, Deliver = delegate(BitmapSource bmp)
                    {
                        if (_closed) return;
                        _iconCache.Add(key, bmp);
                        Border current;
                        if (_tiles.TryGetValue(id, out current)) ((TileParts)current.Tag).Icon.Source = bmp;
                    } });
                }
            }
            foreach (string id in new List<string>(_tiles.Keys))
                if (!retained.Contains(id)) { _gridPanel.Children.Remove(_tiles[id]); _tiles.Remove(id); }
            _icons.Replace(requests);
        }
    }
}
