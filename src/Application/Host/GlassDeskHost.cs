using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using Forms = System.Windows.Forms;

namespace GlassDesk
{
    public partial class GlassDeskHost
    {
        public GlassDeskConfig Config { get; private set; }
        private List<ConveyorWindow> _dockWins = new List<ConveyorWindow>();
        private FileBoxWindow _boxWin;
        private MusicWidgetWindow _musicWin;
        private ClockWidgetWindow _clockWin;
        private AiQuotaWidgetWindow _aiQuotaWin;
        private SystemMonitorWidgetWindow _sysMonWin;
        private SettingsWindow _settingsWin;
        private Forms.NotifyIcon _trayIcon;

        private Forms.ContextMenuStrip _trayMenu;
        private System.Windows.Threading.DispatcherTimer _taskbarDebounceTimer;
        private string _pendingTaskbarHex = null;
        private System.Windows.Threading.DispatcherTimer _fullscreenMonitorTimer;
        private System.Windows.Threading.DispatcherTimer _displayRecoverTimer;
        private bool _systemEventsHooked = false;
        private bool _lastObservedStarryDay = false;
        private string _lastObservedAutoFestKey = "";
        private bool _lastObservedSysDark = false;
        private IntPtr _lastTrayHIcon = IntPtr.Zero;
        private uint _lastTrayRgbKey = 0xFFFFFFFFu;

        private bool _hasRestoredOnExit = false;
        private bool _suppressRestoreOnExit = false;
        public AutoUpdater Updater { get; private set; }

        private EventWaitHandle _externalExitEvent;
        private volatile bool _stopExitListener = false;

        internal List<ConveyorWindow> DockWins { get { return _dockWins; } }
        internal ConveyorWindow DockWin { get { return (_dockWins.Count > 0) ? _dockWins[0] : null; } }
        internal FileBoxWindow BoxWin { get { return _boxWin; } }
        internal MusicWidgetWindow MusicWin { get { return _musicWin; } }
        internal ClockWidgetWindow ClockWin { get { return _clockWin; } }
        internal AiQuotaWidgetWindow AiQuotaWin { get { return _aiQuotaWin; } }
        internal SystemMonitorWidgetWindow SystemMonitorWin { get { return _sysMonWin; } }

        internal ConveyorWindow FindDockById(string dockId)
        {
            if (string.IsNullOrEmpty(dockId)) return DockWin;
            for (int i = 0; i < _dockWins.Count; i++)
            {
                if (string.Equals(_dockWins[i].DockCfg.Id, dockId, StringComparison.OrdinalIgnoreCase))
                {
                    return _dockWins[i];
                }
            }
            return DockWin;
        }

        private void ApplyThemeToAllDocks()
        {
            for (int i = 0; i < _dockWins.Count; i++) _dockWins[i].ApplyTheme();
            if (_musicWin != null) _musicWin.ApplyTheme();
            if (_clockWin != null) _clockWin.ApplyTheme();
            if (_aiQuotaWin != null) _aiQuotaWin.ApplyTheme();
            if (_sysMonWin != null) _sysMonWin.ApplyTheme();
        }

        private void SetExternalGuardAllDocks(bool active)
        {
            for (int i = 0; i < _dockWins.Count; i++) _dockWins[i].SetExternalDialogGuard(active);
        }

        public void NotifySettingsChanged()
        {
            if (_settingsWin != null && _settingsWin.IsVisible)
            {
                _settingsWin.RefreshFromExternalChange();
            }
        }

        private void BeginInvokeUI(Action action)
        {
            try
            {
                if (Application.Current != null && Application.Current.Dispatcher != null)
                {
                    Application.Current.Dispatcher.BeginInvoke(action);
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
        }

        private void InvokeUI(Action action)
        {
            if (Application.Current != null)
            {
                Application.Current.Dispatcher.Invoke(action);
            }
        }
    }
}
