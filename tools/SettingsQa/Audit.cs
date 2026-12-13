using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Automation;

static class Audit {
 static int inspected, errors, hints;
 static FrameworkElement root;
 static ScrollViewer body;
 static StreamWriter file;
 static bool IsTab(FrameworkElement e){return e.Focusable && KeyboardNavigation.GetIsTabStop(e);}
 static string Trim(string text){
    if(text==null)return "";
    return text.Replace('\r',' ').Replace('\n',' ').Replace('\t',' ');
 }
 static string Label(FrameworkElement e){
    if(e is TextBlock)return Trim(((TextBlock)e).Text);
    string name=AutomationProperties.GetName(e);
    if(!string.IsNullOrEmpty(name))return Trim(name);
    if(e.ToolTip is string)return Trim((string)e.ToolTip);
    var q=new Queue<DependencyObject>();
    q.Enqueue(e);
    while(q.Count>0){
      var item=q.Dequeue();
      if(item is TextBlock)return Trim(((TextBlock)item).Text);
      for(int j=0;j<VisualTreeHelper.GetChildrenCount(item);j++)q.Enqueue(VisualTreeHelper.GetChild(item,j));
    }
    return "";
 }
 static void Walk(DependencyObject o,bool nestedHorizontal,bool inBody){
    var e=o as FrameworkElement;
    if(e!=null){
      if(e.Visibility!=Visibility.Visible || e.Opacity<.02)return;
      if(e==body)inBody=true;
      var sc=e as ScrollViewer;
      if(sc!=null && sc!=body && sc.ScrollableWidth>1)nestedHorizontal=true;
      bool control=e is ButtonBase || e is Slider || e is ComboBox || e is System.Windows.Controls.TextBox;
      var text=e as TextBlock;
      if((control||text!=null) && e.RenderSize.Width>0 && e.RenderSize.Height>0){
        var bounds=e.TransformToAncestor(root).TransformBounds(new Rect(e.RenderSize));
        string note="";
        if(!nestedHorizontal && (bounds.Left< -2.5||bounds.Right>root.ActualWidth+2.5))note="overflow";
        if(inBody){
            var content=body.Content as FrameworkElement;
            if(content!=null&&!nestedHorizontal&&e.IsDescendantOf(content)){
                Rect area=content.TransformToAncestor(root).TransformBounds(new Rect(content.RenderSize));
                if(bounds.Left<area.Left-2.5||bounds.Right>area.Right+2.5)note="overflow";
            }
        }
        double needed=0;
        if(text!=null&&!string.IsNullOrWhiteSpace(text.Text)){
          var refText=new TextBlock{Text=text.Text,FontFamily=text.FontFamily,FontStyle=text.FontStyle,FontWeight=text.FontWeight,FontStretch=text.FontStretch,FontSize=text.FontSize,TextWrapping=text.TextWrapping,LineHeight=text.LineHeight,LineStackingStrategy=text.LineStackingStrategy,Padding=text.Padding};
          bool single=text.TextWrapping==TextWrapping.NoWrap;
          refText.Measure(new Size(single?double.PositiveInfinity:text.ActualWidth+1,double.PositiveInfinity));
          needed=single?refText.DesiredSize.Width:refText.DesiredSize.Height;
          if(note.Length==0 && needed>(single?text.ActualWidth:text.ActualHeight)+3)
             note=text.TextTrimming==TextTrimming.None?"clipped?":"ellipsis";
        }
        if(text!=null&&!nestedHorizontal && note.Length==0){
            for(DependencyObject p=e;p!=null && p!=root;p=VisualTreeHelper.GetParent(p)){
               var v=p as FrameworkElement;if(v==null)continue;
               Geometry clip=VisualTreeHelper.GetClip(v);
               if(clip==null)continue;
               Rect c=v.TransformToAncestor(root).TransformBounds(clip.Bounds);
               if(bounds.Left<c.Left-3 ||bounds.Right>c.Right+3){note="clip-x?";break;}
            }
        }
        if(note=="overflow"||note=="clipped?"||note=="clip-x?")errors++;else if(note.Length>0)hints++;
        inspected++;
        file.WriteLine("{0}\t{1}\t{2:f1}\t{3:f1}\t{4:f1}\t{5:f1}\t{6:f1}\t{7}\t{8}\t{9}\t{10}",note,e.GetType().Name,bounds.X,bounds.Y,bounds.Width,bounds.Height,needed,inBody?"content":"shell",IsTab(e),e.IsEnabled,Label(e));
      }
    }
    for(int j=0;j<VisualTreeHelper.GetChildrenCount(o);j++)Walk(VisualTreeHelper.GetChild(o,j),nestedHorizontal,inBody);
 }
 internal static void Check(FrameworkElement element, ScrollViewer viewer,string name){
   errors=hints=inspected=0;root=element;body=viewer;
   using(file=new StreamWriter(name+".tsv",false,new System.Text.UTF8Encoding(true))){
       file.WriteLine("status\tkind\tx\ty\tw\th\tneeded\tarea\ttabStop\tenabled\tlabel");
       Walk(root,false,false);
   }
   Console.Write("elements={0} check={1} ellipses={2} ",inspected,errors,hints);
 }
}
