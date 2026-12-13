using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using GlassDesk;

namespace GlassDeskTests
{
    internal static partial class Program
    {
        private static SettingsWindow Studio(GlassDeskHost host)
        {
            var w = new SettingsWindow(host, SettingsWindow.TabSystem, host.Config.Dock.Id);
            // These tests use the built-in fallback list; they must not initiate a catalog fetch.
            typeof(SettingsWindow).GetField("_storeCatalogFetched",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(w,true);
            w.Width=760; w.Height=500;
            return w;
        }

        private static void SettingsRoutes(string sandbox)
        {
            var host = IsolatedHost(Path.Combine(sandbox,"studio-routes"));
            var w = Studio(host);
            try
            {
                ShowIsolated(w);
                var seen = new HashSet<int>();
                var buttons = Field<RadioButton[]>(w,"_navRadios");
                foreach (var button in buttons)
                {
                    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Pump(15);
                    string name = AutomationProperties.GetName(button);
                    int current = Field<int>(w,"_activeTab");
                    Assert(seen.Add(current) && !string.IsNullOrEmpty(name) && !name.StartsWith("studio_"),"invalid section " + name);
                    Assert(button.IsChecked==true && Field<TextBlock>(w,"_headerTitle").Text==name,"section heading");
                    Assert(Field<StackPanel>(w,"_contentHost").Children.Count>0,"empty section "+name);
                    Assert(Field<ScrollViewer>(w,"_contentScroll").ViewportHeight>55,"no scroll viewport "+name);
                    bool preview = current==SettingsWindow.TabAppearance || current==SettingsWindow.TabThemes;
                    Assert(Field<Border>(w,"_previewTray").IsVisible==preview,"preview on wrong page");
                }
                Assert(seen.Count>=11 && seen.Contains(SettingsWindow.TabDock) && seen.Contains(SettingsWindow.TabWidgets)
                    && seen.Contains(SettingsWindow.TabFileBox) && seen.Contains(SettingsWindow.TabLanguage),"settings routes lost");
                w.SelectAppearanceSubTab(1);
                Assert(Field<int>(w,"_activeTab")==SettingsWindow.TabThemes,"legacy theme entry");
                w.SelectAppearanceSubTab(0);
                Assert(Field<int>(w,"_activeTab")==SettingsWindow.TabAppearance,"legacy appearance entry");
                Assert(!Field<Border>(w,"_footerBar").IsVisible,"visiting pages changed options");
            }
            finally { w.ForceCloseWithoutPrompt(); }
        }

        private static void SettingsEditing(string sandbox)
        {
            var host = IsolatedHost(Path.Combine(sandbox,"studio-edit"));
            var w = Studio(host);
            try
            {
                ShowIsolated(w);
                int previous = host.Config.Typography.Body.Scale;
                var draft = w.DraftBasket;
                draft.Typography.Body.Scale=previous==125 ? 104 : 125;
                w.SelectTab(SettingsWindow.TabFonts);
                var search=Field<TextBox>(w,"_search");
                search.Text=L.T("sys_bin");
                var list=Field<StackPanel>(w,"_results");
                var matches=list.Children.OfType<Button>().Where(b=>AutomationProperties.GetName(b).EndsWith(L.T("sys_bin"))).ToList();
                Assert(matches.Count==1,"system item must have one settings route");
                matches[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Pump(30);
                Assert(Field<int>(w,"_activeTab")==SettingsWindow.TabDock && search.Text=="","search failed to navigate");
                Assert(w.DraftBasket==draft && host.Config.Typography.Body.Scale==previous,"search applied draft");
                Assert(Field<Border>(w,"_footerBar").IsVisible,"draft was discarded");
                search.Text=L.T("studio_dock");
                var top = list.Children.OfType<Button>().First();
                Assert(AutomationProperties.GetName(top)==L.T("studio_dock"),
                    "full page name should outrank a partial action match");
                search.Text="not-a-setting-dceb17";
                Assert(list.Children.Count==1 && !(list.Children[0] is Button),"empty query result");
                search.Clear();
                w.SelectTab(SettingsWindow.TabThemes);
                w.SelectTab(SettingsWindow.TabSystem);
                Field<Button>(w,"_revertBtn").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Pump(35);
                Assert(draft.Typography.Body.Scale==previous && host.Config.Typography.Body.Scale==previous,"revert leaked");
                Assert(!Field<Border>(w,"_footerBar").IsVisible,"footer remained after revert");
            }
            finally { w.ForceCloseWithoutPrompt(); }
            Assert(AppDataStore.EditingBaseline==null && AppDataStore.EditingConfig==null,"settings session retained");
        }
    }
}