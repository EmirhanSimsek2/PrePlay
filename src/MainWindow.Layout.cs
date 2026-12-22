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
    public partial class MainWindow : Window
    {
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
                Foreground = Theme.TextPrimary
            };
            _brandTaglineText = new TextBlock
            {
                Text = Strings.Get("AppTagline"),
                FontSize = 11.5,
                Foreground = Theme.TextMuted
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
                Background = Theme.BgCard,
                BorderBrush = Theme.BorderSubtle,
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
                Foreground = Theme.TextSecondary
            };
            ramPill.Child = _sysRamText;
            headerRight.Children.Add(ramPill);

            // Language Switcher Pill (EN | TR)
            Border langPill = new Border
            {
                Background = Theme.BgCard,
                BorderBrush = Theme.BorderSubtle,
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
                Background = Theme.BgCardWarn,
                BorderBrush = Theme.BorderWarn,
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
                Foreground = Theme.AccentAmber,
                TextWrapping = TextWrapping.Wrap
            };
            _adminWarningBanner.Child = _adminWarningText;
            Grid.SetRow(_adminWarningBanner, 1);
            root.Children.Add(_adminWarningBanner);

            // 2. HERO CARD
            _heroCard = new Border
            {
                Background = Theme.BgCard,
                BorderBrush = Theme.BorderSubtle,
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
                Fill = Theme.AccentIndigo,
                Margin = new Thickness(0, 0, 9, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _heroTitle = new TextBlock
            {
                Text = Strings.Get("HeroReady"),
                FontSize = 17,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary
            };
            titleRow.Children.Add(_statusDot);
            titleRow.Children.Add(_heroTitle);

            _heroSubtitle = new TextBlock
            {
                Text = Strings.Get("HeroSubReadyEmpty"),
                FontSize = 12.5,
                Foreground = Theme.TextSecondary,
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
                Background = Theme.BorderSubtle,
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
                Foreground = Theme.TextMuted,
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
                Background = Theme.BgCardWarn,
                BorderBrush = Theme.BorderWarn,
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
                Foreground = Theme.AccentAmber,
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
                if (_isBusy) return; // a running operation is writing the session file
                _session.PendingRestores.Clear();
                SaveSessionWithFeedback();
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
                Background = Theme.BgSurface,
                BorderBrush = Theme.BorderSubtle,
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
                Foreground = Theme.TextMuted,
                FontSize = 12.5,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            _searchBox = new TextBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = Theme.TextPrimary,
                CaretBrush = Theme.TextPrimary,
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
                Background = Theme.BgCard,
                BorderBrush = Theme.BorderSubtle,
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
                Background = Theme.BgCard,
                BorderBrush = Theme.BorderSubtle,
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
                Background = Theme.BgCard,
                BorderBrush = Theme.BorderSubtle,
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
                Foreground = Theme.TextMuted,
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
                Background = Theme.BgCard,
                BorderBrush = Theme.BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(14, 10, 14, 10)
            };
            StackPanel stack = new StackPanel();
            labelBlock = new TextBlock
            {
                Text = label,
                FontSize = 11.5,
                Foreground = Theme.TextMuted
            };
            valueBlock = new TextBlock
            {
                Text = value,
                FontSize = 18,
                FontWeight = FontWeights.Bold,
                Foreground = Theme.TextPrimary,
                Margin = new Thickness(0, 2, 0, 0)
            };
            stack.Children.Add(labelBlock);
            stack.Children.Add(valueBlock);
            card.Child = stack;
            return card;
        }
    }
}
