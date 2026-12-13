using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace GlassDesk
{
    public partial class SettingsWindow
    {
        // Keep the chooser and effects in the same visual tree. Switching a preset
        // leaves keyboard focus on the selected tile and does not refetch the store.
        private void BuildThemesAndStorePage()
        {
            FestivalSettings fest = _draft.Festival;
            var view = new StoreView(_pageGeneration);
            var library = AddCard(L.T("set_grp_theme_downloaded"));
            Action paint = null;
            bool syncing = false;
            Action changed = delegate
            {
                EnsureSingleDockFollowsGlobalDraft();
                PushLiveDesktopPreview(false);
                UpdateLivePreviewStrip(false);
                RefreshDraftIndicators();
                if (paint != null) paint();
            };
            var enabled = AddToggleRow(library, L.T("set_fest_enable_title"), L.T("set_fest_enable_desc"), fest.Enabled, delegate(bool on)
            {
                if (syncing) return;
                fest.Enabled = on;
                changed();
            });
            Action<string> choose = delegate(string key)
            {
                fest.Enabled = true;
                fest.Mode = key;
                syncing = true;
                try { enabled.IsChecked = true; }
                finally { syncing = false; }
                changed();
            };
            Action paintTiles = BuildBuiltInTiles(library,fest,choose);
            BuildLocalPacks(library,view);

            var ctrlCard = AddCard(L.T("set_grp_theme_basic"));
            var ocean = new StackPanel();
            ctrlCard.Children.Add(ocean);
            var play = BuildOceanControls(ocean,fest);
            var starry = new StackPanel();
            ctrlCard.Children.Add(starry);
            string[] phases = { "auto", "day", "night" };
            string phase = StarryThemeRenderer.NormalizePhaseOverride(fest.StarryPhaseOverride);
            AddPillGroupRow(starry,L.T("set_starry_phase_label"),
                new[] { L.T("starry_mode_auto"), L.T("starry_mode_day"), L.T("starry_mode_night") },
                phase=="day" ? 1 : phase=="night" ? 2 : 0,delegate(int idx)
                {
                    fest.StarryPhaseOverride=phases[idx];
                    choose("starry");
                });
            paint = delegate
            {
                paintTiles();
                ocean.Visibility = fest.Enabled && OceanTheme.Is(fest.Mode) ? Visibility.Visible : Visibility.Collapsed;
                starry.Visibility = StarryThemeRenderer.IsStarryKey(fest.Mode) ? Visibility.Visible : Visibility.Collapsed;
                play.IsEnabled = fest.EasterEggsEnabled;
                play.Opacity = play.IsEnabled ? 1 : .48;
            };
            paint();

            string[] regionKeys = { "auto", "CN", "TW", "JP", "KR", "US" };
            string[] regionNames =
            {
                L.T("set_fest_reg_auto"), L.T("set_fest_reg_cn"), L.T("set_fest_reg_tw"),
                L.T("set_fest_reg_jp"), L.T("set_fest_reg_kr"), L.T("set_fest_reg_us")
            };
            int rIdx = Array.FindIndex(regionKeys,delegate(string k) { return string.Equals(fest.RegionOverride,k,StringComparison.OrdinalIgnoreCase); });
            AddPillGroupRow(ctrlCard, L.T("set_fest_region_label"), regionNames, Math.Max(0,rIdx), delegate(int idx)
            {
                fest.RegionOverride = regionKeys[idx];
                UpdateLivePreviewStrip(false);
                PushLiveDesktopPreview(false);
                RefreshDraftIndicators();
            });

            int curDecorScale = FestivalEngine.NormalizeDecorScalePercent(fest.DecorScalePercent);
            AddLiveSliderWithPills(ctrlCard,L.T("set_fest_scale_label"),60,150,curDecorScale,"%",
                new int[] { 60,80,100,125,150 },
                delegate(int v) { fest.DecorScalePercent = v; PushLiveDesktopPreview(true); RefreshDraftIndicators(); },
                delegate(int v) { fest.DecorScalePercent = v; UpdateLivePreviewStrip(false); PushLiveDesktopPreview(false); RefreshDraftIndicators(); });
            AddToggleRow(ctrlCard,L.T("set_easter_enable_title"),L.T("set_easter_enable_desc"),fest.EasterEggsEnabled,delegate(bool v)
            {
                fest.EasterEggsEnabled = v;
                paint();
                PushLiveDesktopPreview(false);
                RefreshDraftIndicators();
            });
            AddToggleRow(ctrlCard,L.T("set_easter_reduce_flash_title"),L.T("set_easter_reduce_flash_desc"),fest.ReducedFlashMode,delegate(bool v)
            {
                fest.ReducedFlashMode = v;
                PushLiveDesktopPreview(false);
                RefreshDraftIndicators();
            });
            BuildThemeAudio();
            BuildCatalog(view);
        }

        private Button BuildOceanControls(StackPanel parent, FestivalSettings fest)
        {
            parent.Children.Add(new Viewbox
            {
                Child=new OceanBanner(), Stretch=Stretch.Uniform, MaxWidth=620,
                Margin=new Thickness(0,0,0,8)
            });
            AddToggleRow(parent,L.T("ocean_encounters"),L.T("ocean_encounters_desc"),!fest.OceanEventsOff,delegate(bool on)
            {
                fest.OceanEventsOff = !on;
                PushLiveDesktopPreview(false);
                RefreshDraftIndicators();
            });
            var play = AddActionRow(parent,L.T("ocean_play"),L.T("ocean_tip"),L.T("ocean_play"),false,false,IconPlay,
                delegate { if(fest.EasterEggsEnabled) OceanStageWindow.Play(this,fest.ReducedFlashMode); });
            return play;
        }

        // Use the actual card width. The rail and scrollbar can change without the
        // outer window changing. Reflow existing controls rather than recreating them.
        private static Grid ThemeGrid(double minWidth,int maxColumns)
        {
            var grid = new Grid { Margin = new Thickness(-4,0,-4,0) };
            grid.SizeChanged += delegate { ArrangeThemes(grid,minWidth,maxColumns); };
            return grid;
        }

        private static void ArrangeThemes(Grid grid,double minWidth,int maxColumns)
        {
            int columns=Math.Max(1,Math.Min(maxColumns,(int)(grid.ActualWidth/minWidth)));
            int rows=(grid.Children.Count+columns-1)/columns;
            if(grid.ColumnDefinitions.Count!=columns)
            {
                grid.ColumnDefinitions.Clear();
                for(int j=0;j<columns;j++) grid.ColumnDefinitions.Add(new ColumnDefinition());
            }
            if(grid.RowDefinitions.Count!=rows)
            {
                grid.RowDefinitions.Clear();
                for(int i=0;i<rows;i++) grid.RowDefinitions.Add(new RowDefinition { Height=GridLength.Auto });
            }
            for(int i=0;i<grid.Children.Count;i++)
            {
                UIElement item=grid.Children[i];
                if(Grid.GetRow(item)!=i/columns) Grid.SetRow(item,i/columns);
                if(Grid.GetColumn(item)!=i%columns) Grid.SetColumn(item,i%columns);
            }
        }

        private Action BuildBuiltInTiles(StackPanel parent,FestivalSettings fest,Action<string> choose)
        {
            var grid = ThemeGrid(219,4);
            var painters = new List<Action>();
            string[,] items = new string[,]
            {
                { "auto",            L.T("set_fest_tile_auto"),            "",                                 "low",  L.T("set_theme_scope_auto") },
                { "ocean",           L.T("set_fest_tile_ocean"),           "__ocean__",                        "med",  L.T("set_theme_scope_hero") },
                { "starry",          L.T("set_fest_tile_starry"),          "__starry__",                       "high", L.T("set_theme_scope_starry") },
                { "christmas",       L.T("set_fest_tile_christmas"),       "GlassDesk.fest.xmas_snowman.png",  "high", L.T("set_theme_scope_hero") },
                { "spring_festival", L.T("set_fest_tile_spring_festival"), "GlassDesk.fest.sf_lantern.png",    "high", L.T("set_theme_scope_hero") },
                { "new_year",        L.T("set_fest_tile_new_year"),        "GlassDesk.fest.ny_popper.png",     "med",  L.T("set_theme_scope_std") },
                { "valentine",       L.T("set_fest_tile_valentine"),       "GlassDesk.fest.val_heart.png",     "med",  L.T("set_theme_scope_std") },
                { "sakura",          L.T("set_fest_tile_sakura"),          "GlassDesk.fest.sakura_branch.png", "med",  L.T("set_theme_scope_std") },
                { "mid_autumn",      L.T("set_fest_tile_mid_autumn"),      "GlassDesk.fest.ma_rabbit.png",     "med",  L.T("set_theme_scope_std") },
                { "halloween",       L.T("set_fest_tile_halloween"),       "GlassDesk.fest.hw_pumpkin.png",    "med",  L.T("set_theme_scope_std") },
                { "naiwa",           L.T("set_fest_tile_naiwa"),           "GlassDesk.naiwa_cut_heart.png",    "med",  L.T("set_theme_scope_audio") },
                { "minecraft",       L.T("set_fest_tile_minecraft"),       "GlassDesk.fest.mc_creeper.png",    "high", L.T("set_theme_scope_hero") }
            };
            for(int i=0;i<items.GetLength(0);i++)
            {
                string key=items[i,0], label=items[i,1], sprite=items[i,2];
                string scope=items[i,4]+" · "+L.T("set_theme_load_"+items[i,3]);
                var tile = new Border
                {
                    CornerRadius=new CornerRadius(10), Padding=new Thickness(10,8,10,8),
                    BorderThickness=new Thickness(1.5), MinHeight=61
                };
                var button=SurfaceButton(tile,label);
                button.Margin=new Thickness(4);
                button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                button.VerticalContentAlignment=VerticalAlignment.Stretch;
                AutomationProperties.SetAutomationId(button,"Theme."+key);
                AutomationProperties.SetHelpText(button,scope);
                IndexRow(label,button);
                var line=new DockPanel { VerticalAlignment=VerticalAlignment.Center };
                var emblem=new Image { Width=30, Height=30, Stretch=Stretch.Uniform, Margin=new Thickness(0,0,10,0) };
                if(sprite=="__ocean__") emblem.Source=OceanTheme.Emblem(false);
                else if(!string.IsNullOrEmpty(sprite) && sprite!="__starry__") emblem.Source=NaiwaAudioPlayer.LoadEmbeddedSprite(sprite);
                RenderOptions.SetBitmapScalingMode(emblem,BitmapScalingMode.HighQuality);
                if(string.IsNullOrEmpty(sprite))
                {
                    var automatic=CreateLinearIcon(IconSparkle,AccentBrush,21);
                    automatic.Margin=new Thickness(4,0,15,0);
                    line.Children.Add(automatic);
                }
                else line.Children.Add(emblem);
                var info=new StackPanel();
                var name=Txt(label,13,TextPrimary,3);
                name.FontWeight=FontWeights.SemiBold;
                info.Children.Add(name);
                var detail=Txt(scope,11.5,TextSecondary,3);
                detail.Margin=new Thickness(0,2,0,0);
                info.Children.Add(detail);
                line.Children.Add(info);
                var tick=CreateLinearIcon(IconCheck,OnAccentBrush,9);
                var check=new Border { Width=15, Height=15, CornerRadius=new CornerRadius(8), Child=tick, Background=AccentBrush,
                    HorizontalAlignment=HorizontalAlignment.Left, VerticalAlignment=VerticalAlignment.Bottom, Margin=new Thickness(17,0,0,0) };
                var frame=new Grid();
                frame.Children.Add(line);
                frame.Children.Add(check);
                tile.Child=frame;
                Action draw=delegate
                {
                    bool selected=fest.Enabled && string.Equals(fest.Mode,key,StringComparison.OrdinalIgnoreCase);
                    name.Foreground=selected ? AccentBrush : TextPrimary;
                    tile.Background=selected ? AccentSoftBg : button.IsMouseOver ? BgHoverBrush : BgWindow;
                    tile.BorderBrush=button.IsKeyboardFocused || selected ? AccentBrush : BorderSubtle;
                    check.Visibility=selected ? Visibility.Visible : Visibility.Collapsed;
                    AutomationProperties.SetItemStatus(button,selected ? L.T("store_in_use_tag") : "");
                };
                painters.Add(draw);
                if(sprite=="__starry__")
                    painters.Add(delegate { emblem.Source=StarryThemeRenderer.GetMiniEmblem(StarryThemeRenderer.ResolveIsDay(fest,DateTime.Now),false); });
                button.MouseEnter+=delegate { draw(); };
                button.MouseLeave+=delegate { draw(); };
                button.GotKeyboardFocus+=delegate { draw(); };
                button.LostKeyboardFocus+=delegate { draw(); };
                button.Click+=delegate { choose(key); };
                grid.Children.Add(button);
            }
            ArrangeThemes(grid,219,4);
            parent.Children.Add(grid);
            return delegate { foreach(Action painter in painters)painter(); };
        }

        private void BuildThemeAudio()
        {
            var audioCard=AddCard(L.T("set_fest_audio_card"));
            var clips=new WrapPanel();
            var random=StoreButton(L.T("set_fest_audio_rnd_btn"),false,IconPlay);
            random.Click+=delegate { NaiwaAudioPlayer.PlayThunderLaugh(); };
            clips.Children.Add(random);
            bool isZh=L.CurrentLanguage.StartsWith("zh",StringComparison.OrdinalIgnoreCase);
            for(int i=0;i<NaiwaAudioPlayer.Clips.Length;i++)
            {
                int index=i;
                string title=isZh ? NaiwaAudioPlayer.Clips[i].Label : L.F("set_fest_clip_fmt",i+1);
                var clip=StoreButton(title,false,IconPlay);
                clip.Click+=delegate { NaiwaAudioPlayer.PlayClipByIndex(index); };
                clips.Children.Add(clip);
            }
            audioCard.Children.Add(clips);
        }
    }
}

