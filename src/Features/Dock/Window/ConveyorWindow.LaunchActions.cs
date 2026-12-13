using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace GlassDesk
{
    public partial class ConveyorWindow
    {
        internal void AddLaunchActions(ContextMenu menu,DockItemConfig item,Action dismiss)
        {
            if(item==null || !item.IsFileSystem)return;
            var group=new MenuItem{ Header=L.T("dock_path_entry") };
            Action<string,Action> command=delegate(string label,Action action)
            {
                var option=new MenuItem { Header=L.T(label) };
                option.Click+=delegate
                {
                    if(dismiss!=null)dismiss();
                    if(!_dockCfg.Items.Contains(item))return;
                    try { action(); }
                    catch(Exception ex) { ShowLaunchError(item,ex.Message); }
                };
                group.Items.Add(option);
            };
            command("dock_launch_check",delegate{InspectLaunch(item,null);});
            command("dock_path_fix",delegate{EditLaunch(item,false,false);});
            if(item.LaunchOptions!=null && !string.IsNullOrEmpty(item.LaunchOptions.Entry))
                command("dock_path_reset",delegate{EditLaunch(item,false,true);});
            if(string.Equals(Path.GetExtension(DockLaunchPlan.EntryOf(item)),".lnk",StringComparison.OrdinalIgnoreCase))
            {
                group.Items.Add(new Separator());
                command("dock_window_bind",delegate{EditLaunch(item,true,false);});
                if(item.LaunchOptions!=null && !string.IsNullOrEmpty(item.LaunchOptions.WindowExe))
                    command("dock_window_clear",delegate{EditLaunch(item,true,true);});
            }
            menu.Items.Add(group);
        }
        private void ShowLaunchError(DockItemConfig item,string error)
        {
            MessageBox.Show(L.F("dlg_open_fail_msg",item.DisplayName,error),
                L.T("dlg_launch_fail_title"),MessageBoxButton.OK,MessageBoxImage.Warning);
        }
        private void InspectLaunch(DockItemConfig item,DockLaunchPlan plan)
        {
            if(!_dockCfg.Items.Contains(item))return;
            _isModalDialogOpen=true;
            try
            {
                plan=plan??DockLaunchPlan.Read(item);
                string caption=L.T("dock_launch_check")+" · "+item.DisplayName;
                if(plan.Start!=null)
                    MessageBox.Show(plan.Describe(),caption,MessageBoxButton.OK,MessageBoxImage.Information);
                else if(MessageBox.Show(plan.Describe()+"\n\n"+L.T("dock_path_fix"),caption,
                    MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes)
                    EditLaunch(item,false,false);
            }
            catch(Exception ex){ShowLaunchError(item,ex.Message);}
            finally {_isModalDialogOpen=false;}
        }
        private void EditLaunch(DockItemConfig item,bool windowOnly,bool reset)
        {
            _isModalDialogOpen=true;
            try
            {
                string selected=null;
                if(!reset)
                {
                    var dialog=new OpenFileDialog
                    {
                        Title=L.T(windowOnly?"dock_bind_title":"dock_path_fix")+" · "+item.DisplayName,
                        Filter=windowOnly?"EXE (*.exe)|*.exe":"EXE, LNK, URL (*.exe;*.lnk;*.url)|*.exe;*.lnk;*.url",
                        DereferenceLinks=false,Multiselect=false
                    };
                    if(dialog.ShowDialog()!=true)return;
                    selected=dialog.FileName;
                }
                string error;
                bool saved=windowOnly?DockBinding.Window(_config,item,selected,out error)
                    :DockBinding.Entry(_config,item,selected,out error);
                if(!saved){ShowLaunchError(item,error);return;}
                _iconCache.Clear();
                _reflectionCache.Clear();
                RebuildTrackPreservingScroll();
                if(_allIconsPopup!=null)_allIconsPopup.RefreshIfOpen();
                DesignTokens.ShowToast(windowOnly && !reset?L.F("dock_bind_ok",item.DisplayName):L.T("dock_path_saved"),null,null,4500);
            }
            finally { _isModalDialogOpen=false; }
        }
    }
}
