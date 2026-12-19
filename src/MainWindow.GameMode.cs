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
