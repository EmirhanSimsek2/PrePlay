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

    public class MainWindow : Window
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

        // Theme Brushes
        private static readonly SolidColorBrush BgWindow = Brush("#0F1117");
        private static readonly SolidColorBrush BgCard = Brush("#171A23");
        private static readonly SolidColorBrush BgCardActive = Brush("#10221D");
        private static readonly SolidColorBrush BgCardWarn = Brush("#2A2111");
        private static readonly SolidColorBrush BgSurface = Brush("#1D212E");
        private static readonly SolidColorBrush BgRowHover = Brush("#222738");
        private static readonly SolidColorBrush BgRowSelected = Brush("#1E223A");
        private static readonly SolidColorBrush BorderSubtle = Brush("#262C3D");
        private static readonly SolidColorBrush BorderActive = Brush("#16654E");
        private static readonly SolidColorBrush BorderWarn = Brush("#92400E");
        private static readonly SolidColorBrush TextPrimary = Brush("#F1F5F9");
        private static readonly SolidColorBrush TextSecondary = Brush("#94A3B8");
        private static readonly SolidColorBrush TextMuted = Brush("#64748B");
        private static readonly SolidColorBrush AccentIndigo = Brush("#6366F1");
        private static readonly SolidColorBrush AccentEmerald = Brush("#10B981");
        private static readonly SolidColorBrush AccentAmber = Brush("#F59E0B");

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
            Background = BgWindow;
            Foreground = TextPrimary;
            FontFamily = new FontFamily("Segoe UI");
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            Icon = _session.IsActive ? _activeWindowIcon : _idleWindowIcon;

            LoadStyles();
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

        private void LoadRulesDictionary()
        {
            _savedRules.Clear();
            if (_config.SavedRules == null) return;
            foreach (SavedAppRule r in _config.SavedRules)
            {
                if (r == null || string.IsNullOrWhiteSpace(r.ProcessName)) continue;
                string key = !string.IsNullOrWhiteSpace(r.RuleKey)
                    ? r.RuleKey
                    : ProcessManager.ComputeGroupKey(r.ProcessName, r.ExecutablePath);
                r.RuleKey = key;
                _savedRules[key] = r;
            }
        }

        private void LoadIgnoredDictionary()
        {
            _ignoredApps.Clear();
            if (_config.IgnoredApps != null)
            {
                foreach (SavedAppRule r in _config.IgnoredApps)
                {
                    if (r == null || string.IsNullOrWhiteSpace(r.ProcessName)) continue;
                    string key = !string.IsNullOrWhiteSpace(r.RuleKey)
                        ? r.RuleKey
                        : ProcessManager.ComputeGroupKey(r.ProcessName, r.ExecutablePath);
                    r.RuleKey = key;
                    _ignoredApps[key] = r;
                }
            }

            // K5: Ensure no SavedRule overlaps an IgnoredApp (e.g. from legacy/manual config edits)
            if (_ignoredApps.Count > 0 && _savedRules.Count > 0)
            {
                List<string> overlapping = _savedRules
                    .Where(kv => _ignoredApps.Values.Any(ig =>
                        ProcessManager.MatchesRule(ig, kv.Value.ProcessName, kv.Value.ExecutablePath, kv.Value.AppUserModelId)))
                    .Select(kv => kv.Key)
                    .ToList();
                if (overlapping.Count > 0)
                {
                    foreach (string k in overlapping)
                        _savedRules.Remove(k);
                    SaveSelectedRules();
                }
            }
        }

        public void SetLanguage(string langCode)
        {
            string normalized = string.Equals(langCode, "tr", StringComparison.OrdinalIgnoreCase) ? "tr" : "en";
            if (string.Equals(Strings.CurrentLanguage, normalized, StringComparison.OrdinalIgnoreCase))
                return;

            Strings.CurrentLanguage = normalized;
            _config.Language = normalized;
            SaveConfigWithFeedback();
            ApplyLanguage(true);
        }

        public void ApplyLanguage(bool resetFooter)
        {
            Title = Strings.Get("AppTitle");
            _brandTitleText.Text = Strings.Get("AppTitle");
            _brandTaglineText.Text = Strings.Get("AppTagline");
            _adminWarningText.Text = Strings.Get("AdminWarning");

            UpdateSystemRamLabel();
            UpdateLanguageButtonStyles();

            _restoreToggle.Content = Strings.Get("ToggleRestore");
            _protectUnsavedCheck.Content = Strings.Get("CheckProtectUnsaved");
            _protectUnsavedCheck.ToolTip = Strings.Get("CheckProtectUnsavedTip");
            _autoSteamCheck.Content = Strings.Get("CheckAutoSteam");
            _autoSteamCheck.ToolTip = Strings.Get("CheckAutoSteamTip");
            _startWithWindowsCheck.Content = Strings.Get("CheckStartWithWindows");
            _startWithWindowsCheck.ToolTip = Strings.Get("CheckStartWithWindowsTip");
            _gracefulCloseCheck.Content = Strings.Get("CheckGracefulClose");
            _gracefulCloseCheck.ToolTip = Strings.Get("CheckGracefulCloseTip");
            _minimizeToTrayCheck.Content = Strings.Get("CheckMinimizeToTray");
            _minimizeToTrayCheck.ToolTip = Strings.Get("CheckMinimizeToTrayTip");

            _failedRestoreTitleText.Text = Strings.Get("FailedRestoreTitle");
            _dismissFailedBtn.Content = Strings.Get("BtnDismiss");

            _tabSummaryBtn.Content = Strings.Get("TabSummary");
            _tabRunningBtn.Content = Strings.Get("TabRunning");
            _searchPlaceholder.Text = Strings.Get("SearchPlaceholder");
            _backgroundFilterCheck.Content = Strings.Get("CheckBackground");
            _backgroundFilterCheck.ToolTip = Strings.Get("CheckBackgroundTip");
            _suggestBtn.Content = Strings.Get("BtnSuggest");
            _suggestBtn.ToolTip = Strings.Get("BtnSuggestTip");
            _selectAllBtn.Content = Strings.Get("BtnSelectAll");
            _selectAllBtn.ToolTip = Strings.Get("BtnSelectAllTip");
            _clearBtn.Content = Strings.Get("BtnClear");
            _clearBtn.ToolTip = Strings.Get("BtnClearTip");
            _refreshBtn.Content = Strings.Get("BtnRefresh");

            _shortcutBtn.Content = Strings.Get("BtnShortcuts");
            _shortcutBtn.ToolTip = Strings.Get("BtnShortcutsTip");
            _trayBtn.Content = Strings.Get("BtnMinimizeTray");

            if (resetFooter || string.IsNullOrEmpty(_footerStatusText.Text))
                SetFooterStatus(Strings.Get("FooterDefault"));

            _lastOfflineStripSignature = null;
            _lastIgnoredStripSignature = null;

            SyncRestoreToggleUi();
            SyncAutoSteamUi();
            UpdateHeroAndMetrics();
            UpdateOfflineSavedStrip();
            UpdateIgnoredAppsStrip();
            RenderFailedRestorePanel();
            RenderList(true);
            SyncTrayState();
        }

        private void UpdateLanguageButtonStyles()
        {
            bool isTr = Strings.IsTurkish;
            _langEnBtn.Background = !isTr ? AccentIndigo : Brushes.Transparent;
            _langEnBtn.Foreground = !isTr ? Brushes.White : TextSecondary;
            _langTrBtn.Background = isTr ? AccentIndigo : Brushes.Transparent;
            _langTrBtn.Foreground = isTr ? Brushes.White : TextSecondary;
        }

        private void UpdateSystemRamLabel()
        {
            if (_lastMemInfo != null && _lastMemInfo.TotalBytes > 0)
            {
                _sysRamText.Text = Strings.Format("SysRamFormat",
                    ConfigManager.FormatBytes(_lastMemInfo.UsedBytes),
                    ConfigManager.FormatBytes(_lastMemInfo.TotalBytes),
                    _lastMemInfo.LoadPercent);
            }
            else
            {
                _sysRamText.Text = Strings.Get("SysRamUnknown");
            }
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

        private void LoadStyles()
        {
            string xaml = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                    xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>

    <Style x:Key='PrimaryButton' TargetType='Button'>
        <Setter Property='Foreground' Value='#FFFFFF'/>
        <Setter Property='FontSize' Value='14'/>
        <Setter Property='FontWeight' Value='SemiBold'/>
        <Setter Property='Padding' Value='22,12'/>
        <Setter Property='Cursor' Value='Hand'/>
        <Setter Property='BorderThickness' Value='0'/>
        <Setter Property='Background' Value='#6366F1'/>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='Button'>
                    <Border x:Name='border' Background='{TemplateBinding Background}' CornerRadius='10' Padding='{TemplateBinding Padding}'>
                        <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property='IsMouseOver' Value='True'>
                            <Setter TargetName='border' Property='Opacity' Value='0.9'/>
                        </Trigger>
                        <Trigger Property='IsPressed' Value='True'>
                            <Setter TargetName='border' Property='Opacity' Value='0.78'/>
                        </Trigger>
                        <Trigger Property='IsEnabled' Value='False'>
                            <Setter TargetName='border' Property='Opacity' Value='0.45'/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style x:Key='SubtleButton' TargetType='Button'>
        <Setter Property='Foreground' Value='#CBD5E1'/>
        <Setter Property='Background' Value='#1E2230'/>
        <Setter Property='BorderBrush' Value='#2E3548'/>
        <Setter Property='BorderThickness' Value='1'/>
        <Setter Property='FontSize' Value='12'/>
        <Setter Property='FontWeight' Value='Medium'/>
        <Setter Property='Padding' Value='12,7'/>
        <Setter Property='Cursor' Value='Hand'/>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='Button'>
                    <Border x:Name='border' Background='{TemplateBinding Background}'
                            BorderBrush='{TemplateBinding BorderBrush}'
                            BorderThickness='{TemplateBinding BorderThickness}'
                            CornerRadius='8' Padding='{TemplateBinding Padding}'>
                        <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property='IsMouseOver' Value='True'>
                            <Setter TargetName='border' Property='Background' Value='#282E42'/>
                            <Setter TargetName='border' Property='BorderBrush' Value='#434D6B'/>
                        </Trigger>
                        <Trigger Property='IsPressed' Value='True'>
                            <Setter TargetName='border' Property='Background' Value='#181C28'/>
                        </Trigger>
                        <Trigger Property='IsEnabled' Value='False'>
                            <Setter TargetName='border' Property='Opacity' Value='0.4'/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style x:Key='LangPillButton' TargetType='Button'>
        <Setter Property='Foreground' Value='#94A3B8'/>
        <Setter Property='Background' Value='Transparent'/>
        <Setter Property='BorderThickness' Value='0'/>
        <Setter Property='FontSize' Value='11'/>
        <Setter Property='FontWeight' Value='SemiBold'/>
        <Setter Property='Padding' Value='8,4'/>
        <Setter Property='Cursor' Value='Hand'/>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='Button'>
                    <Border x:Name='border' Background='{TemplateBinding Background}' CornerRadius='10' Padding='{TemplateBinding Padding}'>
                        <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property='IsMouseOver' Value='True'>
                            <Setter TargetName='border' Property='Opacity' Value='0.88'/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style x:Key='ToggleSwitchStyle' TargetType='CheckBox'>
        <Setter Property='Cursor' Value='Hand'/>
        <Setter Property='Foreground' Value='#E2E8F0'/>
        <Setter Property='FontSize' Value='13'/>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='CheckBox'>
                    <StackPanel Orientation='Horizontal' VerticalAlignment='Center'>
                        <Border x:Name='track' Width='42' Height='22' CornerRadius='11'
                                Background='#2D3348' BorderBrush='#3F4863' BorderThickness='1'
                                VerticalAlignment='Center'>
                            <Border x:Name='thumb' Width='16' Height='16' CornerRadius='8'
                                    Background='#CBD5E1' HorizontalAlignment='Left' Margin='2,0,0,0'/>
                        </Border>
                        <ContentPresenter Margin='10,0,0,0' VerticalAlignment='Center'/>
                    </StackPanel>
                    <ControlTemplate.Triggers>
                        <Trigger Property='IsChecked' Value='True'>
                            <Setter TargetName='track' Property='Background' Value='#10B981'/>
                            <Setter TargetName='track' Property='BorderBrush' Value='#10B981'/>
                            <Setter TargetName='thumb' Property='Background' Value='#FFFFFF'/>
                            <Setter TargetName='thumb' Property='HorizontalAlignment' Value='Right'/>
                            <Setter TargetName='thumb' Property='Margin' Value='0,0,2,0'/>
                        </Trigger>
                        <Trigger Property='IsMouseOver' Value='True'>
                            <Setter TargetName='track' Property='Opacity' Value='0.9'/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style x:Key='ModernCheckBox' TargetType='CheckBox'>
        <Setter Property='Cursor' Value='Hand'/>
        <Setter Property='Foreground' Value='#CBD5E1'/>
        <Setter Property='VerticalContentAlignment' Value='Center'/>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='CheckBox'>
                    <StackPanel Orientation='Horizontal' VerticalAlignment='Center'>
                        <Border x:Name='box' Width='18' Height='18' CornerRadius='5'
                                Background='#131620' BorderBrush='#3D4660' BorderThickness='1.5'>
                            <Path x:Name='checkMark' Data='M 3.5,8.5 L 6.8,11.8 L 13.5,4.8'
                                  Stroke='#FFFFFF' StrokeThickness='2' StrokeStartLineCap='Round'
                                  StrokeEndLineCap='Round' StrokeLineJoin='Round' Visibility='Collapsed'/>
                        </Border>
                        <ContentPresenter Margin='8,0,0,0' VerticalAlignment='Center'/>
                    </StackPanel>
                    <ControlTemplate.Triggers>
                        <Trigger Property='IsChecked' Value='True'>
                            <Setter TargetName='box' Property='Background' Value='#6366F1'/>
                            <Setter TargetName='box' Property='BorderBrush' Value='#6366F1'/>
                            <Setter TargetName='checkMark' Property='Visibility' Value='Visible'/>
                        </Trigger>
                        <Trigger Property='IsMouseOver' Value='True'>
                            <Setter TargetName='box' Property='BorderBrush' Value='#818CF8'/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style TargetType='ContextMenu'>
        <Setter Property='Background' Value='#171A23'/>
        <Setter Property='BorderBrush' Value='#2E3548'/>
        <Setter Property='BorderThickness' Value='1'/>
        <Setter Property='Padding' Value='4'/>
        <Setter Property='Foreground' Value='#F1F5F9'/>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='ContextMenu'>
                    <Border Background='{TemplateBinding Background}'
                            BorderBrush='{TemplateBinding BorderBrush}'
                            BorderThickness='{TemplateBinding BorderThickness}'
                            CornerRadius='8' Padding='{TemplateBinding Padding}'>
                        <StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/>
                    </Border>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style TargetType='MenuItem'>
        <Setter Property='Foreground' Value='#E2E8F0'/>
        <Setter Property='Background' Value='Transparent'/>
        <Setter Property='FontSize' Value='12'/>
        <Setter Property='Padding' Value='10,6'/>
        <Setter Property='Cursor' Value='Hand'/>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='MenuItem'>
                    <Border x:Name='border' Background='{TemplateBinding Background}' CornerRadius='5' Padding='{TemplateBinding Padding}'>
                        <ContentPresenter ContentSource='Header' VerticalAlignment='Center'/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property='IsHighlighted' Value='True'>
                            <Setter TargetName='border' Property='Background' Value='#282E42'/>
                        </Trigger>
                        <Trigger Property='IsEnabled' Value='False'>
                            <Setter Property='Foreground' Value='#64748B'/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style TargetType='ScrollBar'>
        <Setter Property='Width' Value='8'/>
        <Setter Property='MinWidth' Value='8'/>
        <Setter Property='Background' Value='Transparent'/>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='ScrollBar'>
                    <Grid Background='Transparent'>
                        <Track x:Name='PART_Track' IsDirectionReversed='True'>
                            <Track.Thumb>
                                <Thumb>
                                    <Thumb.Template>
                                        <ControlTemplate TargetType='Thumb'>
                                            <Border Background='#333B52' CornerRadius='4' Margin='1,2'/>
                                        </ControlTemplate>
                                    </Thumb.Template>
                                </Thumb>
                            </Track.Thumb>
                        </Track>
                    </Grid>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

</ResourceDictionary>";

            ResourceDictionary dict = (ResourceDictionary)XamlReader.Parse(xaml);
            Resources.MergedDictionaries.Add(dict);
        }

        private void BuildLayout()
        {
            Grid root = new Grid { Margin = new Thickness(20, 16, 20, 14) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 0: Header
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 1: Admin warning
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 2: Hero Card
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 3: Failed Restore Panel
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 4: Metrics Strip
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 5: Toolbar / Tabs
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 6: Offline saved strip
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 7: Ignored (always kept) strip
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // 8: Main List
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 9: Footer

            // 0. HEADER
            Grid header = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel brandPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Image brandIcon = new Image
            {
                Source = _idleWindowIcon,
                Width = 26,
                Height = 26,
                Margin = new Thickness(0, 0, 10, 0)
            };
            StackPanel brandTexts = new StackPanel();
            _brandTitleText = new TextBlock
            {
                Text = Strings.Get("AppTitle"),
                FontSize = 18,
                FontWeight = FontWeights.Bold,
                Foreground = TextPrimary
            };
            _brandTaglineText = new TextBlock
            {
                Text = Strings.Get("AppTagline"),
                FontSize = 11.5,
                Foreground = TextMuted
            };
            brandTexts.Children.Add(_brandTitleText);
            brandTexts.Children.Add(_brandTaglineText);
            brandPanel.Children.Add(brandIcon);
            brandPanel.Children.Add(brandTexts);
            header.Children.Add(brandPanel);

            StackPanel headerRight = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            // System RAM Pill
            Border ramPill = new Border
            {
                Background = BgCard,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(12, 6, 12, 6),
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _sysRamText = new TextBlock
            {
                Text = Strings.Get("SysRamUnknown"),
                FontSize = 12,
                FontWeight = FontWeights.Medium,
                Foreground = TextSecondary
            };
            ramPill.Child = _sysRamText;
            headerRight.Children.Add(ramPill);

            // Language Switcher Pill (EN | TR)
            Border langPill = new Border
            {
                Background = BgCard,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(3),
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = Strings.Get("LangSwitchTooltip")
            };
            StackPanel langRow = new StackPanel { Orientation = Orientation.Horizontal };
            _langEnBtn = new Button
            {
                Content = "EN",
                Style = (Style)Resources["LangPillButton"]
            };
            _langEnBtn.Click += delegate { SetLanguage("en"); };
            _langTrBtn = new Button
            {
                Content = "TR",
                Style = (Style)Resources["LangPillButton"]
            };
            _langTrBtn.Click += delegate { SetLanguage("tr"); };
            langRow.Children.Add(_langEnBtn);
            langRow.Children.Add(_langTrBtn);
            langPill.Child = langRow;
            headerRight.Children.Add(langPill);

            Grid.SetColumn(headerRight, 1);
            header.Children.Add(headerRight);

            Grid.SetRow(header, 0);
            root.Children.Add(header);

            // 1. ELEVATION WARNING BANNER
            _adminWarningBanner = new Border
            {
                Background = BgCardWarn,
                BorderBrush = BorderWarn,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(12, 8, 12, 8),
                Margin = new Thickness(0, 0, 0, 10),
                Visibility = NativeMethods.IsRunningAsAdministrator() ? Visibility.Visible : Visibility.Collapsed
            };
            _adminWarningText = new TextBlock
            {
                Text = Strings.Get("AdminWarning"),
                FontSize = 11.5,
                Foreground = AccentAmber,
                TextWrapping = TextWrapping.Wrap
            };
            _adminWarningBanner.Child = _adminWarningText;
            Grid.SetRow(_adminWarningBanner, 1);
            root.Children.Add(_adminWarningBanner);

            // 2. HERO CARD
            _heroCard = new Border
            {
                Background = BgCard,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(18, 16, 18, 14),
                Margin = new Thickness(0, 0, 0, 12)
            };

            StackPanel heroStack = new StackPanel();

            Grid heroTop = new Grid();
            heroTop.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            heroTop.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel heroInfo = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
            StackPanel titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _statusDot = new Ellipse
            {
                Width = 10,
                Height = 10,
                Fill = AccentIndigo,
                Margin = new Thickness(0, 0, 9, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _heroTitle = new TextBlock
            {
                Text = Strings.Get("HeroReady"),
                FontSize = 17,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextPrimary
            };
            titleRow.Children.Add(_statusDot);
            titleRow.Children.Add(_heroTitle);

            _heroSubtitle = new TextBlock
            {
                Text = Strings.Get("HeroSubReadyEmpty"),
                FontSize = 12.5,
                Foreground = TextSecondary,
                Margin = new Thickness(19, 4, 0, 0),
                TextWrapping = TextWrapping.Wrap
            };
            heroInfo.Children.Add(titleRow);
            heroInfo.Children.Add(_heroSubtitle);
            heroTop.Children.Add(heroInfo);

            _mainActionButton = new Button
            {
                Content = Strings.Get("BtnStart"),
                Style = (Style)Resources["PrimaryButton"],
                MinWidth = 190,
                VerticalAlignment = VerticalAlignment.Center
            };
            _mainActionButton.Click += delegate { ToggleGameModeAsync(false); };
            Grid.SetColumn(_mainActionButton, 1);
            heroTop.Children.Add(_mainActionButton);

            heroStack.Children.Add(heroTop);

            heroStack.Children.Add(new Border
            {
                Height = 1,
                Background = BorderSubtle,
                Margin = new Thickness(0, 13, 0, 11)
            });

            Grid toggleGrid = new Grid();
            toggleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            toggleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel togglePanel = new StackPanel();
            _restoreToggle = new CheckBox
            {
                Content = Strings.Get("ToggleRestore"),
                Style = (Style)Resources["ToggleSwitchStyle"],
                IsChecked = _config.RestoreOnExit
            };
            _restoreToggle.Checked += OnRestoreToggleChanged;
            _restoreToggle.Unchecked += OnRestoreToggleChanged;

            _restoreHintText = new TextBlock
            {
                FontSize = 11.5,
                Foreground = TextMuted,
                Margin = new Thickness(52, 3, 0, 0)
            };
            togglePanel.Children.Add(_restoreToggle);
            togglePanel.Children.Add(_restoreHintText);
            toggleGrid.Children.Add(togglePanel);

            StackPanel rightOptions = new StackPanel
            {
                Orientation = Orientation.Vertical,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(14, 0, 0, 0)
            };

            _protectUnsavedCheck = new CheckBox
            {
                Content = Strings.Get("CheckProtectUnsaved"),
                Style = (Style)Resources["ModernCheckBox"],
                IsChecked = _config.ProtectUnsavedWindows,
                Margin = new Thickness(0, 0, 0, 5),
                ToolTip = Strings.Get("CheckProtectUnsavedTip")
            };
            _protectUnsavedCheck.Checked += OnProtectUnsavedChanged;
            _protectUnsavedCheck.Unchecked += OnProtectUnsavedChanged;

            _autoSteamCheck = new CheckBox
            {
                Content = Strings.Get("CheckAutoSteam"),
                Style = (Style)Resources["ModernCheckBox"],
                IsChecked = _config.AutoSteamGameMode,
                ToolTip = Strings.Get("CheckAutoSteamTip")
            };
            _autoSteamCheck.Checked += OnAutoSteamCheckChanged;
            _autoSteamCheck.Unchecked += OnAutoSteamCheckChanged;

            _startWithWindowsCheck = new CheckBox
            {
                Content = Strings.Get("CheckStartWithWindows"),
                Style = (Style)Resources["ModernCheckBox"],
                IsChecked = _config.StartWithWindows,
                Margin = new Thickness(0, 5, 0, 0),
                ToolTip = Strings.Get("CheckStartWithWindowsTip")
            };
            _startWithWindowsCheck.Checked += OnStartWithWindowsChanged;
            _startWithWindowsCheck.Unchecked += OnStartWithWindowsChanged;

            _gracefulCloseCheck = new CheckBox
            {
                Content = Strings.Get("CheckGracefulClose"),
                Style = (Style)Resources["ModernCheckBox"],
                IsChecked = _config.GracefulCloseFirst,
                Margin = new Thickness(0, 5, 0, 0),
                ToolTip = Strings.Get("CheckGracefulCloseTip")
            };
            _gracefulCloseCheck.Checked += OnAdvancedSettingChanged;
            _gracefulCloseCheck.Unchecked += OnAdvancedSettingChanged;

            _minimizeToTrayCheck = new CheckBox
            {
                Content = Strings.Get("CheckMinimizeToTray"),
                Style = (Style)Resources["ModernCheckBox"],
                IsChecked = _config.MinimizeToTrayOnClose,
                Margin = new Thickness(0, 5, 0, 0),
                ToolTip = Strings.Get("CheckMinimizeToTrayTip")
            };
            _minimizeToTrayCheck.Checked += OnAdvancedSettingChanged;
            _minimizeToTrayCheck.Unchecked += OnAdvancedSettingChanged;

            rightOptions.Children.Add(_protectUnsavedCheck);
            rightOptions.Children.Add(_autoSteamCheck);
            rightOptions.Children.Add(_startWithWindowsCheck);
            rightOptions.Children.Add(_gracefulCloseCheck);
            rightOptions.Children.Add(_minimizeToTrayCheck);
            Grid.SetColumn(rightOptions, 1);
            toggleGrid.Children.Add(rightOptions);

            heroStack.Children.Add(toggleGrid);

            _heroCard.Child = heroStack;
            Grid.SetRow(_heroCard, 2);
            root.Children.Add(_heroCard);

            // 3. FAILED RESTORE RETRY PANEL
            _failedRestorePanel = new Border
            {
                Background = BgCardWarn,
                BorderBrush = BorderWarn,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(14, 10, 14, 10),
                Margin = new Thickness(0, 0, 0, 12),
                Visibility = Visibility.Collapsed
            };
            StackPanel failedOuter = new StackPanel();
            Grid failedHdr = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            failedHdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            failedHdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _failedRestoreTitleText = new TextBlock
            {
                Text = Strings.Get("FailedRestoreTitle"),
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = AccentAmber,
                VerticalAlignment = VerticalAlignment.Center
            };
            failedHdr.Children.Add(_failedRestoreTitleText);

            _dismissFailedBtn = new Button
            {
                Content = Strings.Get("BtnDismiss"),
                Style = (Style)Resources["SubtleButton"],
                Padding = new Thickness(8, 3, 8, 3)
            };
            _dismissFailedBtn.Click += delegate
            {
                _failedRestoreApps.Clear();
                RenderFailedRestorePanel();
            };
            Grid.SetColumn(_dismissFailedBtn, 1);
            failedHdr.Children.Add(_dismissFailedBtn);
            failedOuter.Children.Add(failedHdr);

            _failedRestoreList = new StackPanel();
            failedOuter.Children.Add(_failedRestoreList);
            _failedRestorePanel.Child = failedOuter;
            Grid.SetRow(_failedRestorePanel, 3);
            root.Children.Add(_failedRestorePanel);

            // 4. METRICS STRIP
            Grid metricsGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            metricsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            metricsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            metricsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            metricsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            metricsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _metricRamCard = CreateMetricCard(Strings.Get("MetricRamReady"), "0 MB", out _metricRamLabel, out _metricRamValue);
            _metricCpuCard = CreateMetricCard(Strings.Get("MetricCpuReady"), "0.0%", out _metricCpuLabel, out _metricCpuValue);
            _metricAppsCard = CreateMetricCard(Strings.Get("MetricAppsReady"), "0", out _metricAppsLabel, out _metricAppsValue);

            Grid.SetColumn(_metricRamCard, 0);
            Grid.SetColumn(_metricCpuCard, 2);
            Grid.SetColumn(_metricAppsCard, 4);
            metricsGrid.Children.Add(_metricRamCard);
            metricsGrid.Children.Add(_metricCpuCard);
            metricsGrid.Children.Add(_metricAppsCard);

            Grid.SetRow(metricsGrid, 4);
            root.Children.Add(metricsGrid);

            // 5. TOOLBAR / ACTIVE TABS
            StackPanel toolbarContainer = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };

            _activeTabsPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 0, 0, 8),
                Visibility = Visibility.Collapsed
            };
            _tabSummaryBtn = new Button
            {
                Content = Strings.Get("TabSummary"),
                Style = (Style)Resources["SubtleButton"],
                Margin = new Thickness(0, 0, 8, 0)
            };
            _tabSummaryBtn.Click += delegate
            {
                _showRunningWhileActive = false;
                UpdateHeroAndMetrics();
                UpdateOfflineSavedStrip();
                UpdateIgnoredAppsStrip();
                RenderList(true);
            };
            _tabRunningBtn = new Button
            {
                Content = Strings.Get("TabRunning"),
                Style = (Style)Resources["SubtleButton"]
            };
            _tabRunningBtn.Click += delegate
            {
                _showRunningWhileActive = true;
                UpdateHeroAndMetrics();
                UpdateOfflineSavedStrip();
                UpdateIgnoredAppsStrip();
                RenderList(true);
                RefreshDataAsync();
            };
            _activeTabsPanel.Children.Add(_tabSummaryBtn);
            _activeTabsPanel.Children.Add(_tabRunningBtn);
            toolbarContainer.Children.Add(_activeTabsPanel);

            _toolbarGrid = new Grid();
            _toolbarGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _toolbarGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border searchBorder = new Border
            {
                Background = BgSurface,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 0, 10, 0),
                Height = 33,
                Margin = new Thickness(0, 0, 10, 0)
            };
            Grid searchInner = new Grid();
            _searchPlaceholder = new TextBlock
            {
                Text = Strings.Get("SearchPlaceholder"),
                Foreground = TextMuted,
                FontSize = 12.5,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            _searchBox = new TextBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = TextPrimary,
                CaretBrush = TextPrimary,
                FontSize = 12.5,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            _searchBox.TextChanged += delegate
            {
                _searchPlaceholder.Visibility = string.IsNullOrEmpty(_searchBox.Text)
                    ? Visibility.Visible
                    : Visibility.Collapsed;
                RenderList(true);
            };
            searchInner.Children.Add(_searchPlaceholder);
            searchInner.Children.Add(_searchBox);
            searchBorder.Child = searchInner;
            _toolbarGrid.Children.Add(searchBorder);

            StackPanel quickActions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            _backgroundFilterCheck = new CheckBox
            {
                Content = Strings.Get("CheckBackground"),
                Style = (Style)Resources["ModernCheckBox"],
                IsChecked = _config.ShowBackgroundProcesses,
                Margin = new Thickness(0, 0, 10, 0),
                ToolTip = Strings.Get("CheckBackgroundTip")
            };
            _backgroundFilterCheck.Checked += OnBackgroundFilterChanged;
            _backgroundFilterCheck.Unchecked += OnBackgroundFilterChanged;

            _suggestBtn = new Button
            {
                Content = Strings.Get("BtnSuggest"),
                Style = (Style)Resources["SubtleButton"],
                Padding = new Thickness(10, 6, 10, 6),
                Margin = new Thickness(0, 0, 6, 0),
                ToolTip = Strings.Get("BtnSuggestTip")
            };
            _suggestBtn.Click += delegate { SelectSuggestedApps(); };

            _selectAllBtn = new Button
            {
                Content = Strings.Get("BtnSelectAll"),
                Style = (Style)Resources["SubtleButton"],
                Padding = new Thickness(10, 6, 10, 6),
                Margin = new Thickness(0, 0, 6, 0),
                ToolTip = Strings.Get("BtnSelectAllTip")
            };
            _selectAllBtn.Click += delegate { SelectAllVisibleApps(); };

            _clearBtn = new Button
            {
                Content = Strings.Get("BtnClear"),
                Style = (Style)Resources["SubtleButton"],
                Padding = new Thickness(10, 6, 10, 6),
                Margin = new Thickness(0, 0, 6, 0),
                ToolTip = Strings.Get("BtnClearTip")
            };
            _clearBtn.Click += delegate { ClearSelection(); };

            _refreshBtn = new Button
            {
                Content = Strings.Get("BtnRefresh"),
                Style = (Style)Resources["SubtleButton"],
                Padding = new Thickness(10, 6, 10, 6)
            };
            _refreshBtn.Click += delegate { RefreshDataAsync(); SetFooterStatus(Strings.Get("StatusRefreshed")); };

            quickActions.Children.Add(_backgroundFilterCheck);
            quickActions.Children.Add(_suggestBtn);
            quickActions.Children.Add(_selectAllBtn);
            quickActions.Children.Add(_clearBtn);
            quickActions.Children.Add(_refreshBtn);

            Grid.SetColumn(quickActions, 1);
            _toolbarGrid.Children.Add(quickActions);
            toolbarContainer.Children.Add(_toolbarGrid);

            Grid.SetRow(toolbarContainer, 5);
            root.Children.Add(toolbarContainer);

            // 6. OFFLINE SAVED RULES STRIP
            _offlineSavedPanel = new Border
            {
                Background = BgCard,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(10, 6, 10, 6),
                Margin = new Thickness(0, 0, 0, 8),
                Visibility = Visibility.Collapsed
            };
            _offlineSavedWrap = new WrapPanel { Orientation = Orientation.Horizontal };
            _offlineSavedPanel.Child = _offlineSavedWrap;
            Grid.SetRow(_offlineSavedPanel, 6);
            root.Children.Add(_offlineSavedPanel);

            // 7. IGNORED (ALWAYS KEPT) APPS STRIP
            _ignoredAppsPanel = new Border
            {
                Background = BgCard,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(10, 6, 10, 6),
                Margin = new Thickness(0, 0, 0, 8),
                Visibility = Visibility.Collapsed
            };
            _ignoredAppsWrap = new WrapPanel { Orientation = Orientation.Horizontal };
            _ignoredAppsPanel.Child = _ignoredAppsWrap;
            Grid.SetRow(_ignoredAppsPanel, 7);
            root.Children.Add(_ignoredAppsPanel);

            // 8. MAIN LIST CONTAINER
            Border listCard = new Border
            {
                Background = BgCard,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(6)
            };
            _listScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            _listPanel = new StackPanel();
            _listScroll.Content = _listPanel;
            listCard.Child = _listScroll;
            Grid.SetRow(listCard, 8);
            root.Children.Add(listCard);

            // 9. FOOTER
            Grid footer = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _footerStatusText = new TextBlock
            {
                Text = Strings.Get("FooterDefault"),
                FontSize = 11.5,
                Foreground = TextMuted,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            footer.Children.Add(_footerStatusText);

            StackPanel footerBtns = new StackPanel { Orientation = Orientation.Horizontal };
            _shortcutBtn = new Button
            {
                Content = Strings.Get("BtnShortcuts"),
                Style = (Style)Resources["SubtleButton"],
                Margin = new Thickness(0, 0, 8, 0),
                ToolTip = Strings.Get("BtnShortcutsTip")
            };
            _shortcutBtn.Click += delegate
            {
                try
                {
                    ShortcutHelper.CreateDesktopShortcuts();
                    SetFooterStatus(Strings.Get("StatusShortcutsCreated"));
                }
                catch (Exception ex)
                {
                    _configManager.LogError("CreateDesktopShortcuts", ex);
                    SetFooterStatus(Strings.Format("StatusShortcutsFailed", ex.Message));
                }
            };

            _trayBtn = new Button
            {
                Content = Strings.Get("BtnMinimizeTray"),
                Style = (Style)Resources["SubtleButton"]
            };
            _trayBtn.Click += delegate { Hide(); };

            footerBtns.Children.Add(_shortcutBtn);
            footerBtns.Children.Add(_trayBtn);
            Grid.SetColumn(footerBtns, 1);
            footer.Children.Add(footerBtns);

            Grid.SetRow(footer, 9);
            root.Children.Add(footer);

            Content = root;
        }

        private Border CreateMetricCard(string label, string value, out TextBlock labelBlock, out TextBlock valueBlock)
        {
            Border card = new Border
            {
                Background = BgCard,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(14, 10, 14, 10)
            };
            StackPanel stack = new StackPanel();
            labelBlock = new TextBlock
            {
                Text = label,
                FontSize = 11.5,
                Foreground = TextMuted
            };
            valueBlock = new TextBlock
            {
                Text = value,
                FontSize = 18,
                FontWeight = FontWeights.Bold,
                Foreground = TextPrimary,
                Margin = new Thickness(0, 2, 0, 0)
            };
            stack.Children.Add(labelBlock);
            stack.Children.Add(valueBlock);
            card.Child = stack;
            return card;
        }

        private void OnRestoreToggleChanged(object sender, RoutedEventArgs e)
        {
            if (_suppressToggleEvent) return;
            _config.RestoreOnExit = _restoreToggle.IsChecked == true;
            SaveConfigWithFeedback();
            SyncRestoreToggleUi();
            SyncTrayState();
        }

        private void OnProtectUnsavedChanged(object sender, RoutedEventArgs e)
        {
            _config.ProtectUnsavedWindows = _protectUnsavedCheck.IsChecked == true;
            SaveConfigWithFeedback();
            SetFooterStatus(_config.ProtectUnsavedWindows
                ? Strings.Get("StatusProtectOn")
                : Strings.Get("StatusProtectOff"));
        }

        private void OnAutoSteamCheckChanged(object sender, RoutedEventArgs e)
        {
            if (_suppressAutoSteamEvent) return;
            SetAutoSteamMode(_autoSteamCheck.IsChecked == true);
        }

        private void OnStartWithWindowsChanged(object sender, RoutedEventArgs e)
        {
            if (_suppressStartWithWindowsEvent) return;
            bool enabled = _startWithWindowsCheck.IsChecked == true;
            if (!StartupManager.SetEnabled(enabled))
            {
                _suppressStartWithWindowsEvent = true;
                _startWithWindowsCheck.IsChecked = _config.StartWithWindows;
                _suppressStartWithWindowsEvent = false;
                SetFooterStatus(Strings.Get("StatusStartupUpdateFailed"));
                return;
            }

            _config.StartWithWindows = enabled;
            SaveConfigWithFeedback();
            SetFooterStatus(enabled
                ? Strings.Get("StatusStartupEnabled")
                : Strings.Get("StatusStartupDisabled"));
        }

        private void OnAdvancedSettingChanged(object sender, RoutedEventArgs e)
        {
            if (_gracefulCloseCheck == null || _minimizeToTrayCheck == null)
                return;
            _config.GracefulCloseFirst = _gracefulCloseCheck.IsChecked == true;
            _config.MinimizeToTrayOnClose = _minimizeToTrayCheck.IsChecked == true;
            SaveConfigWithFeedback();
            SetFooterStatus(Strings.Get("StatusAdvancedSettingsSaved"));
        }

        private void SetAutoSteamMode(bool enabled)
        {
            _config.AutoSteamGameMode = enabled;
            ConfigureSteamWatcher(enabled);
            SaveConfigWithFeedback();
            SyncAutoSteamUi();
            SyncTrayState();
            SetFooterStatus(enabled
                ? Strings.Get("StatusAutoSteamOn")
                : Strings.Get("StatusAutoSteamOff"));
        }

        /// <summary>
        /// Configures SteamWatcher and adopts or reconciles any persisted Steam auto-session (K1).
        /// </summary>
        private void ConfigureSteamWatcher(bool enabled)
        {
            if (!enabled)
            {
                _pendingSteamStartAppId = 0;
                _pendingSteamStartName = null;
                _steamWatcher.Enabled = false;
                return;
            }

            if (_session != null && _session.IsActive && _session.AutoActivatedBySteam)
            {
                int curRunning = _steamWatcher.ReadRunningAppId();
                if (curRunning > 0)
                {
                    _steamWatcher.AdoptActiveGame(_session.SteamAppId > 0 ? _session.SteamAppId : curRunning);
                    _steamWatcher.Enabled = true;
                }
                else
                {
                    _steamWatcher.Enabled = true;
                    Dispatcher.BeginInvoke(new Action(ReconcileSteam), DispatcherPriority.Background);
                }
                return;
            }

            _steamWatcher.Enabled = true;
        }

        private void SyncAutoSteamUi()
        {
            if (_autoSteamCheck == null) return;
            _suppressAutoSteamEvent = true;
            _autoSteamCheck.IsChecked = _config.AutoSteamGameMode;
            _suppressAutoSteamEvent = false;
        }

        private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.A && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                // Preserve normal Ctrl+A text selection inside the search TextBox
                if (_searchBox != null && _searchBox.IsKeyboardFocusWithin)
                    return;

                bool summaryMode = _session.IsActive && !_showRunningWhileActive;
                if (!summaryMode && !_isBusy)
                {
                    e.Handled = true;
                    SelectAllVisibleApps();
                }
            }
        }

        private void OnBackgroundFilterChanged(object sender, RoutedEventArgs e)
        {
            _config.ShowBackgroundProcesses = _backgroundFilterCheck.IsChecked == true;
            SaveConfigWithFeedback();
            RefreshDataAsync();
        }

        private void SyncRestoreToggleUi()
        {
            _suppressToggleEvent = true;
            _restoreToggle.IsChecked = _config.RestoreOnExit;
            _suppressToggleEvent = false;

            _restoreHintText.Text = _config.RestoreOnExit
                ? Strings.Get("ToggleRestoreHintOn")
                : Strings.Get("ToggleRestoreHintOff");
        }

        private void RefreshDataAsync()
        {
            if (_isBusy || _isScanning || _isReallyExiting) return;
            _isScanning = true;

            List<SavedAppRule> rulesSnapshot = _savedRules.Values.ToList();
            bool includeBg = _config.ShowBackgroundProcesses;

            Task.Run(delegate
            {
                SystemMemoryInfo mem = NativeMethods.GetSystemMemoryInfo();
                List<RunningAppGroup> apps = _processManager.ScanRunningApps(rulesSnapshot, includeBg);
                return Tuple.Create(mem, apps);
            }).ContinueWith(delegate(Task<Tuple<SystemMemoryInfo, List<RunningAppGroup>>> t)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _isScanning = false;
                    if (_isReallyExiting) return;

                    if (t.IsFaulted)
                    {
                        _configManager.LogError("RefreshDataAsync", t.Exception);
                        return;
                    }

                    _lastMemInfo = t.Result.Item1;
                    UpdateSystemRamLabel();

                    List<RunningAppGroup> scanned = t.Result.Item2;
                    if (_ignoredApps.Count > 0)
                    {
                        scanned = scanned.Where(app =>
                            !_ignoredApps.Values.Any(ig =>
                                ProcessManager.MatchesRule(ig, app.ProcessName, app.ExecutablePath, app.AppUserModelId))
                        ).ToList();
                    }

                    // O9: Collect all legacy rule upgrades before removing legacy keys so multi-instance apps aren't lost
                    List<string> legacyKeysToRemove = new List<string>();
                    List<SavedAppRule> rulesToAdd = new List<SavedAppRule>();
                    foreach (RunningAppGroup app in scanned)
                    {
                        SavedAppRule matchedRule = _savedRules.Values.FirstOrDefault(r =>
                            ProcessManager.MatchesRule(r, app.ProcessName, app.ExecutablePath, app.AppUserModelId));

                        app.IsSelected = matchedRule != null;

                        if (matchedRule != null &&
                            string.IsNullOrEmpty(matchedRule.ExecutablePath) &&
                            !string.IsNullOrEmpty(app.ExecutablePath))
                        {
                            legacyKeysToRemove.Add(matchedRule.RuleKey);
                            rulesToAdd.Add(new SavedAppRule
                            {
                                RuleKey = app.GroupKey,
                                ProcessName = app.ProcessName,
                                ExecutablePath = app.ExecutablePath,
                                AppUserModelId = app.AppUserModelId,
                                DisplayName = app.DisplayName
                            });
                        }
                    }

                    if (rulesToAdd.Count > 0)
                    {
                        foreach (string oldKey in legacyKeysToRemove)
                            _savedRules.Remove(oldKey);
                        foreach (SavedAppRule upgraded in rulesToAdd)
                            _savedRules[upgraded.RuleKey] = upgraded;
                        SaveSelectedRules();
                    }

                    _runningApps = scanned;
                    UpdateHeroAndMetrics();
                    UpdateOfflineSavedStrip();
                    UpdateIgnoredAppsStrip();
                    // O5: Do not rebuild Summary list on periodic background scan (prevents swallowing clicks)
                    bool summaryMode = _session.IsActive && !_showRunningWhileActive;
                    if (!summaryMode)
                    {
                        RenderList(false);
                    }
                }));
            });
        }

        private void UpdateHeroAndMetrics()
        {
            ImageSource targetIcon = _session.IsActive ? _activeWindowIcon : _idleWindowIcon;
            if (!ReferenceEquals(Icon, targetIcon))
                Icon = targetIcon;

            if (_session.IsActive)
            {
                _heroCard.Background = BgCardActive;
                _heroCard.BorderBrush = BorderActive;
                _statusDot.Fill = AccentEmerald;
                if (_session.AutoActivatedBySteam)
                {
                    _heroTitle.Text = !string.IsNullOrWhiteSpace(_session.SteamGameName)
                        ? Strings.Format("HeroActiveSteam", _session.SteamGameName)
                        : Strings.Get("HeroActiveSteamGeneric");
                }
                else
                {
                    _heroTitle.Text = Strings.Get("HeroActive");
                }

                int closedAppCount = _session.ClosedApps.Count(a => !a.SkippedForSafety && a.ProcessCount > 0);
                int skippedCount = _session.ClosedApps.Count(a => a.SkippedForSafety);

                if (closedAppCount > 0)
                {
                    string realGain = _session.SystemMemoryGainBytes > 0
                        ? Strings.Format("HeroSubActiveGain", ConfigManager.FormatBytes(_session.SystemMemoryGainBytes))
                        : "";
                    string skipInfo = skippedCount > 0
                        ? Strings.Format("HeroSubActiveSkippedSuffix", skippedCount)
                        : "";
                    _heroSubtitle.Text = Strings.Format("HeroSubActiveClosed",
                        closedAppCount,
                        _session.TotalProcessesClosed,
                        ConfigManager.FormatBytes(_session.TotalFreedBytes),
                        realGain,
                        skipInfo);
                }
                else if (skippedCount > 0)
                {
                    _heroSubtitle.Text = Strings.Format("HeroSubActiveOnlySkipped", skippedCount);
                }
                else
                {
                    _heroSubtitle.Text = Strings.Get("HeroSubActiveNone");
                }

                _mainActionButton.Content = _isBusy ? Strings.Get("BtnProcessing") : Strings.Get("BtnStop");
                _mainActionButton.Background = AccentEmerald;

                _metricRamLabel.Text = Strings.Get("MetricRamActive");
                _metricRamValue.Text = ConfigManager.FormatBytes(_session.TotalFreedBytes);
                _metricRamValue.Foreground = AccentEmerald;
                _metricRamCard.BorderBrush = BorderActive;
                _metricRamCard.ToolTip = _session.SystemMemoryGainBytes > 0
                    ? Strings.Format("MetricRamTipSystemGain", ConfigManager.FormatBytes(_session.SystemMemoryGainBytes))
                    : Strings.Get("MetricRamTipActive");

                _metricCpuLabel.Text = Strings.Get("MetricCpuActive");
                _metricCpuValue.Text = FormatPercent(_session.TotalFreedCpuPercent);
                _metricCpuValue.Foreground = AccentEmerald;
                _metricCpuCard.BorderBrush = BorderActive;

                _metricAppsLabel.Text = Strings.Get("MetricAppsActive");
                _metricAppsValue.Text = Strings.Format("MetricAppsValue", closedAppCount, _session.TotalProcessesClosed);
                _metricAppsValue.Foreground = TextPrimary;
                _metricAppsCard.BorderBrush = BorderActive;

                _activeTabsPanel.Visibility = Visibility.Visible;
                _toolbarGrid.Visibility = _showRunningWhileActive ? Visibility.Visible : Visibility.Collapsed;
                UpdateTabStyles();
            }
            else
            {
                _heroCard.Background = BgCard;
                _heroCard.BorderBrush = BorderSubtle;
                _statusDot.Fill = AccentIndigo;
                _heroTitle.Text = Strings.Get("HeroReady");

                List<RunningAppGroup> selectedRunning = _runningApps.Where(a => a.IsSelected).ToList();
                long estMem = selectedRunning.Sum(a => a.MemoryBytes);
                double estCpu = Math.Min(100.0, selectedRunning.Sum(a => a.CpuPercent));
                int estProcs = selectedRunning.Sum(a => a.ProcessCount);

                if (selectedRunning.Count > 0)
                {
                    _heroSubtitle.Text = Strings.Format("HeroSubReadySelected",
                        selectedRunning.Count, ConfigManager.FormatBytes(estMem));
                }
                else if (_savedRules.Count > 0)
                {
                    _heroSubtitle.Text = Strings.Format("HeroSubReadyRulesOffline", _savedRules.Count);
                }
                else
                {
                    _heroSubtitle.Text = Strings.Get("HeroSubReadyEmpty");
                }

                _mainActionButton.Content = _isBusy ? Strings.Get("BtnStarting") : Strings.Get("BtnStart");
                _mainActionButton.Background = AccentIndigo;

                _metricRamLabel.Text = Strings.Get("MetricRamReady");
                _metricRamValue.Text = ConfigManager.FormatBytes(estMem);
                _metricRamValue.Foreground = estMem > 0 ? AccentIndigo : TextPrimary;
                _metricRamCard.BorderBrush = BorderSubtle;
                _metricRamCard.ToolTip = Strings.Get("MetricRamTipReady");

                _metricCpuLabel.Text = Strings.Get("MetricCpuReady");
                _metricCpuValue.Text = FormatPercent(estCpu);
                _metricCpuValue.Foreground = TextPrimary;
                _metricCpuCard.BorderBrush = BorderSubtle;

                _metricAppsLabel.Text = Strings.Get("MetricAppsReady");
                _metricAppsValue.Text = Strings.Format("MetricAppsValue", selectedRunning.Count, estProcs);
                _metricAppsValue.Foreground = TextPrimary;
                _metricAppsCard.BorderBrush = BorderSubtle;

                _activeTabsPanel.Visibility = Visibility.Collapsed;
                _toolbarGrid.Visibility = Visibility.Visible;
            }

            _mainActionButton.IsEnabled = !_isBusy;
            // O10: Keep toolbar selection buttons consistent with Ctrl+A during busy operations
            if (_suggestBtn != null) _suggestBtn.IsEnabled = !_isBusy;
            if (_selectAllBtn != null) _selectAllBtn.IsEnabled = !_isBusy;
            if (_clearBtn != null) _clearBtn.IsEnabled = !_isBusy;
        }

        private void UpdateTabStyles()
        {
            if (!_showRunningWhileActive)
            {
                _tabSummaryBtn.Background = AccentEmerald;
                _tabSummaryBtn.Foreground = Brushes.White;
                _tabSummaryBtn.BorderBrush = AccentEmerald;

                _tabRunningBtn.Background = BgSurface;
                _tabRunningBtn.Foreground = TextSecondary;
                _tabRunningBtn.BorderBrush = BorderSubtle;
            }
            else
            {
                _tabRunningBtn.Background = AccentIndigo;
                _tabRunningBtn.Foreground = Brushes.White;
                _tabRunningBtn.BorderBrush = AccentIndigo;

                _tabSummaryBtn.Background = BgSurface;
                _tabSummaryBtn.Foreground = TextSecondary;
                _tabSummaryBtn.BorderBrush = BorderSubtle;
            }
        }

        private void UpdateOfflineSavedStrip()
        {
            if (_session.IsActive && !_showRunningWhileActive)
            {
                _offlineSavedPanel.Visibility = Visibility.Collapsed;
                _lastOfflineStripSignature = "";
                return;
            }

            List<SavedAppRule> offlineRules = _savedRules.Values
                .Where(r => !_runningApps.Any(a => ProcessManager.MatchesRule(r, a.ProcessName, a.ExecutablePath, a.AppUserModelId)))
                .OrderBy(r => r.DisplayName ?? r.ProcessName)
                .ToList();

            if (offlineRules.Count == 0)
            {
                _offlineSavedPanel.Visibility = Visibility.Collapsed;
                _lastOfflineStripSignature = "";
                return;
            }

            // O5: Avoid tearing down and rebuilding chip buttons every 2.5s if nothing changed
            string sig = Strings.CurrentLanguage + "|" + string.Join("\n", offlineRules.Select(r => r.RuleKey + "=" + (r.DisplayName ?? r.ProcessName)));
            if (string.Equals(sig, _lastOfflineStripSignature, StringComparison.Ordinal) &&
                _offlineSavedPanel.Visibility == Visibility.Visible)
            {
                return;
            }
            _lastOfflineStripSignature = sig;

            _offlineSavedWrap.Children.Clear();
            _offlineSavedWrap.Children.Add(new TextBlock
            {
                Text = Strings.Get("OfflineSavedLabel"),
                FontSize = 11.5,
                Foreground = TextMuted,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 2, 8, 2)
            });

            foreach (SavedAppRule rule in offlineRules)
            {
                SavedAppRule capturedRule = rule;
                Border chip = new Border
                {
                    Background = BgSurface,
                    BorderBrush = BorderSubtle,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(8, 2, 6, 2),
                    Margin = new Thickness(0, 2, 6, 2),
                    ToolTip = !string.IsNullOrEmpty(capturedRule.ExecutablePath) ? capturedRule.ExecutablePath : capturedRule.ProcessName
                };
                StackPanel chipRow = new StackPanel { Orientation = Orientation.Horizontal };
                chipRow.Children.Add(new TextBlock
                {
                    Text = !string.IsNullOrEmpty(capturedRule.DisplayName) ? capturedRule.DisplayName : capturedRule.ProcessName,
                    FontSize = 11,
                    Foreground = TextSecondary,
                    VerticalAlignment = VerticalAlignment.Center
                });
                Button removeBtn = new Button
                {
                    Content = "×",
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Foreground = TextMuted,
                    FontSize = 12,
                    FontWeight = FontWeights.Bold,
                    Margin = new Thickness(5, -1, 0, 0),
                    Padding = new Thickness(2, 0, 2, 0),
                    Cursor = Cursors.Hand,
                    ToolTip = Strings.Get("RemoveRuleTip")
                };
                removeBtn.Click += delegate
                {
                    _savedRules.Remove(capturedRule.RuleKey);
                    SaveSelectedRules();
                    UpdateHeroAndMetrics();
                    UpdateOfflineSavedStrip();
                };
                chipRow.Children.Add(removeBtn);
                chip.Child = chipRow;
                _offlineSavedWrap.Children.Add(chip);
            }

            _offlineSavedPanel.Visibility = Visibility.Visible;
        }

        private void UpdateIgnoredAppsStrip()
        {
            if (_ignoredAppsPanel == null || _ignoredAppsWrap == null) return;

            if ((_session.IsActive && !_showRunningWhileActive) || _ignoredApps.Count == 0)
            {
                _ignoredAppsPanel.Visibility = Visibility.Collapsed;
                _lastIgnoredStripSignature = "";
                return;
            }

            List<SavedAppRule> ignoredList = _ignoredApps.Values
                .OrderBy(r => r.DisplayName ?? r.ProcessName, StringComparer.OrdinalIgnoreCase)
                .ToList();

            // O5: Skip rebuilding chips if the ignored list hasn't changed
            string sig = Strings.CurrentLanguage + "|" + string.Join("\n", ignoredList.Select(r => r.RuleKey + "=" + (r.DisplayName ?? r.ProcessName)));
            if (string.Equals(sig, _lastIgnoredStripSignature, StringComparison.Ordinal) &&
                _ignoredAppsPanel.Visibility == Visibility.Visible)
            {
                return;
            }
            _lastIgnoredStripSignature = sig;

            _ignoredAppsWrap.Children.Clear();
            _ignoredAppsWrap.Children.Add(new TextBlock
            {
                Text = Strings.Get("IgnoredStripLabel"),
                FontSize = 11.5,
                Foreground = TextMuted,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 2, 8, 2)
            });

            foreach (SavedAppRule rule in ignoredList)
            {
                SavedAppRule capturedRule = rule;
                Border chip = new Border
                {
                    Background = BgSurface,
                    BorderBrush = BorderSubtle,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(8, 2, 6, 2),
                    Margin = new Thickness(0, 2, 6, 2),
                    ToolTip = !string.IsNullOrEmpty(capturedRule.ExecutablePath) ? capturedRule.ExecutablePath : capturedRule.ProcessName
                };
                StackPanel chipRow = new StackPanel { Orientation = Orientation.Horizontal };
                chipRow.Children.Add(new TextBlock
                {
                    Text = !string.IsNullOrEmpty(capturedRule.DisplayName) ? capturedRule.DisplayName : capturedRule.ProcessName,
                    FontSize = 11,
                    Foreground = TextMuted,
                    VerticalAlignment = VerticalAlignment.Center
                });
                Button removeBtn = new Button
                {
                    Content = "×",
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Foreground = TextMuted,
                    FontSize = 12,
                    FontWeight = FontWeights.Bold,
                    Margin = new Thickness(5, -1, 0, 0),
                    Padding = new Thickness(2, 0, 2, 0),
                    Cursor = Cursors.Hand,
                    ToolTip = Strings.Get("UnhideAppTip")
                };
                removeBtn.Click += delegate
                {
                    _ignoredApps.Remove(capturedRule.RuleKey);
                    SaveIgnoredApps();
                    UpdateIgnoredAppsStrip();
                    SetFooterStatus(Strings.Format("StatusAppUnhidden", capturedRule.DisplayName ?? capturedRule.ProcessName));
                    RefreshDataAsync();
                };
                chipRow.Children.Add(removeBtn);
                chip.Child = chipRow;
                _ignoredAppsWrap.Children.Add(chip);
            }

            _ignoredAppsPanel.Visibility = Visibility.Visible;
        }

        private void IgnoreApp(RunningAppGroup app)
        {
            if (app == null) return;

            RemoveMatchingRules(app);
            _ignoredApps[app.GroupKey] = new SavedAppRule
            {
                RuleKey = app.GroupKey,
                ProcessName = app.ProcessName,
                ExecutablePath = app.ExecutablePath,
                AppUserModelId = app.AppUserModelId,
                DisplayName = app.DisplayName
            };

            _runningApps.RemoveAll(a => string.Equals(a.GroupKey, app.GroupKey, StringComparison.OrdinalIgnoreCase));
            SaveSelectedRules();
            SaveIgnoredApps();
            UpdateHeroAndMetrics();
            UpdateOfflineSavedStrip();
            UpdateIgnoredAppsStrip();
            RenderList(true);
            SetFooterStatus(Strings.Format("StatusAppIgnored", app.DisplayName ?? app.ProcessName));
        }

        private void SaveIgnoredApps()
        {
            _config.IgnoredApps = _ignoredApps.Values
                .OrderBy(r => r.DisplayName ?? r.ProcessName, StringComparer.OrdinalIgnoreCase)
                .ToList();
            SaveConfigWithFeedback();
        }

        private void RenderList(bool forceRebuild)
        {
            bool summaryMode = _session.IsActive && !_showRunningWhileActive;
            if (summaryMode)
            {
                _renderedSummaryMode = true;
                _renderedRunningOrder.Clear();
                _runningRowVisuals.Clear();
                _listPanel.Children.Clear();
                RenderClosedSummaryList();
            }
            else
            {
                if (_renderedSummaryMode)
                    forceRebuild = true;
                _renderedSummaryMode = false;
                RenderRunningAppsList(forceRebuild);
            }
        }

        private void RenderClosedSummaryList()
        {
            if (_session.ClosedApps.Count == 0)
            {
                _listPanel.Children.Add(new TextBlock
                {
                    Text = Strings.Get("EmptySummary"),
                    Foreground = TextMuted,
                    FontSize = 13,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 48, 0, 0)
                });
                return;
            }

            foreach (ClosedAppRecord rec in _session.ClosedApps)
            {
                ClosedAppRecord captured = rec;
                Border row = new Border
                {
                    Background = captured.SkippedForSafety ? BgCardWarn : BgSurface,
                    BorderBrush = captured.SkippedForSafety ? BorderWarn : BorderSubtle,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(12, 9, 12, 9),
                    Margin = new Thickness(4, 3, 4, 3)
                };

                Grid g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(86) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                Image img = new Image
                {
                    Source = IconHelper.GetAppIcon(captured.ExecutablePath),
                    Width = 24,
                    Height = 24,
                    Margin = new Thickness(0, 0, 12, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(img, 0);
                g.Children.Add(img);

                StackPanel nameStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                nameStack.Children.Add(new TextBlock
                {
                    Text = captured.DisplayName,
                    FontSize = 13,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = TextPrimary,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });

                string sub = captured.SkippedForSafety
                    ? captured.ErrorMessage
                    : Strings.Format("ClosedCountFormat",
                        captured.ProcessName,
                        captured.ProcessCount,
                        (string.IsNullOrEmpty(captured.ErrorMessage) ? "" : " • " + captured.ErrorMessage)
                        + (captured.ForceTerminated ? Strings.Get("ClosedForceTerminated") : Strings.Get("ClosedGracefully")));

                nameStack.Children.Add(new TextBlock
                {
                    Text = sub,
                    FontSize = 11,
                    Foreground = string.IsNullOrEmpty(captured.ErrorMessage) ? TextMuted : AccentAmber,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    ToolTip = sub
                });
                Grid.SetColumn(nameStack, 1);
                g.Children.Add(nameStack);

                TextBlock cpuTxt = new TextBlock
                {
                    Text = captured.SkippedForSafety ? "--" : ("CPU " + FormatPercent(captured.FreedCpuPercent)),
                    FontSize = 12,
                    Foreground = TextSecondary,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Margin = new Thickness(0, 0, 10, 0)
                };
                Grid.SetColumn(cpuTxt, 2);
                g.Children.Add(cpuTxt);

                TextBlock ramTxt = new TextBlock
                {
                    Text = captured.SkippedForSafety ? "--" : ConfigManager.FormatBytes(captured.FreedMemoryBytes),
                    FontSize = 13,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = captured.SkippedForSafety ? AccentAmber : AccentEmerald,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Margin = new Thickness(0, 0, 14, 0)
                };
                Grid.SetColumn(ramTxt, 3);
                g.Children.Add(ramTxt);

                if (captured.SkippedForSafety)
                {
                    StackPanel skipActions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    Border skipBadge = new Border
                    {
                        Background = BgCardWarn,
                        BorderBrush = BorderWarn,
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(7),
                        Padding = new Thickness(9, 5, 9, 5),
                        Margin = new Thickness(0, 0, 6, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        ToolTip = Strings.Get("BadgeProtectedTip")
                    };
                    skipBadge.Child = new TextBlock
                    {
                        Text = Strings.Get("BadgeProtected"),
                        FontSize = 11.5,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = AccentAmber
                    };

                    Button forceBtn = new Button
                    {
                        Content = Strings.Get("BtnForceClose"),
                        Style = (Style)Resources["SubtleButton"],
                        Padding = new Thickness(9, 5, 9, 5),
                        VerticalAlignment = VerticalAlignment.Center,
                        IsEnabled = !_isBusy,
                        ToolTip = Strings.Get("BtnForceCloseTip")
                    };
                    forceBtn.Click += delegate
                    {
                        if (_isBusy) return;
                        MessageBoxResult confirm = MessageBox.Show(
                            Strings.Format("DialogForceBody", captured.DisplayName ?? captured.ProcessName),
                            Strings.Get("DialogForceTitle"),
                            MessageBoxButton.YesNo,
                            MessageBoxImage.Warning,
                            MessageBoxResult.No);
                        if (confirm == MessageBoxResult.Yes)
                        {
                            ForceCloseSkippedAppAsync(captured);
                        }
                    };

                    skipActions.Children.Add(skipBadge);
                    skipActions.Children.Add(forceBtn);
                    Grid.SetColumn(skipActions, 4);
                    g.Children.Add(skipActions);
                }
                else if (captured.Restored)
                {
                    Border badge = new Border
                    {
                        Background = BgCardActive,
                        BorderBrush = BorderActive,
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(7),
                        Padding = new Thickness(10, 5, 10, 5),
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    badge.Child = new TextBlock
                    {
                        Text = Strings.Get("BadgeRestored"),
                        FontSize = 11.5,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = AccentEmerald
                    };
                    Grid.SetColumn(badge, 4);
                    g.Children.Add(badge);
                }
                else if (!string.IsNullOrEmpty(captured.AppUserModelId) ||
                         (!string.IsNullOrEmpty(captured.ExecutablePath) && File.Exists(captured.ExecutablePath)))
                {
                    Button restoreBtn = new Button
                    {
                        Content = Strings.Get("BtnRestore"),
                        Style = (Style)Resources["SubtleButton"],
                        Padding = new Thickness(10, 5, 10, 5),
                        VerticalAlignment = VerticalAlignment.Center,
                        IsEnabled = !_isBusy
                    };
                    restoreBtn.Click += delegate
                    {
                        if (_isBusy) return;
                        // K3: Guard single-app restore with _isBusy so bulk RestoreApps or duplicate clicks cannot race
                        _isBusy = true;
                        UpdateHeroAndMetrics();
                        RenderList(true);
                        SetFooterStatus(Strings.Format("StatusRestoringOne", captured.DisplayName ?? captured.ProcessName));

                        Task.Run(delegate
                        {
                            return _processManager.RestoreSingleApp(captured);
                        }).ContinueWith(delegate(Task<int> t)
                        {
                            Dispatcher.BeginInvoke(new Action(delegate
                            {
                                if (_isReallyExiting) return;
                                int st = (!t.IsFaulted) ? t.Result : 0;
                                if (t.IsFaulted)
                                    _configManager.LogError("RestoreSingleApp", t.Exception);
                                SaveSessionWithFeedback();
                                if (st > 0)
                                    SetFooterStatus(Strings.Format("StatusRestoredOne", captured.DisplayName));
                                else
                                    SetFooterStatus(Strings.Format("StatusRestoreOneFail", captured.DisplayName,
                                        string.IsNullOrEmpty(captured.ErrorMessage) ? "." : ": " + captured.ErrorMessage));
                                EndBusy();
                                UpdateHeroAndMetrics();
                                RenderList(true);
                            }));
                        });
                    };
                    Grid.SetColumn(restoreBtn, 4);
                    g.Children.Add(restoreBtn);
                }

                row.Child = g;
                _listPanel.Children.Add(row);
            }
        }

        private List<RunningAppGroup> GetFilteredRunningApps()
        {
            string query = (_searchBox.Text ?? "").Trim();
            if (string.IsNullOrEmpty(query))
                return _runningApps;

            return _runningApps.Where(a =>
                (a.DisplayName != null && a.DisplayName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) ||
                (a.ProcessName != null && a.ProcessName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
            ).ToList();
        }

        private List<RunningAppGroup> GetDisplayedRunningApps(List<RunningAppGroup> filtered)
        {
            if (_renderedRunningOrder == null || _renderedRunningOrder.Count == 0)
                return filtered;

            Dictionary<string, RunningAppGroup> byKey = new Dictionary<string, RunningAppGroup>(StringComparer.OrdinalIgnoreCase);
            foreach (RunningAppGroup app in filtered)
                byKey[app.GroupKey] = app;

            List<RunningAppGroup> displayed = new List<RunningAppGroup>();
            foreach (string key in _renderedRunningOrder)
            {
                RunningAppGroup app;
                if (byKey.TryGetValue(key, out app))
                    displayed.Add(app);
            }
            foreach (RunningAppGroup app in filtered)
            {
                if (!displayed.Contains(app))
                    displayed.Add(app);
            }
            return displayed;
        }

        private void RenderRunningAppsList(bool forceRebuild)
        {
            string query = (_searchBox.Text ?? "").Trim();
            List<RunningAppGroup> filtered = GetFilteredRunningApps();

            if (filtered.Count == 0)
            {
                _renderedRunningOrder.Clear();
                _runningRowVisuals.Clear();
                _listPanel.Children.Clear();
                _listPanel.Children.Add(new TextBlock
                {
                    Text = string.IsNullOrEmpty(query)
                        ? Strings.Get("EmptyRunning")
                        : Strings.Get("EmptySearch"),
                    Foreground = TextMuted,
                    FontSize = 13,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 48, 0, 0)
                });
                return;
            }

            List<string> newOrder = filtered.Select(a => a.GroupKey).ToList();
            bool sameOrder = !forceRebuild &&
                             newOrder.Count == _renderedRunningOrder.Count &&
                             !newOrder.Where((k, i) => !string.Equals(k, _renderedRunningOrder[i], StringComparison.OrdinalIgnoreCase)).Any();
            bool sameKeySet = !forceRebuild &&
                              newOrder.Count == _renderedRunningOrder.Count &&
                              newOrder.All(k => _runningRowVisuals.ContainsKey(k));

            if (sameOrder || sameKeySet)
            {
                foreach (RunningAppGroup app in filtered)
                {
                    RunningRowVisual vis;
                    if (_runningRowVisuals.TryGetValue(app.GroupKey, out vis))
                    {
                        vis.CurrentApp = app;
                        vis.CheckBox.IsChecked = app.IsSelected;
                        if (!vis.RowBorder.IsMouseOver || app.IsSelected)
                            vis.RowBorder.Background = app.IsSelected ? BgRowSelected : Brushes.Transparent;
                        vis.RowBorder.BorderBrush = app.IsSelected ? AccentIndigo : Brushes.Transparent;

                        vis.DetailText.Text = FormatAppDetail(app);
                        vis.CpuText.Text = FormatPercent(app.CpuPercent);
                        vis.CpuText.Foreground = app.CpuPercent >= 5.0 ? AccentAmber : TextSecondary;
                        vis.RamText.Text = ConfigManager.FormatBytes(app.MemoryBytes);
                        vis.RamText.Foreground = app.MemoryBytes >= 300L * 1024 * 1024 ? AccentAmber : TextPrimary;
                    }
                }
                if (sameKeySet && !sameOrder)
                {
                    _renderedRunningOrder = newOrder;
                    for (int i = 0; i < newOrder.Count; i++)
                    {
                        RunningRowVisual vis;
                        if (_runningRowVisuals.TryGetValue(newOrder[i], out vis))
                        {
                            int currentIndex = _listPanel.Children.IndexOf(vis.RowBorder);
                            if (currentIndex >= 0 && currentIndex != i)
                            {
                                _listPanel.Children.RemoveAt(currentIndex);
                                _listPanel.Children.Insert(i, vis.RowBorder);
                            }
                        }
                    }
                }
                return;
            }

            _listPanel.Children.Clear();
            _runningRowVisuals.Clear();
            _renderedRunningOrder = newOrder;

            foreach (RunningAppGroup app in filtered)
            {
                RunningRowVisual vis = CreateRunningAppRow(app);
                _runningRowVisuals[app.GroupKey] = vis;
                _listPanel.Children.Add(vis.RowBorder);
            }
        }

        private RunningRowVisual CreateRunningAppRow(RunningAppGroup app)
        {
            RunningRowVisual vis = new RunningRowVisual
            {
                GroupKey = app.GroupKey,
                CurrentApp = app
            };

            Border row = new Border
            {
                Background = app.IsSelected ? BgRowSelected : Brushes.Transparent,
                BorderBrush = app.IsSelected ? AccentIndigo : Brushes.Transparent,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(10, 8, 12, 8),
                Margin = new Thickness(4, 2, 4, 2),
                Cursor = Cursors.Hand,
                ToolTip = !string.IsNullOrEmpty(app.ExecutablePath) ? app.ExecutablePath : app.ProcessName
            };
            vis.RowBorder = row;

            row.MouseEnter += delegate
            {
                if (!vis.CurrentApp.IsSelected) row.Background = BgRowHover;
            };
            row.MouseLeave += delegate
            {
                row.Background = vis.CurrentApp.IsSelected ? BgRowSelected : Brushes.Transparent;
            };

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(82) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(98) });
            if (_session.IsActive)
            {
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            }

            CheckBox cb = new CheckBox
            {
                Style = (Style)Resources["ModernCheckBox"],
                IsChecked = app.IsSelected,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            };
            vis.CheckBox = cb;

            Action toggleSelection = delegate
            {
                RunningAppGroup current = vis.CurrentApp;
                bool isShift = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;
                bool nowSelected = !current.IsSelected;

                if (isShift && !string.IsNullOrEmpty(_lastClickedRowKey))
                {
                    List<RunningAppGroup> filtered = GetFilteredRunningApps();
                    filtered = GetDisplayedRunningApps(filtered);
                    int[] range = GetShiftRangeIndices(
                        filtered.Select(a => a.GroupKey).ToList(),
                        _lastClickedRowKey,
                        current.GroupKey);
                    if (range[0] >= 0)
                    {
                        int from = range[0];
                        int to = range[1];
                        for (int i = from; i <= to; i++)
                        {
                            // L9 & K4: Keep Shift+Click consistent with Select All by skipping Editor & Launch-Critical apps when bulk-selecting
                            if (nowSelected && (filtered[i].IsEditorApp || filtered[i].IsLaunchCritical))
                                continue;
                            SetAppSelectedState(filtered[i], nowSelected);
                        }
                        SaveSelectedRules();
                        UpdateHeroAndMetrics();
                        UpdateOfflineSavedStrip();
                        RenderList(false);
                        _lastClickedRowKey = current.GroupKey;
                        return;
                    }
                }

                SetAppSelectedState(current, nowSelected);
                _lastClickedRowKey = current.GroupKey;
                SaveSelectedRules();
                cb.IsChecked = nowSelected;
                row.Background = nowSelected ? BgRowSelected : BgRowHover;
                row.BorderBrush = nowSelected ? AccentIndigo : Brushes.Transparent;
                UpdateHeroAndMetrics();
                UpdateOfflineSavedStrip();
            };

            ContextMenu rowMenu = new ContextMenu();
            MenuItem ignoreItem = new MenuItem { Header = Strings.Get("MenuIgnoreApp") };
            ignoreItem.Click += delegate { IgnoreApp(vis.CurrentApp); };

            MenuItem openLocItem = new MenuItem { Header = Strings.Get("MenuOpenLocation") };
            openLocItem.Click += delegate
            {
                string path = vis.CurrentApp != null ? vis.CurrentApp.ExecutablePath : null;
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    try
                    {
                        System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + path + "\"");
                    }
                    catch { }
                }
            };
            rowMenu.Opened += delegate
            {
                string path = vis.CurrentApp != null ? vis.CurrentApp.ExecutablePath : null;
                openLocItem.IsEnabled = !string.IsNullOrEmpty(path) && File.Exists(path);
            };
            rowMenu.Items.Add(ignoreItem);
            rowMenu.Items.Add(openLocItem);
            row.ContextMenu = rowMenu;

            cb.Click += delegate(object s, RoutedEventArgs ev)
            {
                ev.Handled = true;
                toggleSelection();
            };

            row.MouseLeftButtonDown += delegate
            {
                _mouseDownRowKey = vis.GroupKey;
            };
            row.MouseLeftButtonUp += delegate
            {
                if (string.Equals(_mouseDownRowKey, vis.GroupKey, StringComparison.OrdinalIgnoreCase))
                {
                    _mouseDownRowKey = null;
                    toggleSelection();
                }
            };

            Grid.SetColumn(cb, 0);
            g.Children.Add(cb);

            Image img = new Image
            {
                Source = IconHelper.GetAppIcon(app.ExecutablePath),
                Width = 24,
                Height = 24,
                Margin = new Thickness(4, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(img, 1);
            g.Children.Add(img);

            StackPanel nameStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            StackPanel nameLine = new StackPanel { Orientation = Orientation.Horizontal };
            nameLine.Children.Add(new TextBlock
            {
                Text = app.DisplayName,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextPrimary,
                TextTrimming = TextTrimming.CharacterEllipsis
            });

            if (app.IsSuggested)
            {
                Border sugPill = new Border
                {
                    Background = Brush("#252945"),
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(6, 1, 6, 1),
                    Margin = new Thickness(8, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                sugPill.Child = new TextBlock
                {
                    Text = Strings.Get("BadgeSuggested"),
                    FontSize = 10,
                    FontWeight = FontWeights.Medium,
                    Foreground = Brush("#A5B4FC")
                };
                nameLine.Children.Add(sugPill);
            }
            else if (app.IsLaunchCritical)
            {
                Border lnchPill = new Border
                {
                    Background = BgCardActive,
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(6, 1, 6, 1),
                    Margin = new Thickness(8, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    ToolTip = Strings.Get("BadgeLauncherTip")
                };
                lnchPill.Child = new TextBlock
                {
                    Text = Strings.Get("BadgeLauncher"),
                    FontSize = 10,
                    FontWeight = FontWeights.Medium,
                    Foreground = AccentEmerald
                };
                nameLine.Children.Add(lnchPill);
            }
            else if (app.IsEditorApp)
            {
                Border edPill = new Border
                {
                    Background = BgCardWarn,
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(6, 1, 6, 1),
                    Margin = new Thickness(8, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    ToolTip = Strings.Get("BadgeEditorTip")
                };
                edPill.Child = new TextBlock
                {
                    Text = Strings.Get("BadgeEditor"),
                    FontSize = 10,
                    FontWeight = FontWeights.Medium,
                    Foreground = AccentAmber
                };
                nameLine.Children.Add(edPill);
            }

            TextBlock detailText = new TextBlock
            {
                Text = FormatAppDetail(app),
                FontSize = 11,
                Foreground = TextMuted,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            vis.DetailText = detailText;

            nameStack.Children.Add(nameLine);
            nameStack.Children.Add(detailText);
            Grid.SetColumn(nameStack, 2);
            g.Children.Add(nameStack);

            TextBlock cpuTxt = new TextBlock
            {
                Text = FormatPercent(app.CpuPercent),
                FontSize = 12,
                Foreground = app.CpuPercent >= 5.0 ? AccentAmber : TextSecondary,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 0, 12, 0),
                ToolTip = Strings.Get("CpuTip")
            };
            vis.CpuText = cpuTxt;
            Grid.SetColumn(cpuTxt, 3);
            g.Children.Add(cpuTxt);

            TextBlock ramTxt = new TextBlock
            {
                Text = ConfigManager.FormatBytes(app.MemoryBytes),
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = app.MemoryBytes >= 300L * 1024 * 1024 ? AccentAmber : TextPrimary,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right,
                ToolTip = Strings.Get("RamTip")
            };
            vis.RamText = ramTxt;
            Grid.SetColumn(ramTxt, 4);
            g.Children.Add(ramTxt);

            if (_session.IsActive)
            {
                Button closeNowBtn = new Button
                {
                    Content = Strings.Get("BtnCloseNow"),
                    Style = (Style)Resources["SubtleButton"],
                    Padding = new Thickness(10, 4, 10, 4),
                    Margin = new Thickness(12, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    IsEnabled = !_isBusy
                };
                closeNowBtn.Click += delegate(object s, RoutedEventArgs ev)
                {
                    ev.Handled = true;
                    CloseAdditionalAppAsync(vis.CurrentApp);
                };
                Grid.SetColumn(closeNowBtn, 5);
                g.Children.Add(closeNowBtn);
            }

            row.Child = g;
            return vis;
        }

        private static string FormatPercent(double val)
        {
            return Strings.IsTurkish
                ? string.Format("%{0:0.0}", val)
                : string.Format("{0:0.0}%", val);
        }

        private static string FormatAppDetail(RunningAppGroup app)
        {
            string baseText = app.ProcessCount > 1
                ? Strings.Format("ProcCountFormat", app.ProcessName, app.ProcessCount)
                : app.ProcessName;

            if (ProcessManager.IsGenericProcessName(app.ProcessName) && !string.IsNullOrEmpty(app.ExecutablePath))
            {
                try
                {
                    string folder = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(app.ExecutablePath));
                    if (!string.IsNullOrEmpty(folder))
                        baseText += " • " + folder;
                }
                catch { }
            }
            return baseText;
        }

        private void SetAppSelectedState(RunningAppGroup app, bool selected)
        {
            if (app == null) return;
            app.IsSelected = selected;
            if (selected)
            {
                _savedRules[app.GroupKey] = new SavedAppRule
                {
                    RuleKey = app.GroupKey,
                    ProcessName = app.ProcessName,
                    ExecutablePath = app.ExecutablePath,
                    AppUserModelId = app.AppUserModelId,
                    DisplayName = app.DisplayName
                };
            }
            else
            {
                RemoveMatchingRules(app);
            }
        }

        private void RemoveMatchingRules(RunningAppGroup app)
        {
            List<string> toRemove = _savedRules
                .Where(kv => ProcessManager.MatchesRule(kv.Value, app.ProcessName, app.ExecutablePath, app.AppUserModelId))
                .Select(kv => kv.Key)
                .ToList();
            foreach (string key in toRemove)
                _savedRules.Remove(key);
        }

        private void SelectSuggestedApps()
        {
            int added = 0;
            foreach (RunningAppGroup app in _runningApps)
            {
                if (app.IsSuggested && !app.IsSelected)
                {
                    SetAppSelectedState(app, true);
                    added++;
                }
            }
            SaveSelectedRules();
            UpdateHeroAndMetrics();
            UpdateOfflineSavedStrip();
            RenderList(false);

            SetFooterStatus(added > 0
                ? Strings.Format("StatusSuggestedAdded", added)
                : Strings.Get("StatusSuggestedNone"));
        }

        private void SelectAllVisibleApps()
        {
            if (_isBusy) return;
            List<RunningAppGroup> visible = GetFilteredRunningApps();
            int added = 0;
            int skippedProtected = 0;

            foreach (RunningAppGroup app in visible)
            {
                if (app.IsSelected) continue;
                // K4: Skip both Editor apps and Launch-Critical apps (Steam, DRM launchers, steamapps games)
                if (app.IsEditorApp || app.IsLaunchCritical)
                {
                    skippedProtected++;
                    continue;
                }
                SetAppSelectedState(app, true);
                added++;
            }

            if (added > 0)
            {
                SaveSelectedRules();
                UpdateHeroAndMetrics();
                UpdateOfflineSavedStrip();
                RenderList(false);
            }

            if (added > 0 && skippedProtected > 0)
                SetFooterStatus(Strings.Format("StatusSelectAllAddedSkippedEditors", added, skippedProtected));
            else if (added > 0)
                SetFooterStatus(Strings.Format("StatusSelectAllAdded", added));
            else
                SetFooterStatus(Strings.Get("StatusSelectAllNone"));
        }

        private void ClearSelection()
        {
            if (_isBusy) return;
            bool hasSearchFilter = !string.IsNullOrWhiteSpace(_searchBox.Text);
            if (hasSearchFilter)
            {
                List<RunningAppGroup> visible = GetFilteredRunningApps();
                int cleared = 0;
                foreach (RunningAppGroup app in visible)
                {
                    if (app.IsSelected)
                    {
                        SetAppSelectedState(app, false);
                        cleared++;
                    }
                }
                SaveSelectedRules();
                UpdateHeroAndMetrics();
                UpdateOfflineSavedStrip();
                RenderList(false);
                SetFooterStatus(Strings.Format("StatusClearedFiltered", cleared));
                return;
            }

            // O11: Confirm before wiping offline saved rules that aren't currently running
            int offlineCount = _savedRules.Values.Count(r =>
                !_runningApps.Any(a => ProcessManager.MatchesRule(r, a.ProcessName, a.ExecutablePath, a.AppUserModelId)));
            if (offlineCount > 0)
            {
                MessageBoxResult confirm = MessageBox.Show(
                    Strings.Format("DialogClearBody", offlineCount),
                    Strings.Get("DialogClearTitle"),
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question,
                    MessageBoxResult.No);
                if (confirm != MessageBoxResult.Yes)
                    return;
            }

            _savedRules.Clear();
            foreach (RunningAppGroup app in _runningApps)
                app.IsSelected = false;
            SaveSelectedRules();
            UpdateHeroAndMetrics();
            UpdateOfflineSavedStrip();
            RenderList(false);
            SetFooterStatus(Strings.Get("StatusCleared"));
        }

        private void SaveSelectedRules()
        {
            _config.SavedRules = _savedRules.Values
                .OrderBy(r => r.DisplayName ?? r.ProcessName, StringComparer.OrdinalIgnoreCase)
                .ToList();
            SaveConfigWithFeedback();
        }

        private void SaveConfigWithFeedback()
        {
            if (!_configManager.SaveConfig(_config))
            {
                SetFooterStatus(Strings.Format("StatusConfigSaveErr", _configManager.LastError ?? Strings.Get("StatusFileAccessErr")));
            }
        }

        private void SaveSessionWithFeedback()
        {
            if (!_configManager.SaveSession(_session))
            {
                SetFooterStatus(Strings.Format("StatusSessionSaveErr", _configManager.LastError ?? Strings.Get("StatusFileAccessErr")));
            }
        }

        private void CloseAdditionalAppAsync(RunningAppGroup app)
        {
            if (_isBusy || app == null) return;
            _isBusy = true;
            UpdateHeroAndMetrics();

            SavedAppRule rule = new SavedAppRule
            {
                RuleKey = app.GroupKey,
                ProcessName = app.ProcessName,
                ExecutablePath = app.ExecutablePath,
                AppUserModelId = app.AppUserModelId,
                DisplayName = app.DisplayName
            };
            bool graceful = _config.GracefulCloseFirst;
            bool protectUnsaved = _config.ProtectUnsavedWindows;
            List<SavedAppRule> ignoredSnapshot = _ignoredApps.Values.ToList();

            Task.Run(delegate
            {
                return _processManager.ActivateGameMode(new SavedAppRule[] { rule }, ignoredSnapshot, graceful, protectUnsaved);
            }).ContinueWith(delegate(Task<GameModeSession> t)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (!t.IsFaulted && t.Result != null)
                    {
                        foreach (ClosedAppRecord rec in t.Result.ClosedApps)
                        {
                            _session.ClosedApps.Add(rec);
                            _session.TotalFreedBytes += rec.FreedMemoryBytes;
                            _session.TotalFreedCpuPercent = Math.Min(100.0, _session.TotalFreedCpuPercent + rec.FreedCpuPercent);
                            _session.TotalProcessesClosed += rec.ProcessCount;
                        }
                        if (t.Result.SystemMemoryGainBytes > 0)
                            _session.SystemMemoryGainBytes += t.Result.SystemMemoryGainBytes;

                        SaveSessionWithFeedback();

                        ClosedAppRecord first = t.Result.ClosedApps.FirstOrDefault();
                        if (first != null && first.SkippedForSafety)
                            SetFooterStatus(app.DisplayName + ": " + first.ErrorMessage);
                        else
                            SetFooterStatus(Strings.Format("StatusClosedExtra",
                                app.DisplayName, ConfigManager.FormatBytes(t.Result.TotalFreedBytes)));
                    }
                    else if (t.IsFaulted)
                    {
                        _configManager.LogError("CloseAdditionalAppAsync", t.Exception);
                    }
                    EndBusy();
                    UpdateHeroAndMetrics();
                    RefreshDataAsync();
                    SyncTrayState();
                }));
            });
        }

        private void ForceCloseSkippedAppAsync(ClosedAppRecord skippedRecord)
        {
            if (_isBusy || skippedRecord == null) return;
            _isBusy = true;
            UpdateHeroAndMetrics();

            SavedAppRule rule = new SavedAppRule
            {
                RuleKey = skippedRecord.GroupKey,
                ProcessName = skippedRecord.ProcessName,
                ExecutablePath = skippedRecord.ExecutablePath,
                AppUserModelId = skippedRecord.AppUserModelId,
                DisplayName = skippedRecord.DisplayName
            };

            List<SavedAppRule> ignoredSnapshot = _ignoredApps.Values.ToList();

            Task.Run(delegate
            {
                return _processManager.ActivateGameMode(new SavedAppRule[] { rule }, ignoredSnapshot, false, false);
            }).ContinueWith(delegate(Task<GameModeSession> t)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (!t.IsFaulted && t.Result != null)
                    {
                        ClosedAppRecord closed = t.Result.ClosedApps.FirstOrDefault();
                        if (closed != null && closed.ProcessCount > 0)
                        {
                            _session.ClosedApps.Remove(skippedRecord);
                            _session.ClosedApps.Add(closed);
                            _session.TotalFreedBytes += closed.FreedMemoryBytes;
                            _session.TotalFreedCpuPercent = Math.Min(100.0, _session.TotalFreedCpuPercent + closed.FreedCpuPercent);
                            _session.TotalProcessesClosed += closed.ProcessCount;
                            if (t.Result.SystemMemoryGainBytes > 0)
                                _session.SystemMemoryGainBytes += t.Result.SystemMemoryGainBytes;
                            SaveSessionWithFeedback();
                            SetFooterStatus(Strings.Format("StatusForceClosed",
                                closed.DisplayName, ConfigManager.FormatBytes(closed.FreedMemoryBytes)));
                        }
                        else
                        {
                            SetFooterStatus(Strings.Format("StatusForceCloseNone", skippedRecord.DisplayName));
                        }
                    }
                    EndBusy();
                    UpdateHeroAndMetrics();
                    RenderList(true);
                    SyncTrayState();
                    RefreshDataAsync();
                }));
            });
        }

        private void RenderFailedRestorePanel()
        {
            _failedRestoreList.Children.Clear();
            if (_failedRestoreApps.Count == 0)
            {
                _failedRestorePanel.Visibility = Visibility.Collapsed;
                return;
            }

            foreach (ClosedAppRecord rec in _failedRestoreApps.ToList())
            {
                ClosedAppRecord captured = rec;
                Grid row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                StackPanel info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
                info.Children.Add(new TextBlock
                {
                    Text = captured.DisplayName ?? captured.ProcessName,
                    FontSize = 12.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = TextPrimary
                });
                info.Children.Add(new TextBlock
                {
                    Text = !string.IsNullOrEmpty(captured.ErrorMessage) ? captured.ErrorMessage : Strings.Get("FailedRestoreGeneric"),
                    FontSize = 11,
                    Foreground = TextSecondary,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                row.Children.Add(info);

                Button retryBtn = new Button
                {
                    Content = Strings.Get("BtnRetry"),
                    Style = (Style)Resources["SubtleButton"],
                    Padding = new Thickness(10, 4, 10, 4),
                    VerticalAlignment = VerticalAlignment.Center,
                    IsEnabled = !_isBusy
                };
                retryBtn.Click += delegate
                {
                    if (_isBusy) return;
                    // K3: Guard retry with _isBusy so duplicate clicks or Steam auto-reconcile cannot race
                    _isBusy = true;
                    UpdateHeroAndMetrics();
                    RenderFailedRestorePanel();
                    SetFooterStatus(Strings.Format("StatusRestoringOne", captured.DisplayName ?? captured.ProcessName));

                    Task.Run(delegate
                    {
                        return _processManager.RestoreSingleApp(captured);
                    }).ContinueWith(delegate(Task<int> t)
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            if (_isReallyExiting) return;
                            int st = (!t.IsFaulted) ? t.Result : 0;
                            if (t.IsFaulted)
                                _configManager.LogError("RetryRestoreApp", t.Exception);
                            if (st > 0)
                            {
                                _failedRestoreApps.Remove(captured);
                                SetFooterStatus(Strings.Format("StatusRestoredOne", captured.DisplayName ?? captured.ProcessName));
                            }
                            else
                            {
                                SetFooterStatus(Strings.Format("StatusRetryFail", captured.DisplayName ?? captured.ProcessName,
                                    string.IsNullOrEmpty(captured.ErrorMessage) ? "." : ": " + captured.ErrorMessage));
                            }
                            EndBusy();
                            UpdateHeroAndMetrics();
                            RenderFailedRestorePanel();
                        }));
                    });
                };
                Grid.SetColumn(retryBtn, 1);
                row.Children.Add(retryBtn);

                _failedRestoreList.Children.Add(row);
            }

            _failedRestorePanel.Visibility = Visibility.Visible;
        }

        private void ToggleGameModeAsync(bool fromTrayOrShortcut)
        {
            ToggleGameModeAsync(fromTrayOrShortcut, false);
        }

        private void ToggleGameModeAsync(bool fromTrayOrShortcut, bool fromSteamStop)
        {
            GameModeTransition transition = _gameModeController.ResolveToggle(
                _isBusy, _isReallyExiting, _session.IsActive, _savedRules.Count);
            if (transition == GameModeTransition.Exiting)
                return;
            if (transition == GameModeTransition.Busy)
            {
                if (fromTrayOrShortcut && !fromSteamStop)
                    _trayManager.ShowNotification(Strings.Get("AppTitle"), Strings.Get("TrayBusyBalloon"));
                return;
            }
            if (transition == GameModeTransition.NoRules)
            {
                if (fromTrayOrShortcut && !fromSteamStop)
                {
                    ShowAndActivate();
                    _trayManager.ShowNotification(Strings.Get("AppTitle"), Strings.Get("TraySelectFirstBalloon"));
                }
                SetFooterStatus(Strings.Get("StatusSelectOneFirst"));
                return;
            }

            if (!_session.IsActive)
            {
                _isBusy = true;
                _failedRestoreApps.Clear();
                RenderFailedRestorePanel();
                UpdateHeroAndMetrics();

                List<SavedAppRule> targets = _savedRules.Values.ToList();
                List<SavedAppRule> ignoredSnapshot = _ignoredApps.Values.ToList();
                bool graceful = _config.GracefulCloseFirst;
                bool protectUnsaved = _config.ProtectUnsavedWindows;

                Task.Run(delegate
                {
                    return _processManager.ActivateGameMode(targets, ignoredSnapshot, graceful, protectUnsaved, false,
                        delegate(GameModeSession sessionInProgress)
                        {
                            _configManager.SaveSession(sessionInProgress);
                        });
                }).ContinueWith(delegate(Task<GameModeSession> t)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (t.IsFaulted)
                        {
                            _configManager.LogError("ActivateGameMode", t.Exception);
                            SetFooterStatus(Strings.Format("StatusGenericError",
                                t.Exception != null ? t.Exception.GetBaseException().Message : Strings.Get("StatusUnknownError")));
                            EndBusy();
                            UpdateHeroAndMetrics();
                            return;
                        }

                        _session = t.Result;
                        _showRunningWhileActive = false;
                        SaveSessionWithFeedback();
                        EndBusy();
                        UpdateHeroAndMetrics();
                        UpdateOfflineSavedStrip();
                        UpdateIgnoredAppsStrip();
                        RenderList(true);
                        SyncTrayState();
                        RefreshDataAsync();

                        int closedApps = _session.ClosedApps.Count(a => !a.SkippedForSafety && a.ProcessCount > 0);
                        int skippedApps = _session.ClosedApps.Count(a => a.SkippedForSafety);

                        string msg;
                        if (closedApps > 0)
                        {
                            msg = Strings.Format("MsgActivated",
                                closedApps,
                                ConfigManager.FormatBytes(_session.TotalFreedBytes),
                                skippedApps > 0 ? Strings.Format("MsgActivatedSkippedSuffix", skippedApps) : "");
                        }
                        else if (skippedApps > 0)
                        {
                            msg = Strings.Format("MsgActivatedOnlySkipped", skippedApps);
                        }
                        else
                        {
                            msg = Strings.Get("MsgActivatedNone");
                        }

                        SetFooterStatus(msg);
                        if (fromTrayOrShortcut || !IsVisible)
                        {
                            _trayManager.ShowNotification(Strings.Get("TrayActiveTitle"), msg);
                        }
                    }));
                });
            }
            else
            {
                _isBusy = true;
                UpdateHeroAndMetrics();
                RenderList(true);

                bool shouldRestore = _config.RestoreOnExit;
                GameModeSession currentSession = _session;

                Task.Run(delegate
                {
                    RestoreResult res = shouldRestore
                        ? _processManager.RestoreApps(currentSession)
                        : new RestoreResult();
                    return res;
                }).ContinueWith(delegate(Task<RestoreResult> t)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        RestoreResult res = (!t.IsFaulted && t.Result != null) ? t.Result : new RestoreResult();
                        if (t.IsFaulted)
                            _configManager.LogError("RestoreApps", t.Exception);

                        if (shouldRestore && res.FailedApps.Count > 0)
                        {
                            _failedRestoreApps = currentSession.ClosedApps
                                .Where(a => !a.Restored && !a.SkippedForSafety && a.ProcessCount > 0)
                                .ToList();

                            string failedNames = string.Join(", ", res.FailedApps);
                            string msg = Strings.Format("MsgDeactivatedPartialFail",
                                res.RestoredCount, res.FailedApps.Count, failedNames);

                            _session = new GameModeSession { IsActive = false };
                            SaveSessionWithFeedback();
                            EndBusy();
                            UpdateHeroAndMetrics();
                            UpdateOfflineSavedStrip();
                            UpdateIgnoredAppsStrip();
                            RenderFailedRestorePanel();
                            RenderList(true);
                            SyncTrayState();
                            RefreshDataAsync();

                            SetFooterStatus(msg);
                            _trayManager.ShowNotification(Strings.Get("TrayPartialFailTitle"), msg, System.Windows.Forms.ToolTipIcon.Warning);
                            return;
                        }

                        _failedRestoreApps.Clear();
                        RenderFailedRestorePanel();

                        _session = new GameModeSession { IsActive = false };
                        SaveSessionWithFeedback();
                        EndBusy();
                        UpdateHeroAndMetrics();
                        UpdateOfflineSavedStrip();
                        UpdateIgnoredAppsStrip();
                        RenderList(true);
                        SyncTrayState();
                        RefreshDataAsync();

                        string okMsg;
                        if (shouldRestore)
                        {
                            if (res.RestoredCount > 0)
                                okMsg = Strings.Format("MsgDeactivatedRestored", res.RestoredCount);
                            else if (res.AlreadyRunningCount > 0)
                                okMsg = Strings.Get("MsgDeactivatedAlreadyRunning");
                            else
                                okMsg = Strings.Get("MsgDeactivatedNoneToRestore");
                        }
                        else
                        {
                            okMsg = Strings.Get("MsgDeactivatedNoRestore");
                        }

                        if (fromSteamStop)
                            okMsg = Strings.Format("SteamAutoStopMsg", okMsg);

                        SetFooterStatus(okMsg);
                        if (fromTrayOrShortcut || !IsVisible)
                        {
                            _trayManager.ShowNotification(Strings.Get("TrayEndedTitle"), okMsg);
                        }
                    }));
                });
            }
        }

        /// <summary>
        /// Unified busy exit point that schedules level-triggered Steam reconciliation (K1, K2 & K3).
        /// </summary>
        private void EndBusy()
        {
            _isBusy = false;
            if (!_isReallyExiting && _config.AutoSteamGameMode)
            {
                Dispatcher.BeginInvoke(new Action(ReconcileSteam), DispatcherPriority.Background);
            }
        }

        private void ReconcileSteam()
        {
            if (_isBusy || _isReallyExiting || !_config.AutoSteamGameMode) return;

            int running = _steamWatcher.ReadRunningAppId();
            int pendingId = _pendingSteamStartAppId;
            string pendingName = _pendingSteamStartName;
            _pendingSteamStartAppId = 0;
            _pendingSteamStartName = null;

            SteamReconcileAction action = ComputeSteamReconcileAction(
                _session.IsActive,
                _session.AutoActivatedBySteam,
                running,
                pendingId);

            if (action == SteamReconcileAction.StopGameMode)
            {
                ToggleGameModeAsync(true, true);
            }
            else if (action == SteamReconcileAction.StartGameMode)
            {
                string resolvedName = !string.IsNullOrWhiteSpace(pendingName)
                    ? pendingName
                    : _steamWatcher.TryReadGameName(running);
                StartGameModeForSteamAsync(running, resolvedName);
            }
        }

        private void OnSteamGameStarted(int appId, string gameName)
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (_isReallyExiting || !_config.AutoSteamGameMode) return;
                if (_session.IsActive) return;

                if (_isBusy)
                {
                    // K2: Record pending start so EndBusy -> ReconcileSteam picks it up regardless of operation duration
                    _pendingSteamStartAppId = appId;
                    _pendingSteamStartName = gameName;
                    return;
                }

                StartGameModeForSteamAsync(appId, gameName);
            }));
        }

        private void StartGameModeForSteamAsync(int appId, string gameName)
        {
            if (_isBusy || _isReallyExiting || !_config.AutoSteamGameMode) return;
            if (_session.IsActive) return;
            if (_savedRules.Count == 0) return;

            List<SavedAppRule> targets = _savedRules.Values
                .Where(r => !ProcessManager.IsLaunchCritical(r.ProcessName, r.ExecutablePath))
                .ToList();

            if (targets.Count == 0) return;

            _isBusy = true;
            _failedRestoreApps.Clear();
            RenderFailedRestorePanel();
            UpdateHeroAndMetrics();

            List<SavedAppRule> ignoredSnapshot = _ignoredApps.Values.ToList();
            bool graceful = _config.GracefulCloseFirst;
            bool protectUnsaved = _config.ProtectUnsavedWindows;

            Task.Run(delegate
            {
                return _processManager.ActivateGameMode(targets, ignoredSnapshot, graceful, protectUnsaved, true,
                    delegate(GameModeSession sessionInProgress)
                    {
                        _configManager.SaveSession(sessionInProgress);
                    });
            }).ContinueWith(delegate(Task<GameModeSession> t)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_isReallyExiting) return;

                    if (t.IsFaulted)
                    {
                        _configManager.LogError("SteamAutoActivateGameMode", t.Exception);
                        EndBusy();
                        UpdateHeroAndMetrics();
                        return;
                    }

                    _session = t.Result;
                    _session.AutoActivatedBySteam = true;
                    _session.SteamAppId = appId;
                    _session.SteamGameName = gameName;
                    _showRunningWhileActive = false;
                    SaveSessionWithFeedback();
                    EndBusy();
                    UpdateHeroAndMetrics();
                    UpdateOfflineSavedStrip();
                    UpdateIgnoredAppsStrip();
                    RenderList(true);
                    SyncTrayState();
                    RefreshDataAsync();

                    int closedApps = _session.ClosedApps.Count(a => !a.SkippedForSafety && a.ProcessCount > 0);
                    int skippedApps = _session.ClosedApps.Count(a => a.SkippedForSafety);

                    string baseMsg;
                    if (closedApps > 0)
                    {
                        baseMsg = Strings.Format("MsgActivated",
                            closedApps,
                            ConfigManager.FormatBytes(_session.TotalFreedBytes),
                            skippedApps > 0 ? Strings.Format("MsgActivatedSkippedSuffix", skippedApps) : "");
                    }
                    else if (skippedApps > 0)
                    {
                        baseMsg = Strings.Format("MsgActivatedOnlySkipped", skippedApps);
                    }
                    else
                    {
                        baseMsg = Strings.Get("MsgActivatedNone");
                    }

                    string gameSuffix = !string.IsNullOrWhiteSpace(gameName) ? " (" + gameName + ")" : "";
                    string fullMsg = Strings.Format("SteamAutoStartMsg", gameSuffix, baseMsg);
                    SetFooterStatus(fullMsg);
                    _trayManager.ShowNotification(Strings.Get("TrayActiveTitle"), fullMsg);
                }));
            });
        }

        private void OnSteamGameStopped(int appId)
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (_isReallyExiting || !_config.AutoSteamGameMode) return;
                _pendingSteamStartAppId = 0;
                _pendingSteamStartName = null;

                if (!_session.IsActive || !_session.AutoActivatedBySteam) return;
                if (_isBusy) return; // K2: EndBusy -> ReconcileSteam will see RunningAppID == 0 and stop automatically

                ToggleGameModeAsync(true, true);
            }));
        }

        private void SyncTrayState()
        {
            int closedApps = _session.ClosedApps.Count(a => !a.SkippedForSafety && a.ProcessCount > 0);
            string summary = _session.IsActive
                ? Strings.Format("TraySummaryShort", ConfigManager.FormatBytes(_session.TotalFreedBytes), closedApps)
                : "";
            _trayManager.UpdateState(_session.IsActive, _config.RestoreOnExit, _config.AutoSteamGameMode, summary);
        }

        private void SetFooterStatus(string text)
        {
            _footerStatusText.Text = text;
            _footerStatusText.ToolTip = text;
        }

        private static SolidColorBrush Brush(string hex)
        {
            SolidColorBrush b = (SolidColorBrush)(new BrushConverter().ConvertFrom(hex));
            b.Freeze();
            return b;
        }
    }
}
