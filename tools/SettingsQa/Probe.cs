using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;
using GlassDesk;

static class Probe
{
 static T Field<T>(object instance,string name){
    return (T)instance.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(instance);
 }
 static void Assert(bool ok,string message){
    if(!ok)throw new InvalidOperationException(message);
    Console.WriteLine("OK "+message);
 }
 static void Click(ButtonBase b){b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));}
 internal static void Run(SettingsWindow w,Action<int> pump,Action<string> capture){
    var nav=Field<RadioButton[]>(w,"_navRadios");
    var preview=Field<Button>(w,"_previewToggle");
    var tray=Field<Border>(w,"_previewTray");
    var body=Field<ScrollViewer>(w,"_contentScroll");
    var search=Field<TextBox>(w,"_search");
    var clear=Field<Button>(w,"_clear");
    var results=Field<StackPanel>(w,"_results");
    var resultView=Field<ScrollViewer>(w,"_resultView");
    var sections=new HashSet<int>();
    var basket=w.DraftBasket;
    foreach(RadioButton rb in nav){
        Click(rb);pump(35);
        int id=Field<int>(w,"_activeTab");
        string t=AutomationProperties.GetName(rb);
        string actual=Field<TextBlock>(w,"_headerTitle").Text;
        Assert(sections.Add(id)&&rb.IsChecked==true&&t==actual&&body.IsVisible,"navigate "+id+": "+actual);
    }
    Assert(sections.Count==11,"all eleven routes distinct");
    w.SelectAppearanceSubTab(1);pump(50);
    Assert(Field<int>(w,"_activeTab")==6,"legacy theme shortcut");
    w.SelectAppearanceSubTab(0);pump(50);
    Assert(Field<int>(w,"_activeTab")==1,"legacy appearance shortcut");
    double initial=body.ViewportHeight;
    Click(preview);pump(50);
    Assert(!tray.IsVisible&&body.ViewportHeight>initial,"collapse preview");
    capture("collapsed");
    Click(preview);pump(50);
    Assert(tray.IsVisible && Math.Abs(body.ViewportHeight-initial)<2,"restore preview");
    w.SelectTab(5);pump(50);
    body.ScrollToVerticalOffset(Math.Min(225,body.ScrollableHeight));pump(50);
    var saved=body.VerticalOffset;
    w.SelectTab(3);pump(45);
    w.SelectTab(5);pump(45);
    Assert(Math.Abs(body.VerticalOffset-saved)<2,"restore scroll after returning, y="+saved);
    search.Text="NoResults85fcf14";pump(55);
    Assert(resultView.IsVisible&&!body.IsVisible&&results.Children.Count==1&&!(results.Children[0] is Button),"nonmatching query");
    capture("empty-search");
    var escape = new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(w),Environment.TickCount,Key.Escape);
    escape.RoutedEvent = Keyboard.PreviewKeyDownEvent;
    search.RaiseEvent(escape);pump(55);
    Assert(escape.Handled,"Escape routed to search");
    Assert(search.Text==""&&body.IsVisible&&!resultView.IsVisible&&Math.Abs(body.VerticalOffset-saved)<2,"return from search retains viewport");
    var finds=new Dictionary<string,int>();
    finds[L.T("sys_computer")]=5;
    finds[L.T("sys_bin")]=5;
    finds[L.T("studio_quota")]=3;
    finds[L.T("studio_font")]=7;
    finds[L.T("studio_recovery")]=9;
    finds[L.T("ocean_encounters")]=6;
    finds[L.T("set_card_update")]=10;
    foreach(var pair in finds){
      search.Text=pair.Key;pump(35);
      Button target=null;
      foreach(var element in results.Children){
        var b=element as Button;
        if(b!=null && (AutomationProperties.GetName(b)==pair.Key || AutomationProperties.GetName(b).EndsWith(" · "+pair.Key))){target=b;break;}
      }
      Assert(target!=null,"match "+pair.Key);
      Click(target);pump(60);
      Assert(Field<int>(w,"_activeTab")==pair.Value&&body.IsVisible&&!resultView.IsVisible,"result opens "+pair.Value+", y="+body.VerticalOffset);
    }
    search.Text=L.T("sys_computer");pump(45);
    var enter = new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(w),Environment.TickCount,Key.Enter);
    enter.RoutedEvent = Keyboard.PreviewKeyDownEvent;
    search.RaiseEvent(enter);pump(55);
    Assert(enter.Handled && Field<int>(w,"_activeTab")==5 && !resultView.IsVisible,"Enter opens first search match");
    search.Text=L.T("studio_dock");pump(50);
    capture("search");
    var pageEnter = new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(w),Environment.TickCount,Key.Enter);
    pageEnter.RoutedEvent=Keyboard.PreviewKeyDownEvent;
    search.RaiseEvent(pageEnter);pump(65);
    Assert(pageEnter.Handled && Field<int>(w,"_activeTab")==5 && !resultView.IsVisible && body.VerticalOffset<1,
        "exact page title opens the top of the page ahead of related actions");
    search.Text=L.T("studio_dock");pump(35);
    Click(clear);pump(50);
    Assert(search.Text==""&&!resultView.IsVisible,"clear button");
    Assert(object.ReferenceEquals(w.DraftBasket,basket),"retained draft basket");
 }
}
