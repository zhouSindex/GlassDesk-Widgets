using System;
using System.Windows;

namespace GlassDesk
{
    public partial class GlassDeskHost
    {
        public void EnsureAllWidgetsVisibleOnMonitors(bool forcePrimary)
        {
            for (int i = 0; i < _dockWins.Count; i++)
            {
                try { _dockWins[i].EnsureVisibleOnConnectedMonitors(forcePrimary); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
            }
            if (_boxWin != null)
            {
                try { _boxWin.EnsureVisibleOnConnectedMonitors(forcePrimary); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
            }
            if (_musicWin != null)
            {
                try { _musicWin.EnsureVisibleOnConnectedMonitors(forcePrimary); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
            }
            if (_clockWin != null)
            {
                try { _clockWin.EnsureVisibleOnConnectedMonitors(forcePrimary); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
            }
            if (_aiQuotaWin != null)
            {
                try { _aiQuotaWin.EnsureVisibleOnConnectedMonitors(forcePrimary); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
            }
            if (_sysMonWin != null)
            {
                try { _sysMonWin.EnsureVisibleOnConnectedMonitors(forcePrimary); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
            }
            if (_settingsWin != null && _settingsWin.IsVisible)
            {
                try
                {
                    Rect sc = NativeMethods.ClampRectToConnectedWorkArea(
                        _settingsWin.Left, _settingsWin.Top, _settingsWin.Width, _settingsWin.Height, _settingsWin, 120.0);
                    _settingsWin.Left = sc.Left;
                    _settingsWin.Top = sc.Top;
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
            }
        }

        public void MoveAllWidgetsToPrimaryScreen()
        {
            Rect pri = NativeMethods.GetPrimaryWorkAreaDip(DockWin);
            for (int i = 0; i < _dockWins.Count; i++)
            {
                ConveyorWindow dw = _dockWins[i];
                if (dw.DockCfg.DrawerMode)
                {
                    dw.EnsureVisibleOnConnectedMonitors(true);
                }
                else
                {
                    double maxW = Math.Max(300.0, pri.Width - 24.0);
                    if (dw.Width > maxW)
                    {
                        dw.SetDockWidth(Math.Round(maxW));
                    }
                    dw.Left = Math.Round(pri.Left + Math.Max(0.0, (pri.Width - dw.Width) * 0.5));
                    dw.Top = Math.Round(Math.Min(pri.Bottom - dw.Height - 16.0, pri.Top + 22.0 + i * 108.0));
                    dw.DockCfg.Left = dw.Left;
                    dw.DockCfg.Top = dw.Top;
                    dw.SyncFrameDecor();
                }
            }
            if (_boxWin != null)
            {
                _boxWin.EnsureVisibleOnConnectedMonitors(true);
            }
            if (_clockWin != null)
            {
                _clockWin.EnsureVisibleOnConnectedMonitors(true);
            }
            if (_musicWin != null)
            {
                _musicWin.EnsureVisibleOnConnectedMonitors(true);
            }
            if (_aiQuotaWin != null)
            {
                _aiQuotaWin.EnsureVisibleOnConnectedMonitors(true);
            }
            if (_sysMonWin != null)
            {
                _sysMonWin.EnsureVisibleOnConnectedMonitors(true);
            }
            AppDataStore.Save(Config);
        }
    }
}
