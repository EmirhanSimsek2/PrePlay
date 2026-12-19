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

    }
}
