using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace PrePlay
{
    public enum SteamReconcileAction
    {
        None = 0,
        StartGameMode = 1,
        StopGameMode = 2
    }

    public partial class MainWindow : Window
    {
        private readonly ConfigManager _configManager;
        private readonly ProcessManager _processManager;
        private readonly TrayManager _trayManager;
        private readonly SteamWatcher _steamWatcher;
        private readonly GameModeController _gameModeController;

        private AppConfig _config;
        private GameModeSession _session;
        private List<RunningAppGroup> _runningApps = new List<RunningAppGroup>();
        private Dictionary<string, SavedAppRule> _savedRules = new Dictionary<string, SavedAppRule>(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, SavedAppRule> _ignoredApps = new Dictionary<string, SavedAppRule>(StringComparer.OrdinalIgnoreCase);
        private List<ClosedAppRecord> _failedRestoreApps = new List<ClosedAppRecord>();
        private SystemMemoryInfo _lastMemInfo = new SystemMemoryInfo();

        private readonly DispatcherTimer _refreshTimer;
        private readonly ImageSource _idleWindowIcon;
        private readonly ImageSource _activeWindowIcon;

        private bool _isBusy;
        private bool _isScanning;
        private bool _isReallyExiting;
        private bool _showRunningWhileActive;
        private bool _suppressToggleEvent;
        private bool _suppressAutoSteamEvent;
        private bool _suppressStartWithWindowsEvent;
        private CheckBox _startWithWindowsCheck;
        private CheckBox _gracefulCloseCheck;
        private CheckBox _minimizeToTrayCheck;
        private bool _shownMinimizeBalloon;
        private string _mouseDownRowKey;
        private string _lastClickedRowKey;
        private int _pendingSteamStartAppId;
        private string _pendingSteamStartName;
        private string _lastOfflineStripSignature;
        private string _lastIgnoredStripSignature;
        private bool _clearedStaleBootSession;

        public bool IsSteamGameModeActive
        {
            get { return _session != null && _session.IsActive && _session.AutoActivatedBySteam; }
        }

        public void NotifyErrorInTray(string errorMessage)
        {
            try
            {
                _trayManager.ShowNotification(
                    Strings.Get("DialogCrashTitle"),
                    string.IsNullOrWhiteSpace(errorMessage) ? Strings.Get("StatusUnknownError") : errorMessage,
                    System.Windows.Forms.ToolTipIcon.Warning);
            }
            catch { }
        }

        /// <summary>
        /// Pure level-triggered reconciliation decision for Steam auto-mode (K1 & K2).
        /// </summary>
        public static SteamReconcileAction ComputeSteamReconcileAction(
            bool isSessionActive,
            bool autoActivatedBySteam,
            int runningAppId,
            int pendingStartAppId)
        {
            if (isSessionActive && autoActivatedBySteam && runningAppId == 0)
                return SteamReconcileAction.StopGameMode;

            if (!isSessionActive && pendingStartAppId > 0 && runningAppId > 0)
                return SteamReconcileAction.StartGameMode;

            return SteamReconcileAction.None;
        }

        public static List<ClosedAppRecord> GetRetainedRestoreCandidates(GameModeSession session)
        {
            if (session == null || session.ClosedApps == null)
                return new List<ClosedAppRecord>();

            return session.ClosedApps
                .Where(a => a != null &&
                    !a.Restored &&
                    !a.SkippedForSafety &&
                    a.ProcessCount > 0)
                .ToList();
        }

        public static int[] GetShiftRangeIndices(IList<string> displayedOrder, string anchorKey, string targetKey)
        {
            if (displayedOrder == null)
                return new int[] { -1, -1 };

            int anchor = -1;
            int target = -1;
            for (int i = 0; i < displayedOrder.Count; i++)
            {
                if (string.Equals(displayedOrder[i], anchorKey, StringComparison.OrdinalIgnoreCase))
                    anchor = i;
                if (string.Equals(displayedOrder[i], targetKey, StringComparison.OrdinalIgnoreCase))
                    target = i;
            }
            if (anchor < 0 || target < 0)
                return new int[] { -1, -1 };
            return new int[] { Math.Min(anchor, target), Math.Max(anchor, target) };
        }

        private class RunningRowVisual
        {
            public string GroupKey;
            public Border RowBorder;
            public CheckBox CheckBox;
            public TextBlock DetailText;
            public TextBlock CpuText;
            public TextBlock RamText;
            public RunningAppGroup CurrentApp;
        }
        private readonly Dictionary<string, RunningRowVisual> _runningRowVisuals = new Dictionary<string, RunningRowVisual>(StringComparer.OrdinalIgnoreCase);
        private List<string> _renderedRunningOrder = new List<string>();
        private bool _renderedSummaryMode;

        // UI Elements
        private TextBlock _brandTitleText;
        private TextBlock _brandTaglineText;
        private TextBlock _sysRamText;
        private Button _langEnBtn;
        private Button _langTrBtn;
        private Border _adminWarningBanner;
        private TextBlock _adminWarningText;

        private Border _heroCard;
        private Ellipse _statusDot;
        private TextBlock _heroTitle;
        private TextBlock _heroSubtitle;
        private Button _mainActionButton;
        private CheckBox _restoreToggle;
        private TextBlock _restoreHintText;
        private CheckBox _protectUnsavedCheck;
        private CheckBox _autoSteamCheck;

        private Border _failedRestorePanel;
        private TextBlock _failedRestoreTitleText;
        private Button _dismissFailedBtn;
        private StackPanel _failedRestoreList;

        private TextBlock _metricRamLabel;
        private TextBlock _metricRamValue;
        private TextBlock _metricCpuLabel;
        private TextBlock _metricCpuValue;
        private TextBlock _metricAppsLabel;
        private TextBlock _metricAppsValue;
        private Border _metricRamCard;
        private Border _metricCpuCard;
        private Border _metricAppsCard;

        private Grid _toolbarGrid;
        private TextBox _searchBox;
        private TextBlock _searchPlaceholder;
        private CheckBox _backgroundFilterCheck;
        private Button _suggestBtn;
        private Button _selectAllBtn;
        private Button _clearBtn;
        private Button _refreshBtn;
        private Button _tabSummaryBtn;
        private Button _tabRunningBtn;
        private StackPanel _activeTabsPanel;

        private Border _offlineSavedPanel;
        private WrapPanel _offlineSavedWrap;
        private Border _ignoredAppsPanel;
        private WrapPanel _ignoredAppsWrap;

        private ScrollViewer _listScroll;
        private StackPanel _listPanel;
        private TextBlock _footerStatusText;
        private Button _shortcutBtn;
        private Button _trayBtn;

        public MainWindow(ConfigManager configManager, ProcessManager processManager, TrayManager trayManager)
        {
            _configManager = configManager;
            _processManager = processManager;
            _trayManager = trayManager;
            _gameModeController = new GameModeController();

            _config = _configManager.LoadConfig();
            Strings.CurrentLanguage = _config.Language;
            _session = _configManager.LoadSession();
            LoadRulesDictionary();
            LoadIgnoredDictionary();

            // O4: Detect stale active session left over from a previous OS boot
            if (_session.IsActive && _session.BootTimeUtcTicks > 0)
            {
                long currentBoot = NativeMethods.GetSystemBootTimeUtcTicks();
                if (currentBoot > 0 && Math.Abs(currentBoot - _session.BootTimeUtcTicks) > TimeSpan.FromMinutes(2).Ticks)
                {
                    _session.IsActive = false;
                    _configManager.SaveSession(_session);
                    _failedRestoreApps = GetRetainedRestoreCandidates(_session);
                    _clearedStaleBootSession = true;
                }
            }

            _steamWatcher = new SteamWatcher();
            _steamWatcher.GameStarted += OnSteamGameStarted;
            _steamWatcher.GameStopped += OnSteamGameStopped;
            _steamWatcher.WatcherError += delegate(Exception ex) { _configManager.LogError("SteamWatcher", ex); };
            ConfigureSteamWatcher(_config.AutoSteamGameMode);

            _idleWindowIcon = IconHelper.CreateWindowIcon(false);
            _activeWindowIcon = IconHelper.CreateWindowIcon(true);

            Title = Strings.Get("AppTitle");
            Width = 840;
            Height = 700;
            MinWidth = 700;
            MinHeight = 560;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Theme.BgWindow;
            Foreground = Theme.TextPrimary;
            FontFamily = new FontFamily("Segoe UI");
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            Icon = _session.IsActive ? _activeWindowIcon : _idleWindowIcon;

            Theme.LoadStyles(this);
            BuildLayout();

            SourceInitialized += delegate
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                NativeMethods.ApplyDarkTitleBar(hwnd);
            };

            Closing += OnWindowClosing;
            IsVisibleChanged += OnVisibilityChanged;
            StateChanged += OnWindowStateChanged;
            PreviewKeyDown += OnWindowPreviewKeyDown;
            MouseLeftButtonUp += delegate { _mouseDownRowKey = null; };
            Deactivated += delegate { _mouseDownRowKey = null; };

            _trayManager.ToggleGameModeRequested += delegate
            {
                Dispatcher.BeginInvoke(new Action(delegate { ToggleGameModeAsync(true); }));
            };
            _trayManager.RestoreOnExitChanged += delegate(bool val)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _config.RestoreOnExit = val;
                    SaveConfigWithFeedback();
                    SyncRestoreToggleUi();
                    SyncTrayState();
                }));
            };
            _trayManager.AutoSteamChanged += delegate(bool val)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    SetAutoSteamMode(val);
                }));
            };
            _trayManager.ShowWindowRequested += delegate
            {
                Dispatcher.BeginInvoke(new Action(ShowAndActivate));
            };
            _trayManager.ExitRequested += delegate
            {
                Dispatcher.BeginInvoke(new Action(ExitApplication));
            };

            _refreshTimer = new DispatcherTimer();
            _refreshTimer.Interval = TimeSpan.FromMilliseconds(2500);
            _refreshTimer.Tick += delegate
            {
                if (IsVisible && WindowState != WindowState.Minimized && !_isBusy)
                {
                    RefreshDataAsync();
                }
            };

            ApplyLanguage(false);
            if (_clearedStaleBootSession)
            {
                SetFooterStatus(Strings.Get("StatusStaleSessionRetained"));
                RenderFailedRestorePanel();
            }
            RefreshDataAsync();
            SyncRefreshTimerState();
        }













        public void ShowAndActivate()
        {
            if (_isReallyExiting) return;
            if (!IsVisible)
                Show();
            if (WindowState == WindowState.Minimized)
                WindowState = WindowState.Normal;
            Activate();
            Topmost = true;
            Topmost = false;
            Focus();
            RefreshDataAsync();
        }

        public void TriggerToggleFromExternal()
        {
            Dispatcher.BeginInvoke(new Action(delegate { ToggleGameModeAsync(true); }));
        }

        public void ExitApplication()
        {
            if (_isBusy)
            {
                _trayManager.ShowNotification(Strings.Get("AppTitle"), Strings.Get("TrayExitBusyBalloon"));
                return;
            }

            if (_session.IsActive && _session.ClosedApps.Any(a => !a.Restored && !a.SkippedForSafety && a.ProcessCount > 0))
            {
                MessageBoxResult answer = MessageBox.Show(
                    Strings.Get("DialogExitBody"),
                    Strings.Get("DialogExitTitle"),
                    MessageBoxButton.YesNoCancel,
                    MessageBoxImage.Question);

                if (answer == MessageBoxResult.Cancel)
                    return;

                if (answer == MessageBoxResult.Yes)
                {
                    _isBusy = true;
                    UpdateHeroAndMetrics();
                    GameModeSession sessionToRestore = _session;

                    Task.Run(delegate
                    {
                        return _processManager.RestoreApps(sessionToRestore);
                    }).ContinueWith(delegate(Task<RestoreResult> t)
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            RestoreResult res = (!t.IsFaulted && t.Result != null) ? t.Result : new RestoreResult();
                            if (res.FailedApps.Count > 0)
                            {
                                _isBusy = false;
                                MessageBoxResult cont = MessageBox.Show(
                                    Strings.Format("DialogExitFailBody", string.Join("\n• ", res.FailedApps)),
                                    Strings.Get("DialogExitFailTitle"),
                                    MessageBoxButton.YesNo,
                                    MessageBoxImage.Warning);

                                if (cont == MessageBoxResult.No)
                                {
                                    _failedRestoreApps = sessionToRestore.ClosedApps
                                        .Where(a => !a.Restored && !a.SkippedForSafety && a.ProcessCount > 0)
                                        .ToList();
                                    _session = new GameModeSession { IsActive = false };
                                    SaveSessionWithFeedback();
                                    UpdateHeroAndMetrics();
                                    UpdateOfflineSavedStrip();
                                    UpdateIgnoredAppsStrip();
                                    RenderFailedRestorePanel();
                                    RenderList(true);
                                    SyncTrayState();
                                    ShowAndActivate();
                                    EndBusy();
                                    return;
                                }
                            }

                            _isBusy = false;
                            _session = new GameModeSession { IsActive = false };
                            _configManager.SaveSession(_session);
                            CompleteShutdown();
                        }));
                    });
                    return;
                }
            }

            CompleteShutdown();
        }

        private void CompleteShutdown()
        {
            _isReallyExiting = true;
            _refreshTimer.Stop();
            _steamWatcher.Dispose();
            _trayManager.Dispose();
            Close();
            if (Application.Current != null)
                Application.Current.Shutdown();
        }

        private void SyncRefreshTimerState()
        {
            if (_refreshTimer == null) return;
            // L10: Stop timer when hidden OR minimized so minimized window uses 0% CPU
            if (IsVisible && WindowState != WindowState.Minimized && !_isReallyExiting)
            {
                if (!_refreshTimer.IsEnabled)
                    _refreshTimer.Start();
            }
            else
            {
                if (_refreshTimer.IsEnabled)
                    _refreshTimer.Stop();
            }
        }

        private void OnVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            SyncRefreshTimerState();
        }

        private void OnWindowStateChanged(object sender, EventArgs e)
        {
            SyncRefreshTimerState();
            if (IsVisible && WindowState != WindowState.Minimized)
                RefreshDataAsync();
        }

        private void OnWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (!_isReallyExiting && _config.MinimizeToTrayOnClose)
            {
                e.Cancel = true;
                Hide();
                if (!_shownMinimizeBalloon)
                {
                    _shownMinimizeBalloon = true;
                    _trayManager.ShowNotification(
                        Strings.Get("AppTitle"),
                        Strings.Get("TrayMinimizedBalloon"));
                }
            }
            else if (!_isReallyExiting && _session.IsActive &&
                     _session.ClosedApps.Any(a => !a.Restored && !a.SkippedForSafety && a.ProcessCount > 0))
            {
                // O3: Route direct window close through ExitApplication so restore prompt is never skipped
                e.Cancel = true;
                Dispatcher.BeginInvoke(new Action(ExitApplication));
            }
            else
            {
                _isReallyExiting = true;
                _refreshTimer.Stop();
                _steamWatcher.Dispose();
                _trayManager.Dispose();
                if (Application.Current != null)
                {
                    Application.Current.Shutdown();
                }
            }
        }































































































    }
}
