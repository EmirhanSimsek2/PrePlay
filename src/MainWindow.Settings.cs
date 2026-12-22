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
            _langEnBtn.Background = !isTr ? Theme.ButtonIndigo : Brushes.Transparent;
            _langEnBtn.Foreground = !isTr ? Brushes.White : Theme.TextSecondary;
            _langTrBtn.Background = isTr ? Theme.ButtonIndigo : Brushes.Transparent;
            _langTrBtn.Foreground = isTr ? Brushes.White : Theme.TextSecondary;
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
    }
}
