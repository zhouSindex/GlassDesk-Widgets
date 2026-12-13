using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;

namespace GlassDesk
{
    public partial class FileBoxWindow
    {
        private void OnBoxDragEnter(object sender, DragEventArgs e) { UpdateDropFeedback(e); e.Handled = true; }
        private void OnBoxDragOver(object sender, DragEventArgs e) { UpdateDropFeedback(e); e.Handled = true; }
        private void OnBoxDragLeave(object sender, DragEventArgs e) { _dropOverlay.Visibility = Visibility.Collapsed; }

        private static Border MakeDropModePill(string label)
        {
            return new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(8, 3, 8, 3),
                Margin = new Thickness(3, 2, 3, 2),
                Background = new SolidColorBrush(MediaColor.FromArgb(80, 18, 16, 30)),
                BorderBrush = new SolidColorBrush(MediaColor.FromArgb(145, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Child = new TextBlock
                {
                    Text = label,
                    FontSize = 10.5,
                    FontFamily = L.GetUiFontFamily(),
                    Foreground = MediaBrushes.White
                }
            };
        }

        private void HighlightDropPill(string activeMode)
        {
            SolidColorBrush actBg = new SolidColorBrush(MediaColor.FromArgb(228, 126, 86, 216));
            SolidColorBrush idleBg = new SolidColorBrush(MediaColor.FromArgb(82, 18, 16, 30));
            if (_dropPillMove != null) _dropPillMove.Background = (activeMode == "move") ? actBg : idleBg;
            if (_dropPillCopy != null) _dropPillCopy.Background = (activeMode == "copy") ? actBg : idleBg;
            if (_dropPillLink != null) _dropPillLink.Background = (activeMode == "shortcut") ? actBg : idleBg;
        }

        private string ResolveDropModeFromKeys(DragEventArgs e, out bool hasExplicitModifier)
        {
            bool isAlt = (e.KeyStates & DragDropKeyStates.AltKey) == DragDropKeyStates.AltKey;
            bool isCtrl = (e.KeyStates & DragDropKeyStates.ControlKey) == DragDropKeyStates.ControlKey;
            bool isShift = (e.KeyStates & DragDropKeyStates.ShiftKey) == DragDropKeyStates.ShiftKey;
            if (isAlt || (isCtrl && isShift)) { hasExplicitModifier = true; return "shortcut"; }
            if (isCtrl) { hasExplicitModifier = true; return "copy"; }
            if (isShift) { hasExplicitModifier = true; return "move"; }
            hasExplicitModifier = false;
            return (_boxCfg != null && !string.IsNullOrEmpty(_boxCfg.DropActionDefault)) ? _boxCfg.DropActionDefault : "ask";
        }

        private void UpdateDropFeedback(DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Length > 0 && Array.TrueForAll(files, IsInsideStorage))
                {
                    e.Effects = DragDropEffects.None;
                    _dropOverlay.Visibility = Visibility.Collapsed;
                    return;
                }
                bool explicitMod;
                string mode = ResolveDropModeFromKeys(e, out explicitMod);
                if (mode == "shortcut")
                {
                    e.Effects = DragDropEffects.Link;
                    _dropHintText.Text = L.T("box_drop_link");
                }
                else if (mode == "copy")
                {
                    e.Effects = DragDropEffects.Copy;
                    _dropHintText.Text = L.T("box_drop_copy");
                }
                else if (mode == "move")
                {
                    e.Effects = DragDropEffects.Move;
                    _dropHintText.Text = L.T("box_drop_move");
                }
                else
                {
                    e.Effects = DragDropEffects.Copy;
                    _dropHintText.Text = L.T("box_drop_ask_hint");
                }
                HighlightDropPill(mode);
                if (_dropTargetText != null)
                {
                    _dropTargetText.Text = L.F("box_drop_target_fmt", _boxCfg.StoragePath ?? "");
                }
                _dropOverlay.Visibility = Visibility.Visible;
            }
            else
            {
                e.Effects = DragDropEffects.None;
                _dropOverlay.Visibility = Visibility.Collapsed;
            }
        }

        private void OnBoxDrop(object sender, DragEventArgs e)
        {
            _dropOverlay.Visibility = Visibility.Collapsed;
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length == 0) return;

            bool explicitMod;
            string mode = ResolveDropModeFromKeys(e, out explicitMod);
            e.Handled = true;

            // Defer modal choice slightly outside OLE DoDragDrop callback so Explorer cursor unlocks immediately
            string[] capturedFiles = (string[])files.Clone();
            if (mode == "ask" && !explicitMod)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _isModalDialogOpen = true;
                    try
                    {
                        FileBoxDropChoiceDialog dlg = new FileBoxDropChoiceDialog(capturedFiles, _boxCfg.StoragePath);
                        if (dlg.ShowDialog() == true && !string.IsNullOrEmpty(dlg.ChosenAction))
                        {
                            if (dlg.RememberChoice)
                            {
                                _boxCfg.DropActionDefault = dlg.ChosenAction;
                                AppDataStore.Save(_config);
                            }
                            ImportPathsIntoStorage(capturedFiles, dlg.ChosenAction);
                        }
                    }
                    finally
                    {
                        _isModalDialogOpen = false;
                        _openedByFileDrag = false;
                    }
                }));
                return;
            }

            ImportPathsIntoStorage(capturedFiles, mode);
            _openedByFileDrag = false;
        }
    }
}
