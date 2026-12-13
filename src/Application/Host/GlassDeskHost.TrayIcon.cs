using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows;
using Forms = System.Windows.Forms;

namespace GlassDesk
{
    public partial class GlassDeskHost
    {
        public void ShowTrayBalloon(string title, string text)
        {
            if (_trayIcon == null) return;
            try
            {
                _trayIcon.BalloonTipTitle = title ?? AppInfo.ShortVersion;
                _trayIcon.BalloonTipText = text ?? "";
                _trayIcon.BalloonTipIcon = Forms.ToolTipIcon.Info;
                _trayIcon.ShowBalloonTip(4000);
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
        }

        public void RefreshTrayIconPublic()
        {
            UpdateTrayIconColor();
        }

        private void SetupTrayIcon()
        {
            _trayIcon = new Forms.NotifyIcon();
            string trayTip = L.T("tray_tip");
            if (trayTip.Length > 63) trayTip = trayTip.Substring(0, 63);
            _trayIcon.Text = trayTip;
            UpdateTrayIconColor();
            _trayIcon.Visible = true;

            _trayMenu = new Forms.ContextMenuStrip();
            _trayMenu.Opening += delegate { RebuildTrayMenu(); };
            _trayIcon.ContextMenuStrip = _trayMenu;

            _trayIcon.DoubleClick += delegate
            {
                Application.Current.Dispatcher.Invoke(new Action(BringVisibleToFrontTemporarily));
            };
        }

        private void UpdateTrayIconColor()
        {
            if (_trayIcon == null) return;
            try
            {
                byte r, g, b;
                ThemeEngine.ResolveRgb(Config.GlobalTheme.ColorPreset, Config.GlobalTheme.CustomHex, out r, out g, out b);
                uint rgbKey = ((uint)r << 16) | ((uint)g << 8) | (uint)b;
                if (rgbKey == _lastTrayRgbKey && _trayIcon.Icon != null)
                {
                    return;
                }
                _lastTrayRgbKey = rgbKey;

                IntPtr newHIcon;
                Icon nextIcon = CreateTrayIcon(r, g, b, out newHIcon);
                Icon old = _trayIcon.Icon;
                IntPtr oldHIcon = _lastTrayHIcon;
                _trayIcon.Icon = nextIcon;
                _lastTrayHIcon = newHIcon;
                if (old != null) old.Dispose();
                if (oldHIcon != IntPtr.Zero)
                {
                    try { NativeMethods.DestroyIcon(oldHIcon); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
        }

        private static Bitmap CreateSwatchBitmap(byte r, byte g, byte b)
        {
            Bitmap bmp = new Bitmap(14, 14);
            using (Graphics gr = Graphics.FromImage(bmp))
            {
                gr.SmoothingMode = SmoothingMode.AntiAlias;
                using (SolidBrush br = new SolidBrush(Color.FromArgb(r, g, b)))
                {
                    gr.FillRectangle(br, 1, 1, 12, 12);
                }
                using (Pen pen = new Pen(Color.FromArgb(140, 110, 110, 120), 1f))
                {
                    gr.DrawRectangle(pen, 1, 1, 11, 11);
                }
            }
            return bmp;
        }

        private static Icon CreateTrayIcon(ThemeSettings theme)
        {
            byte r, g, b;
            ThemeEngine.ResolveRgb(theme.ColorPreset, theme.CustomHex, out r, out g, out b);
            IntPtr hIcon;
            return CreateTrayIcon(r, g, b, out hIcon);
        }

        private static Icon CreateTrayIcon(byte r, byte g, byte b, out IntPtr hIcon)
        {
            Color c1 = Color.FromArgb(245, Math.Min(255, r + 28), Math.Min(255, g + 28), Math.Min(255, b + 28));
            Color c2 = Color.FromArgb(255, Math.Max(0, r - 30), Math.Max(0, g - 30), Math.Max(0, b - 30));

            using (Bitmap bmp = new Bitmap(32, 32))
            {
                using (Graphics gr = Graphics.FromImage(bmp))
                {
                    gr.SmoothingMode = SmoothingMode.AntiAlias;
                    using (LinearGradientBrush br = new LinearGradientBrush(new Rectangle(2, 2, 28, 28), c1, c2, 45f))
                    {
                        gr.FillRectangle(br, 2, 2, 28, 28);
                    }
                    using (SolidBrush w = new SolidBrush(Color.FromArgb(235, 255, 255, 255)))
                    {
                        gr.FillRectangle(w, 6, 7, 20, 4);
                        for (int row = 0; row < 2; row++)
                        {
                            for (int col = 0; col < 3; col++)
                            {
                                gr.FillRectangle(w, 7 + col * 7, 15 + row * 6, 4, 4);
                            }
                        }
                    }
                }
                hIcon = bmp.GetHicon();
                return Icon.FromHandle(hIcon);
            }
        }
    }
}
