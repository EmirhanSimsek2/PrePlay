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
                    Foreground = Theme.TextMuted,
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
                            vis.RowBorder.Background = app.IsSelected ? Theme.BgRowSelected : Brushes.Transparent;
                        vis.RowBorder.BorderBrush = app.IsSelected ? Theme.AccentIndigo : Brushes.Transparent;

                        vis.DetailText.Text = FormatAppDetail(app);
                        vis.CpuText.Text = FormatPercent(app.CpuPercent);
                        vis.CpuText.Foreground = app.CpuPercent >= 5.0 ? Theme.AccentAmber : Theme.TextSecondary;
                        vis.RamText.Text = ConfigManager.FormatBytes(app.MemoryBytes);
                        vis.RamText.Foreground = app.MemoryBytes >= 300L * 1024 * 1024 ? Theme.AccentAmber : Theme.TextPrimary;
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
                Background = app.IsSelected ? Theme.BgRowSelected : Brushes.Transparent,
                BorderBrush = app.IsSelected ? Theme.AccentIndigo : Brushes.Transparent,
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
                if (!vis.CurrentApp.IsSelected) row.Background = Theme.BgRowHover;
            };
            row.MouseLeave += delegate
            {
                row.Background = vis.CurrentApp.IsSelected ? Theme.BgRowSelected : Brushes.Transparent;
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
            AutomationProperties.SetName(cb, app.DisplayName ?? app.ProcessName ?? string.Empty);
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
                row.Background = nowSelected ? Theme.BgRowSelected : Theme.BgRowHover;
                row.BorderBrush = nowSelected ? Theme.AccentIndigo : Brushes.Transparent;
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
                Foreground = Theme.TextPrimary,
                TextTrimming = TextTrimming.CharacterEllipsis
            });

            if (app.IsSuggested)
            {
                Border sugPill = new Border
                {
                    Background = Theme.FromHex("#252945"),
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
                    Foreground = Theme.FromHex("#A5B4FC")
                };
                nameLine.Children.Add(sugPill);
            }
            else if (app.IsLaunchCritical)
            {
                Border lnchPill = new Border
                {
                    Background = Theme.BgCardActive,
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
                    Foreground = Theme.AccentEmerald
                };
                nameLine.Children.Add(lnchPill);
            }
            else if (app.IsEditorApp)
            {
                Border edPill = new Border
                {
                    Background = Theme.BgCardWarn,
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
                    Foreground = Theme.AccentAmber
                };
                nameLine.Children.Add(edPill);
            }

            TextBlock detailText = new TextBlock
            {
                Text = FormatAppDetail(app),
                FontSize = 11,
                Foreground = Theme.TextMuted,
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
                Foreground = app.CpuPercent >= 5.0 ? Theme.AccentAmber : Theme.TextSecondary,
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
                Foreground = app.MemoryBytes >= 300L * 1024 * 1024 ? Theme.AccentAmber : Theme.TextPrimary,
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
    }
}
