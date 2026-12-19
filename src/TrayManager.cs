using System;
using System.Drawing;
using System.Windows.Forms;

namespace PrePlay
{
    public class TrayManager : IDisposable
    {
        private readonly NotifyIcon _notifyIcon;
        private readonly ContextMenuStrip _menu;
        private readonly ToolStripMenuItem _toggleModeItem;
        private readonly ToolStripMenuItem _restoreOnExitItem;
        private readonly ToolStripMenuItem _autoSteamItem;
        private readonly ToolStripMenuItem _showWindowItem;
        private readonly ToolStripMenuItem _exitItem;
        private readonly Font _boldFont;
        private Icon _idleIcon;
        private Icon _activeIcon;
        private bool _disposed;

        public event Action ToggleGameModeRequested;
        public event Action<bool> RestoreOnExitChanged;
        public event Action<bool> AutoSteamChanged;
        public event Action ShowWindowRequested;
        public event Action ExitRequested;

        public TrayManager()
        {
            _idleIcon = IconHelper.CreateTrayIcon(false);
            _activeIcon = IconHelper.CreateTrayIcon(true);

            _menu = new ContextMenuStrip();
            _menu.ShowImageMargin = false;

            _toggleModeItem = new ToolStripMenuItem(Strings.Get("TrayToggleStart"));
            _boldFont = new Font(_toggleModeItem.Font, FontStyle.Bold);
            _toggleModeItem.Font = _boldFont;
            _toggleModeItem.Click += delegate
            {
                if (ToggleGameModeRequested != null) ToggleGameModeRequested();
            };

            _restoreOnExitItem = new ToolStripMenuItem(Strings.Get("TrayRestoreOnExit"));
            _restoreOnExitItem.CheckOnClick = true;
            _restoreOnExitItem.Checked = true;
            _restoreOnExitItem.Click += delegate
            {
                if (RestoreOnExitChanged != null) RestoreOnExitChanged(_restoreOnExitItem.Checked);
            };

            _autoSteamItem = new ToolStripMenuItem(Strings.Get("TrayAutoSteam"));
            _autoSteamItem.CheckOnClick = true;
            _autoSteamItem.Checked = false;
            _autoSteamItem.Click += delegate
            {
                if (AutoSteamChanged != null) AutoSteamChanged(_autoSteamItem.Checked);
            };

            _showWindowItem = new ToolStripMenuItem(Strings.Get("TrayShowWindow"));
            _showWindowItem.Click += delegate
            {
                if (ShowWindowRequested != null) ShowWindowRequested();
            };

            _exitItem = new ToolStripMenuItem(Strings.Get("TrayExit"));
            _exitItem.Click += delegate
            {
                if (ExitRequested != null) ExitRequested();
            };

            _menu.Items.Add(_toggleModeItem);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_restoreOnExitItem);
            _menu.Items.Add(_autoSteamItem);
            _menu.Items.Add(_showWindowItem);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_exitItem);

            _notifyIcon = new NotifyIcon
            {
                Icon = _idleIcon,
                Text = Strings.Get("TrayTooltipReady"),
                ContextMenuStrip = _menu,
                Visible = true
            };

            _notifyIcon.DoubleClick += delegate
            {
                if (ShowWindowRequested != null) ShowWindowRequested();
            };
        }

        public void UpdateState(bool isGameModeActive, bool restoreOnExit, string summaryLine)
        {
            UpdateState(isGameModeActive, restoreOnExit, _autoSteamItem != null && _autoSteamItem.Checked, summaryLine);
        }

        public void UpdateState(bool isGameModeActive, bool restoreOnExit, bool autoSteam, string summaryLine)
        {
            if (_disposed) return;

            _notifyIcon.Icon = isGameModeActive ? _activeIcon : _idleIcon;
            _toggleModeItem.Text = isGameModeActive ? Strings.Get("TrayToggleStop") : Strings.Get("TrayToggleStart");
            _restoreOnExitItem.Text = Strings.Get("TrayRestoreOnExit");
            _restoreOnExitItem.Checked = restoreOnExit;
            _autoSteamItem.Text = Strings.Get("TrayAutoSteam");
            _autoSteamItem.Checked = autoSteam;
            _showWindowItem.Text = Strings.Get("TrayShowWindow");
            _exitItem.Text = Strings.Get("TrayExit");

            string tooltip = isGameModeActive
                ? (Strings.Get("TrayTooltipActive") + (string.IsNullOrEmpty(summaryLine) ? "" : "\n" + summaryLine))
                : Strings.Get("TrayTooltipReady");

            if (tooltip.Length > 63)
                tooltip = tooltip.Substring(0, 60) + "...";

            _notifyIcon.Text = tooltip;
        }

        public void ShowNotification(string title, string message, ToolTipIcon icon = ToolTipIcon.Info)
        {
            if (_disposed) return;
            try
            {
                _notifyIcon.ShowBalloonTip(3500, title, message, icon);
            }
            catch { }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try
            {
                _notifyIcon.Visible = false;
                _notifyIcon.Dispose();
                _menu.Dispose();
                if (_boldFont != null) _boldFont.Dispose();
                if (_idleIcon != null) _idleIcon.Dispose();
                if (_activeIcon != null) _activeIcon.Dispose();
            }
            catch { }
        }
    }
}
