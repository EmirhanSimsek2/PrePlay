using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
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
        private void UpdateHeroAndMetrics()
        {
            ImageSource targetIcon = _session.IsActive ? _activeWindowIcon : _idleWindowIcon;
            if (!ReferenceEquals(Icon, targetIcon))
                Icon = targetIcon;

            if (_session.IsActive)
            {
                _heroCard.Background = Theme.BgCardActive;
                _heroCard.BorderBrush = Theme.BorderActive;
                _statusDot.Fill = Theme.AccentEmerald;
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
                _mainActionButton.Background = Theme.ButtonEmerald;

                _metricRamLabel.Text = Strings.Get("MetricRamActive");
                _metricRamValue.Text = ConfigManager.FormatBytes(_session.TotalFreedBytes);
                _metricRamValue.Foreground = Theme.AccentEmerald;
                _metricRamCard.BorderBrush = Theme.BorderActive;
                _metricRamCard.ToolTip = _session.SystemMemoryGainBytes > 0
                    ? Strings.Format("MetricRamTipSystemGain", ConfigManager.FormatBytes(_session.SystemMemoryGainBytes))
                    : Strings.Get("MetricRamTipActive");

                _metricCpuLabel.Text = Strings.Get("MetricCpuActive");
                _metricCpuValue.Text = FormatPercent(_session.TotalFreedCpuPercent);
                _metricCpuValue.Foreground = Theme.AccentEmerald;
                _metricCpuCard.BorderBrush = Theme.BorderActive;

                _metricAppsLabel.Text = Strings.Get("MetricAppsActive");
                _metricAppsValue.Text = Strings.Format("MetricAppsValue", closedAppCount, _session.TotalProcessesClosed);
                _metricAppsValue.Foreground = Theme.TextPrimary;
                _metricAppsCard.BorderBrush = Theme.BorderActive;

                _activeTabsPanel.Visibility = Visibility.Visible;
                _toolbarGrid.Visibility = _showRunningWhileActive ? Visibility.Visible : Visibility.Collapsed;
                UpdateTabStyles();
            }
            else
            {
                _heroCard.Background = Theme.BgCard;
                _heroCard.BorderBrush = Theme.BorderSubtle;
                _statusDot.Fill = Theme.AccentIndigo;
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
                _mainActionButton.Background = Theme.ButtonIndigo;

                _metricRamLabel.Text = Strings.Get("MetricRamReady");
                _metricRamValue.Text = ConfigManager.FormatBytes(estMem);
                _metricRamValue.Foreground = estMem > 0 ? Theme.AccentIndigo : Theme.TextPrimary;
                _metricRamCard.BorderBrush = Theme.BorderSubtle;
                _metricRamCard.ToolTip = Strings.Get("MetricRamTipReady");

                _metricCpuLabel.Text = Strings.Get("MetricCpuReady");
                _metricCpuValue.Text = FormatPercent(estCpu);
                _metricCpuValue.Foreground = Theme.TextPrimary;
                _metricCpuCard.BorderBrush = Theme.BorderSubtle;

                _metricAppsLabel.Text = Strings.Get("MetricAppsReady");
                _metricAppsValue.Text = Strings.Format("MetricAppsValue", selectedRunning.Count, estProcs);
                _metricAppsValue.Foreground = Theme.TextPrimary;
                _metricAppsCard.BorderBrush = Theme.BorderSubtle;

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
                _tabSummaryBtn.Background = Theme.ButtonEmerald;
                _tabSummaryBtn.Foreground = Brushes.White;
                _tabSummaryBtn.BorderBrush = Theme.AccentEmerald;

                _tabRunningBtn.Background = Theme.BgSurface;
                _tabRunningBtn.Foreground = Theme.TextSecondary;
                _tabRunningBtn.BorderBrush = Theme.BorderSubtle;
            }
            else
            {
                _tabRunningBtn.Background = Theme.ButtonIndigo;
                _tabRunningBtn.Foreground = Brushes.White;
                _tabRunningBtn.BorderBrush = Theme.AccentIndigo;

                _tabSummaryBtn.Background = Theme.BgSurface;
                _tabSummaryBtn.Foreground = Theme.TextSecondary;
                _tabSummaryBtn.BorderBrush = Theme.BorderSubtle;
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
                Foreground = Theme.TextMuted,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 2, 8, 2)
            });

            foreach (SavedAppRule rule in offlineRules)
            {
                SavedAppRule capturedRule = rule;
                Border chip = new Border
                {
                    Background = Theme.BgSurface,
                    BorderBrush = Theme.BorderSubtle,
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
                    Foreground = Theme.TextSecondary,
                    VerticalAlignment = VerticalAlignment.Center
                });
                Button removeBtn = new Button
                {
                    Content = "×",
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Foreground = Theme.TextMuted,
                    FontSize = 12,
                    FontWeight = FontWeights.Bold,
                    Margin = new Thickness(5, -1, 0, 0),
                    Padding = new Thickness(2, 0, 2, 0),
                    Cursor = Cursors.Hand,
                    FocusVisualStyle = (Style)Resources["FocusRing"],
                    ToolTip = Strings.Get("RemoveRuleTip")
                };
                AutomationProperties.SetName(removeBtn, Strings.Get("RemoveRuleTip") + ": " +
                    (capturedRule.DisplayName ?? capturedRule.ProcessName));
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
                Foreground = Theme.TextMuted,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 2, 8, 2)
            });

            foreach (SavedAppRule rule in ignoredList)
            {
                SavedAppRule capturedRule = rule;
                Border chip = new Border
                {
                    Background = Theme.BgSurface,
                    BorderBrush = Theme.BorderSubtle,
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
                    Foreground = Theme.TextMuted,
                    VerticalAlignment = VerticalAlignment.Center
                });
                Button removeBtn = new Button
                {
                    Content = "×",
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Foreground = Theme.TextMuted,
                    FontSize = 12,
                    FontWeight = FontWeights.Bold,
                    Margin = new Thickness(5, -1, 0, 0),
                    Padding = new Thickness(2, 0, 2, 0),
                    Cursor = Cursors.Hand,
                    FocusVisualStyle = (Style)Resources["FocusRing"],
                    ToolTip = Strings.Get("UnhideAppTip")
                };
                AutomationProperties.SetName(removeBtn, Strings.Get("UnhideAppTip") + ": " +
                    (capturedRule.DisplayName ?? capturedRule.ProcessName));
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

        private void RenderClosedSummaryList()
        {
            if (_session.ClosedApps.Count == 0)
            {
                _listPanel.Children.Add(new TextBlock
                {
                    Text = Strings.Get("EmptySummary"),
                    Foreground = Theme.TextMuted,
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
                    Background = captured.SkippedForSafety ? Theme.BgCardWarn : Theme.BgSurface,
                    BorderBrush = captured.SkippedForSafety ? Theme.BorderWarn : Theme.BorderSubtle,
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
                    Foreground = Theme.TextPrimary,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });

                string sub = captured.SkippedForSafety
                    ? captured.ErrorMessage
                    : captured.Planned
                    ? Strings.Get("ClosedInterrupted")
                    : Strings.Format("ClosedCountFormat",
                        captured.ProcessName,
                        captured.ProcessCount,
                        (string.IsNullOrEmpty(captured.ErrorMessage) ? "" : " • " + captured.ErrorMessage)
                        + (captured.ForceTerminated ? Strings.Get("ClosedForceTerminated") : Strings.Get("ClosedGracefully"))
                        + (captured.MultipleInstances ? Strings.Get("ClosedMultipleInstances") : ""));

                nameStack.Children.Add(new TextBlock
                {
                    Text = sub,
                    FontSize = 11,
                    Foreground = string.IsNullOrEmpty(captured.ErrorMessage) ? Theme.TextMuted : Theme.AccentAmber,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    ToolTip = sub
                });
                Grid.SetColumn(nameStack, 1);
                g.Children.Add(nameStack);

                TextBlock cpuTxt = new TextBlock
                {
                    Text = captured.SkippedForSafety ? "--" : ("CPU " + FormatPercent(captured.FreedCpuPercent)),
                    FontSize = 12,
                    Foreground = Theme.TextSecondary,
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
                    Foreground = captured.SkippedForSafety ? Theme.AccentAmber : Theme.AccentEmerald,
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
                        Background = Theme.BgCardWarn,
                        BorderBrush = Theme.BorderWarn,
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
                        Foreground = Theme.AccentAmber
                    };

                    bool offerForce = !captured.CloseNotAttempted;
                    Button closeSkippedBtn = new Button
                    {
                        Content = Strings.Get(offerForce ? "BtnForceClose" : "BtnCloseNow"),
                        Style = (Style)Resources["SubtleButton"],
                        Padding = new Thickness(9, 5, 9, 5),
                        VerticalAlignment = VerticalAlignment.Center,
                        IsEnabled = !_isBusy,
                        ToolTip = Strings.Get(offerForce ? "BtnForceCloseTip" : "BtnCloseSkippedTip")
                    };
                    closeSkippedBtn.Click += delegate
                    {
                        if (_isBusy) return;
                        if (!offerForce)
                        {
                            CloseSkippedAppAsync(captured, false);
                            return;
                        }
                        MessageBoxResult confirm = MessageBox.Show(
                            Strings.Format("DialogForceBody", captured.DisplayName ?? captured.ProcessName),
                            Strings.Get("DialogForceTitle"),
                            MessageBoxButton.YesNo,
                            MessageBoxImage.Warning,
                            MessageBoxResult.No);
                        if (confirm == MessageBoxResult.Yes)
                        {
                            CloseSkippedAppAsync(captured, true);
                        }
                    };

                    skipActions.Children.Add(skipBadge);
                    skipActions.Children.Add(closeSkippedBtn);
                    Grid.SetColumn(skipActions, 4);
                    g.Children.Add(skipActions);
                }
                else if (captured.Restored)
                {
                    Border badge = new Border
                    {
                        Background = Theme.BgCardActive,
                        BorderBrush = Theme.BorderActive,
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
                        Foreground = Theme.AccentEmerald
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

        private void RenderFailedRestorePanel()
        {
            _failedRestoreList.Children.Clear();
            if (_session.PendingRestores.Count == 0)
            {
                _failedRestorePanel.Visibility = Visibility.Collapsed;
                return;
            }

            foreach (ClosedAppRecord rec in _session.PendingRestores.ToList())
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
                    Foreground = Theme.TextPrimary
                });
                info.Children.Add(new TextBlock
                {
                    Text = !string.IsNullOrEmpty(captured.ErrorMessage) ? captured.ErrorMessage : Strings.Get("FailedRestoreGeneric"),
                    FontSize = 11,
                    Foreground = Theme.TextSecondary,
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
                                _session.PendingRestores.Remove(captured);
                                SaveSessionWithFeedback();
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
    }
}
