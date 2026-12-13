using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;

namespace GlassDesk
{
    public sealed class DockBehaviorSnapshot
    {
        public string DockId;
        public bool Visible;
        public bool DrawerMode;
        public bool PinToDesktop;
        public bool Locked;
        public bool HideAppNames;
        public bool ShowNameBadge;
        public bool LoopScrolling;
        public bool StaticPagedMode;
        public bool Paused;
        public double Speed;
        public int Direction;
        public bool AutoCollectAndRestoreDesktop;
        public bool WatchdogRestoreOnKill;
        public bool AutoScaleToScreen;
        public int ScalePercent;

        public static DockBehaviorSnapshot FromDock(DockSettings d)
        {
            return new DockBehaviorSnapshot
            {
                DockId = d.Id,
                Visible = d.Visible,
                DrawerMode = d.DrawerMode,
                PinToDesktop = d.PinToDesktop,
                Locked = d.Locked,
                HideAppNames = d.HideAppNames,
                ShowNameBadge = d.ShowNameBadge,
                LoopScrolling = d.LoopScrolling,
                StaticPagedMode = d.StaticPagedMode,
                Paused = d.Paused,
                Speed = d.Speed,
                Direction = d.Direction,
                AutoCollectAndRestoreDesktop = d.AutoCollectAndRestoreDesktop,
                WatchdogRestoreOnKill = d.WatchdogRestoreOnKill,
                AutoScaleToScreen = d.AutoScaleToScreen,
                ScalePercent = d.ScalePercent
            };
        }
    }

}
