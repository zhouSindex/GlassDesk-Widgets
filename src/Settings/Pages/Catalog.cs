using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace GlassDesk
{
    public partial class SettingsWindow
    {
        // The catalog cache belongs to the settings session. Only the mounted
        // page owns UI elements, so late responses cannot keep old pages alive.
        private sealed class StoreView
        {
            internal readonly int Generation;
            internal readonly Grid Installed=ThemeGrid(316,2);
            internal readonly Grid Available=ThemeGrid(325,2);
            internal TextBlock Cache, Status, InstalledTitle, Empty;
            internal Button Refresh;
            internal StoreView(int generation) { Generation=generation; }
        }
        private WeakReference _storeView;
        private readonly HashSet<string> _downloading=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private string _downloadMessage;
        private bool _downloadFailed;

        private StoreView MountedStore()
        {
            var view=_storeView==null ? null : _storeView.Target as StoreView;
            return !_closed && _activeTab==TabThemes && view!=null && view.Generation==_pageGeneration ? view : null;
        }

        private Button StoreButton(string text,bool primary,string icon=null,bool danger=false)
        {
            var button=CreateActionButton(text,primary,icon,danger);
            button.MinWidth=68;
            button.Padding=new Thickness(10,5,10,5);
            button.Margin=new Thickness(0,6,7,0);
            var label=button.Tag as TextBlock;
            if(label!=null)
            {
                label.MaxWidth=212;
                label.MaxHeight=double.PositiveInfinity;
                label.TextWrapping=TextWrapping.Wrap;
            }
            return button;
        }

        private void BuildLocalPacks(StackPanel parent,StoreView view)
        {
            view.InstalledTitle=Txt(L.T("store_downloaded_subhdr"),13,TextPrimary,3);
            view.InstalledTitle.FontWeight=FontWeights.SemiBold;
            view.InstalledTitle.Margin=new Thickness(0,12,0,4);
            parent.Children.Add(view.InstalledTitle);
            parent.Children.Add(view.Installed);
            AddToggleRow(parent,L.T("set_theme_my_layout_chk"),null,_previewUseMyLayout,delegate(bool on)
            {
                _previewUseMyLayout=on;
                UpdateLivePreviewStrip(false);
            });
            var cacheBar=new DockPanel();
            var clear=StoreButton(L.T("set_theme_clear_cache"),false,IconTrash);
            clear.Margin=new Thickness(12,0,0,0);
            clear.VerticalAlignment=VerticalAlignment.Center;
            clear.Click+=delegate
            {
                ThemeStoreManager.ClearPreviewCacheOnly();
                UpdateCacheLabel(view,view.Installed.Children.Count);
            };
            DockPanel.SetDock(clear,Dock.Right);
            cacheBar.Children.Add(clear);
            view.Cache=Txt("",12,TextSecondary,6);
            view.Cache.VerticalAlignment=VerticalAlignment.Center;
            cacheBar.Children.Add(view.Cache);
            parent.Children.Add(cacheBar);
            IndexRow(L.T("set_theme_clear_cache"),clear);
            RenderLocalPacks(view);
        }

        private void UpdateCacheLabel(StoreView view,int count)
        {
            int sc,lc,fc,lqc;
            ThemeEngine.GetCacheCounts(out sc,out lc,out fc,out lqc);
            view.Cache.Text=L.F("set_theme_disk_meta",count,
                SetupInstallerEngine.FormatBytes(ThemeStoreManager.GetDownloadedThemesDiskBytes()),
                SetupInstallerEngine.FormatBytes(ThemeStoreManager.GetPreviewCacheDiskBytes()),
                NaiwaAudioPlayer.SpriteCacheCount,sc+lc+fc+lqc);
            view.Cache.ToolTip=view.Cache.Text;
        }

        private void RenderLocalPacks(StoreView view)
        {
            var packs=ThemeStoreManager.ListDownloadedPacks();
            view.Installed.Children.Clear();
            foreach(var pack in packs)
                if(pack!=null) view.Installed.Children.Add(BuildPackCard(pack,true,true));
            view.InstalledTitle.Visibility=view.Installed.Visibility=view.Installed.Children.Count==0 ? Visibility.Collapsed : Visibility.Visible;
            ArrangeThemes(view.Installed,316,2);
            UpdateCacheLabel(view,view.Installed.Children.Count);
        }

        private void BuildCatalog(StoreView view)
        {
            var card=AddCard(L.T("set_grp_theme_store"));
            card.Tag=view;
            _storeView=new WeakReference(view);
            var row=new WrapPanel();
            string[] keys={ "all","available","downloaded" };
            string[] labels={ L.T("store_filter_all"),L.T("store_filter_avail"),L.T("store_filter_dl") };
            var filters=new List<Action>();
            for(int i=0;i<keys.Length;i++)
            {
                string key=keys[i], label=labels[i];
                var title=Txt(label,13,TextPrimary,3);
                var face=new Border { Child=title, Padding=new Thickness(10,5,10,5), CornerRadius=new CornerRadius(8),
                    MaxWidth=190, BorderThickness=new Thickness(1) };
                var filter=SurfaceButton(face,label);
                filter.Margin=new Thickness(0,6,7,0);
                AutomationProperties.SetAutomationId(filter,"Filter."+key);
                Action draw=delegate
                {
                    bool chosen=key==_storeFilterMode;
                    title.Foreground=chosen ? AccentBrush : TextPrimary;
                    face.Background=chosen ? AccentSoftBg : filter.IsMouseOver ? BgHoverBrush : BgWindow;
                    face.BorderBrush=chosen || filter.IsKeyboardFocused ? AccentBrush : BorderSubtle;
                    AutomationProperties.SetItemStatus(filter,chosen ? L.T("store_in_use_tag") : "");
                };
                filters.Add(draw);
                draw();
                filter.Click+=delegate
                {
                    if(_storeFilterMode==key) return;
                    _storeFilterMode=key;
                    foreach(Action paint in filters) paint();
                    RenderStorePacks(view);
                };
                filter.MouseEnter+=delegate { draw(); };
                filter.MouseLeave+=delegate { draw(); };
                filter.GotKeyboardFocus+=delegate { draw(); };
                filter.LostKeyboardFocus+=delegate { draw(); };
                row.Children.Add(filter);
                IndexRow(label,filter);
            }
            view.Refresh=StoreButton(L.T("store_refresh_btn"),false,IconRefresh);
            view.Refresh.Click+=delegate { RefreshStoreCatalogAsync(true); };
            row.Children.Add(view.Refresh);
            card.Children.Add(row);
            view.Status=Txt("",12,TextSecondary,5);
            view.Status.Margin=new Thickness(0,9,0,9);
            card.Children.Add(view.Status);
            view.Empty=Txt(L.T("store_filter_empty"),13,TextSecondary,4);
            card.Children.Add(view.Empty);
            card.Children.Add(view.Available);
            RenderStorePacks(view);
            RefreshStoreCatalogAsync(false);
        }

        private void UpdateStoreStatus(StoreView view)
        {
            view.Refresh.IsEnabled=!_storeCatalogLoading;
            view.Refresh.Opacity=_storeCatalogLoading ? .6 : 1;
            SetActionButtonLabel(view.Refresh,L.T(_storeCatalogLoading ? "store_refreshing" : "store_refresh_btn"));
            string hint=_storeCatalogOnline ? L.T("store_online_hint") :
                string.IsNullOrWhiteSpace(_storeStatusHint) ? L.T("store_offline_builtin_hint") : _storeStatusHint;
            view.Status.Text=_storeCatalogLoading ? L.T("store_refreshing") : _downloadMessage ?? hint;
            view.Status.Foreground=_downloadFailed ? DangerBrush : TextSecondary;
            view.Status.ToolTip=view.Status.Text;
        }

        private void RenderStorePacks(StoreView view)
        {
            UpdateStoreStatus(view);
            var grid=view.Available;
            grid.Children.Clear();
            if(_storeCatalog!=null)
            {
                foreach(var pack in _storeCatalog)
                {
                    if(pack==null || string.IsNullOrWhiteSpace(pack.Id))continue;
                    bool installed=ThemeStoreManager.IsPackDownloaded(pack.Id);
                    if((_storeFilterMode=="downloaded" && !installed) || (_storeFilterMode=="available" && installed))continue;
                    grid.Children.Add(BuildPackCard(pack,installed,false));
                }
            }
            ArrangeThemes(grid,325,2);
            view.Empty.Visibility=grid.Children.Count==0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private bool UseStoreMirror()
        {
            return _host==null || _host.Config==null || _host.Config.Update==null || _host.Config.Update.UseMirrorFallback;
        }

        private void DispatchStore(Action action)
        {
            if(Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished)return;
            Dispatcher.BeginInvoke(new Action(delegate { if(!_closed) action(); }));
        }

        private void RefreshStoreCatalogAsync(bool force)
        {
            if(_closed || _storeCatalogLoading || (!force && _storeCatalogFetched)) return;
            _storeCatalogLoading=true;
            _downloadMessage=null;
            _downloadFailed=false;
            var current=MountedStore();
            if(current!=null)UpdateStoreStatus(current);
            ThemeStoreManager.FetchCatalogAsync(UseStoreMirror(),delegate(List<ThemePackManifest> packs,bool online,string hint)
            {
                DispatchStore(delegate
                {
                    _storeCatalogLoading=false;
                    _storeCatalogFetched=true;
                    _storeCatalogOnline=online;
                    _storeStatusHint=hint ?? "";
                    if(packs!=null && packs.Count>0) _storeCatalog=packs;
                    var view=MountedStore();
                    if(view!=null)RenderStorePacks(view);
                });
            });
        }

        private void StageStorePackPreview(ThemePackManifest pack)
        {
            if (pack == null || _host == null || _host.Config == null) return;
            _draft.SyncDockTopology(_host.Config);

            ThemeSettings t = ThemeStoreManager.BuildThemeSettingsFromPack(pack, GetEditingThemeDraft());
            FestivalSettings f = ThemeStoreManager.BuildFestivalSettingsFromPack(pack, _draft.Festival);

            DockSettings editDock = GetEditingDockConfig();
            if (editDock != null)
            {
                DockVisualDraft dv = _draft.GetOrCreateDockDraft(editDock);
                if (IsSingleDockMode())
                {
                    if (_draft.GlobalTheme.SyncAll)
                    {
                        _draft.FileBoxTheme = _draft.GlobalTheme.Clone();
                        _draft.GlobalTheme.SyncAll = false;
                    }
                    t.SyncAll = false;
                    t.SyncTaskbar = _draft.GlobalTheme.SyncTaskbar;
                    _draft.GlobalTheme = t.Clone();
                    _draft.Festival = f;
                    dv.UseCustomStyle = false;
                    dv.LocalTheme = t.Clone();
                }
                else
                {
                    dv.UseCustomStyle = true;
                    dv.LocalTheme = t.Clone();
                }
            }
            else if (string.Equals(_themeTargetKey, "filebox", StringComparison.OrdinalIgnoreCase))
            {
                _draft.GlobalTheme.SyncAll = false;
                _draft.FileBoxTheme = t.Clone();
            }
            else
            {
                bool keepSyncAll = _draft.GlobalTheme.SyncAll;
                bool keepSyncTb = _draft.GlobalTheme.SyncTaskbar;
                t.SyncAll = keepSyncAll;
                t.SyncTaskbar = keepSyncTb;
                _draft.GlobalTheme = t.Clone();
                if (keepSyncAll || _draft.OverwriteIndependentOnGlobalApply) _draft.FileBoxTheme = t.Clone();
                _draft.Festival = f;
                // Explicitly applying a Theme Store pack globally MUST visibly switch the Conveyor too!
                EnsureAllDocksFollowGlobalDraft();
            }

            UpdateLivePreviewStrip(false);
            PushLiveDesktopPreview(false);
            RebuildTargetPills();
            RebuildActivePage();
            RefreshDraftIndicators();
        }

        private void ApplyStorePackNow(ThemePackManifest pack)
        {
            if (pack == null) return;
            if (!ThemePackSecurityValidator.IsVersionCompatible(pack.MinAppVersion, AppInfo.Version))
            {
                MessageBox.Show(L.F("store_err_incompatible", pack.MinAppVersion ?? "?", AppInfo.Version),
                    L.T("set_grp_theme_store"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            StageStorePackPreview(pack);
            if (!ApplyAllChanges()) return;
            RebuildTargetPills();
            RebuildActivePage();
            RefreshDraftIndicators();
        }
        private void OpenStorePackDetailDialog(ThemePackManifest pack)
        {
            if(pack==null || _downloading.Contains(pack.Id))return;
            var dlg=new ThemePackDetailDialog(_host,pack,StageStorePackPreview,ApplyStorePackNow,delegate
            {
                if(_closed)return;
                if(ThemeStoreManager.IsPackDownloaded(pack.Id)) RefreshPackLists();
                else ReconcileRemovedPack(pack);
            });
            if(IsLoaded && IsVisible)dlg.Owner=this;
            dlg.ShowDialog();
        }

        // A download adds a local card above the catalog. Anchor the viewport to
        // the same position in the store when the library grows or shrinks.
        private void RefreshPackLists()
        {
            var view=MountedStore();
            if(view==null)return;
            double start=view.Available.TranslatePoint(new Point(),_contentHost).Y;
            double offset=_contentScroll.VerticalOffset;
            RenderLocalPacks(view);
            RenderStorePacks(view);
            if(offset+_contentScroll.ViewportHeight>start && !Searching)
            {
                _contentHost.UpdateLayout();
                double after=view.Available.TranslatePoint(new Point(),_contentHost).Y;
                _contentScroll.ScrollToVerticalOffset(Math.Max(0,offset+after-start));
            }
        }

        private void DownloadPack(ThemePackManifest pack,Button download,Button details)
        {
            if(_closed || !_downloading.Add(pack.Id))return;
            download.IsEnabled=details.IsEnabled=false;
            SetActionButtonLabel(download,L.T("store_status_downloading_short"));
            ThemeStoreManager.DownloadPackAsync(pack,UseStoreMirror(),null,null,delegate(bool ok,string error)
            {
                DispatchStore(delegate
                {
                    _downloading.Remove(pack.Id);
                    _downloadFailed=!ok;
                    _downloadMessage=ok ? L.T("store_status_dl_done") :
                        L.F("store_status_dl_fail",string.IsNullOrWhiteSpace(error) ? L.T("store_err_network") : error);
                    RefreshPackLists();
                });
            });
        }

        private static bool ReferencesPack(ThemeSettings theme,string id)
        {
            return theme!=null && !string.IsNullOrEmpty(id) &&
                string.Equals(theme.ActiveStorePackId,id,StringComparison.OrdinalIgnoreCase);
        }

        private static ThemeSettings ReplacementTheme(ThemeSettings live,string removedId)
        {
            return live==null || ReferencesPack(live,removedId) ? ThemeSettings.CreateDefault() : live.Clone();
        }

        // The manager has already committed the removal. Merge only affected
        // references. Resetting the basket would erase unrelated pending edits.
        private void ReconcileRemovedPack(ThemePackManifest pack)
        {
            var cfg=_host.Config;
            string id=pack.Id;
            if(ReferencesPack(_draft.GlobalTheme,id))
            {
                var theme=ReplacementTheme(cfg.GlobalTheme,id);
                theme.SyncAll=_draft.GlobalTheme.SyncAll;
                theme.SyncTaskbar=_draft.GlobalTheme.SyncTaskbar;
                _draft.GlobalTheme=theme;
                if(cfg.Festival!=null && (string.Equals(_draft.Festival.Mode,pack.FestivalMode,StringComparison.OrdinalIgnoreCase)
                    || (string.IsNullOrWhiteSpace(pack.FestivalMode) && !_draft.Festival.Enabled)))
                {
                    _draft.Festival.Mode=cfg.Festival.Mode;
                    _draft.Festival.Enabled=cfg.Festival.Enabled;
                }
            }
            if(ReferencesPack(_draft.FileBoxTheme,id))
                _draft.FileBoxTheme=ReplacementTheme(cfg.FileBox==null ? null : cfg.FileBox.LocalTheme,id);
            foreach(var draft in _draft.Docks.Values)
            {
                if(!ReferencesPack(draft.LocalTheme,id))continue;
                var live=FindLiveDockConfig(draft.DockId);
                draft.LocalTheme=ReplacementTheme(live==null ? null : live.LocalTheme,id);
            }
            _downloadMessage=null;
            _downloadFailed=false;
            PushLiveDesktopPreview(false);
            RebuildTargetPills();
            RebuildActivePage();
            RefreshDraftIndicators();
        }

        private string PackSummary(ThemePackManifest pack)
        {
            var changes=pack.Changes!=null && pack.Changes.Count>0 ? pack.Changes : new List<string> { "color","material" };
            var scopes=new List<string>();
            foreach(string entry in changes)
            {
                if(string.IsNullOrWhiteSpace(entry))continue;
                string key="store_scope_"+entry.Trim().ToLowerInvariant();
                string text=L.T(key);
                if(!string.IsNullOrEmpty(text) && text!=key && !scopes.Contains(text))scopes.Add(text);
            }
            string load=(pack.AnimationLoad ?? "").ToLowerInvariant();
            string burden=L.T(load=="high" ? "set_theme_load_high" : load=="medium" || load=="med" ? "set_theme_load_med" : "set_theme_load_low");
            if(pack.SizeBytes>0)burden+=" · "+SetupInstallerEngine.FormatBytes(pack.SizeBytes);
            return (scopes.Count==0 ? "" : string.Join("/",scopes.ToArray())+" · ")+burden;
        }

        private Border BuildPackCard(ThemePackManifest pack,bool installed,bool local)
        {
            bool compatible=ThemePackSecurityValidator.IsVersionCompatible(pack.MinAppVersion,AppInfo.Version);
            bool active=local && ReferencesPack(_host.Config.GlobalTheme,pack.Id);
            byte r,g,b;
            if(!ThemeEngine.TryParseHexRgb(pack.PreviewAccentHex,out r,out g,out b)) { r=63; g=121; b=219; }
            var card=new Border {
                CornerRadius=new CornerRadius(10), Padding=new Thickness(13,11,9,11), Margin=new Thickness(4),
                Background=active ? AccentSoftBg : BgWindow, BorderBrush=active ? AccentBrush : BorderSubtle,
                BorderThickness=new Thickness(1)
            };
            var body=new DockPanel();
            var column=new StackPanel();
            var heading=new DockPanel { Margin=new Thickness(0,0,4,0) };
            heading.Children.Add(new Border { Width=15, Height=15, CornerRadius=new CornerRadius(5),
                Background=CreateFrozenBrush(255,r,g,b), BorderBrush=SwatchBorder, BorderThickness=new Thickness(.75),
                Margin=new Thickness(0,0,8,0), VerticalAlignment=VerticalAlignment.Center });
            string version=local ? (active ? L.T("store_in_use_tag") : "v"+(pack.Version ?? "1.0")) : "v"+(pack.MinAppVersion ?? "1.7.0")+"+";
            var tag=Txt(version,11.5,active ? AccentBrush : TextSecondary,2);
            tag.MaxWidth=100;
            tag.Margin=new Thickness(8,0,0,0);
            tag.VerticalAlignment=VerticalAlignment.Center;
            DockPanel.SetDock(tag,Dock.Right);
            heading.Children.Add(tag);
            var title=Txt(pack.GetLocalizedName(),13.5,TextPrimary,3);
            title.FontWeight=FontWeights.SemiBold;
            heading.Children.Add(title);
            column.Children.Add(heading);
            if(!local)
            {
                var desc=Txt(pack.GetLocalizedDesc(),12.5,TextPrimary,5);
                desc.Margin=new Thickness(0,5,3,3);
                column.Children.Add(desc);
                column.Children.Add(Txt(PackSummary(pack),11.5,TextSecondary,4));
            }
            if(!compatible)column.Children.Add(Txt(L.F("store_compat_fail",pack.MinAppVersion ?? "?"),12,DangerBrush,4));

            var actions=new WrapPanel { Margin=new Thickness(0,3,0,0) };
            bool busy=_downloading.Contains(pack.Id);
            var detail=StoreButton(L.T(local ? "store_btn_preview_short" : "store_btn_detail"),false);
            detail.IsEnabled=!busy;
            detail.Click+=delegate { if(local) StageStorePackPreview(pack); else OpenStorePackDetailDialog(pack); };
            actions.Children.Add(detail);
            string action=busy ? "store_status_downloading_short" : installed ? "store_btn_apply" : "store_btn_download";
            var use=StoreButton(L.T(action),installed,installed ? null : IconDownload);
            use.IsEnabled=compatible && !busy;
            use.Opacity=use.IsEnabled ? 1 : .55;
            use.Click+=delegate { if(installed)ApplyStorePackNow(pack); else DownloadPack(pack,use,detail); };
            actions.Children.Add(use);
            if(local)
            {
                var remove=StoreButton(L.T("store_btn_delete"),false,null,true);
                remove.Click+=delegate
                {
                    string message;
                    if(ThemeStoreManager.ConfirmAndDeletePackInteractive(this,_host,pack,out message))ReconcileRemovedPack(pack);
                    else if(!string.IsNullOrWhiteSpace(message))
                        MessageBox.Show(this,message,L.T("set_grp_theme_store"),MessageBoxButton.OK,MessageBoxImage.Warning);
                };
                actions.Children.Add(remove);
            }
            foreach(Button control in actions.Children)AutomationProperties.SetHelpText(control,pack.GetLocalizedName());
            DockPanel.SetDock(actions,Dock.Bottom);
            body.Children.Add(actions);
            body.Children.Add(column);
            card.Child=body;
            return card;
        }
    }
}

