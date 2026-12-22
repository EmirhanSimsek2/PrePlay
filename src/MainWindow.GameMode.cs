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
                int gameId = _session.SteamAppId > 0 ? _session.SteamAppId : _steamWatcher.ReadRunningAppId();
                // If the game is already gone, the watcher reports its exit after the normal stop debounce
                _steamWatcher.AdoptActiveGame(gameId);
                _steamWatcher.Enabled = true;
                if (gameId == 0)
                    Dispatcher.BeginInvoke(new Action(ReconcileSteam), DispatcherPriority.Background);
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

        /// <summary>
        /// Replaces the current session with an inactive one. Apps that were closed but not restored stay
        /// in the retry list until they are restored or dismissed.
        /// </summary>
        private void EndSessionKeepingUnrestored(GameModeSession ended)
        {
            List<ClosedAppRecord> pending = new List<ClosedAppRecord>(_session.PendingRestores);
            SessionMerger.AddPending(pending, GetRetainedRestoreCandidates(ended));
            _session = new GameModeSession { IsActive = false, PendingRestores = pending };
        }

        private void AdoptActivatedSession(GameModeSession activated)
        {
            List<ClosedAppRecord> pending = new List<ClosedAppRecord>(_session.PendingRestores);
            SessionMerger.RemovePendingTrackedBy(pending, activated);
            activated.PendingRestores = pending;
            _session = activated;
        }

        /// <summary>
        /// Saves the close plan and progress of extra apps on top of the session that is already active (O4).
        /// </summary>
        private Func<GameModeSession, bool> CreateExtraCloseSaver()
        {
            GameModeSession current = _session;
            return delegate(GameModeSession inProgress)
            {
                return _configManager.SaveSession(SessionMerger.CreateSnapshot(current, inProgress.ClosedApps));
            };
        }

        private string PlanSaveFailedMessage()
        {
            return Strings.Format("StatusPlanSaveFailed", _configManager.LastError ?? Strings.Get("StatusFileAccessErr"));
        }

        /// <summary>
        /// Activation threw. If its plan was already saved, apps may be closed: keep that session so they can be restored.
        /// </summary>
        private void RecoverFailedActivation(GameModeSession lastSaved)
        {
            if (lastSaved == null) return;
            AdoptActivatedSession(lastSaved);
            SaveSessionWithFeedback();
            RenderList(true);
            SyncTrayState();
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
            Func<GameModeSession, bool> saver = CreateExtraCloseSaver();

            Task.Run(delegate
            {
                return _processManager.ActivateGameMode(new SavedAppRule[] { rule }, ignoredSnapshot, graceful, protectUnsaved, false, saver);
            }).ContinueWith(delegate(Task<GameModeSession> t)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (!t.IsFaulted && t.Result != null && t.Result.PlanSaveFailed)
                    {
                        SetFooterStatus(PlanSaveFailedMessage());
                    }
                    else if (!t.IsFaulted && t.Result != null)
                    {
                        SessionMerger.MergeClosedApps(
                            _session, t.Result.ClosedApps, t.Result.SystemMemoryGainBytes);
                        SessionMerger.RemovePendingTrackedBy(_session.PendingRestores, _session);
                        RenderFailedRestorePanel();

                        SaveSessionWithFeedback();

                        ClosedAppRecord first = t.Result.ClosedApps.FirstOrDefault();
                        if (first == null)
                            SetFooterStatus(Strings.Format("StatusCloseNowNone", app.DisplayName));
                        else if (first.SkippedForSafety || first.ProcessCount == 0)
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

        /// <summary>
        /// Closes an app that was left open. force=false sends WM_CLOSE with unsaved-window protection on;
        /// force=true is only offered after such an attempt was refused (O1).
        /// </summary>
        private void CloseSkippedAppAsync(ClosedAppRecord skippedRecord, bool force)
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
            Func<GameModeSession, bool> saver = CreateExtraCloseSaver();

            Task.Run(delegate
            {
                return _processManager.ActivateGameMode(new SavedAppRule[] { rule }, ignoredSnapshot, !force, !force, false, saver);
            }).ContinueWith(delegate(Task<GameModeSession> t)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (t.IsFaulted)
                    {
                        _configManager.LogError("CloseSkippedAppAsync", t.Exception);
                        SetFooterStatus(Strings.Format("StatusForceCloseNone", skippedRecord.DisplayName));
                    }
                    else if (t.Result.PlanSaveFailed)
                    {
                        SetFooterStatus(PlanSaveFailedMessage());
                    }
                    else
                    {
                        ClosedAppRecord closed = t.Result.ClosedApps.FirstOrDefault();
                        if (closed != null && (closed.ProcessCount > 0 || closed.SkippedForSafety))
                        {
                            _session.ClosedApps.Remove(skippedRecord);
                            SessionMerger.MergeClosedApps(
                                _session, new ClosedAppRecord[] { closed }, t.Result.SystemMemoryGainBytes);
                            SessionMerger.RemovePendingTrackedBy(_session.PendingRestores, _session);
                            RenderFailedRestorePanel();
                            SetFooterStatus(closed.SkippedForSafety
                                ? closed.DisplayName + ": " + closed.ErrorMessage
                                : Strings.Format(force ? "StatusForceClosed" : "StatusClosedOne",
                                    closed.DisplayName, ConfigManager.FormatBytes(closed.FreedMemoryBytes)));
                        }
                        else
                        {
                            SetFooterStatus(Strings.Format("StatusForceCloseNone", skippedRecord.DisplayName));
                        }
                        // Always: the plan written before closing must not stay on disk as if it were the outcome
                        SaveSessionWithFeedback();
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
                UpdateHeroAndMetrics();

                List<ClosedAppRecord> pendingSnapshot = new List<ClosedAppRecord>(_session.PendingRestores);
                GameModeSession lastSaved = null;
                List<SavedAppRule> targets = _savedRules.Values.ToList();
                List<SavedAppRule> ignoredSnapshot = _ignoredApps.Values.ToList();
                bool graceful = _config.GracefulCloseFirst;
                bool protectUnsaved = _config.ProtectUnsavedWindows;

                Task.Run(delegate
                {
                    return _processManager.ActivateGameMode(targets, ignoredSnapshot, graceful, protectUnsaved, false,
                        delegate(GameModeSession sessionInProgress)
                        {
                            sessionInProgress.PendingRestores = pendingSnapshot;
                            bool saved = _configManager.SaveSession(sessionInProgress);
                            if (saved) lastSaved = sessionInProgress;
                            return saved;
                        });
                }).ContinueWith(delegate(Task<GameModeSession> t)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (t.IsFaulted)
                        {
                            _configManager.LogError("ActivateGameMode", t.Exception);
                            RecoverFailedActivation(lastSaved);
                            SetFooterStatus(Strings.Format("StatusGenericError",
                                t.Exception != null ? t.Exception.GetBaseException().Message : Strings.Get("StatusUnknownError")));
                            EndBusy();
                            UpdateHeroAndMetrics();
                            return;
                        }

                        if (t.Result.PlanSaveFailed)
                        {
                            string failMsg = PlanSaveFailedMessage();
                            EndBusy();
                            UpdateHeroAndMetrics();
                            SetFooterStatus(failMsg);
                            if (fromTrayOrShortcut || !IsVisible)
                                _trayManager.ShowNotification(Strings.Get("AppTitle"), failMsg, System.Windows.Forms.ToolTipIcon.Warning);
                            return;
                        }

                        AdoptActivatedSession(t.Result);
                        _showRunningWhileActive = false;
                        SaveSessionWithFeedback();
                        EndBusy();
                        UpdateHeroAndMetrics();
                        UpdateOfflineSavedStrip();
                        UpdateIgnoredAppsStrip();
                        RenderFailedRestorePanel();
                        RenderList(true);
                        SyncTrayState();
                        RefreshDataAsync();

                        string msg = GameModeMessages.Activated(_session);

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

                        // Counted from the records, so nothing is lost even if RestoreApps itself failed
                        List<ClosedAppRecord> notRestored = GetRetainedRestoreCandidates(currentSession);
                        if (shouldRestore && notRestored.Count > 0)
                        {
                            string failedNames = string.Join(", ", notRestored.Select(a => a.DisplayName ?? a.ProcessName));
                            string msg = GameModeMessages.DeactivatedPartialFail(
                                res.RestoredCount, notRestored.Count, failedNames);

                            EndSessionKeepingUnrestored(currentSession);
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

                        _session = new GameModeSession { IsActive = false, PendingRestores = _session.PendingRestores };
                        SaveSessionWithFeedback();
                        EndBusy();
                        RenderFailedRestorePanel();
                        UpdateHeroAndMetrics();
                        UpdateOfflineSavedStrip();
                        UpdateIgnoredAppsStrip();
                        RenderList(true);
                        SyncTrayState();
                        RefreshDataAsync();

                        string okMsg = GameModeMessages.Deactivated(
                            shouldRestore, res.RestoredCount, res.AlreadyRunningCount);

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

            // Debounced value: a raw 0 may only be a launcher handoff in the middle of a game (K1)
            int running = _steamWatcher.ConfirmedAppId;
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
                if (!_config.AutoSteamGameMode) return;

                GameModeTransition transition = _gameModeController.ResolveSteamStart(
                    _isBusy, _isReallyExiting, _session.IsActive);
                if (transition == GameModeTransition.Busy)
                {
                    // K2: Record pending start so EndBusy -> ReconcileSteam picks it up regardless of operation duration
                    _pendingSteamStartAppId = appId;
                    _pendingSteamStartName = gameName;
                }
                else if (transition == GameModeTransition.Start)
                {
                    StartGameModeForSteamAsync(appId, gameName);
                }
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
            UpdateHeroAndMetrics();

            List<ClosedAppRecord> pendingSnapshot = new List<ClosedAppRecord>(_session.PendingRestores);
            GameModeSession lastSaved = null;
            List<SavedAppRule> ignoredSnapshot = _ignoredApps.Values.ToList();
            bool graceful = _config.GracefulCloseFirst;
            bool protectUnsaved = _config.ProtectUnsavedWindows;

            Task.Run(delegate
            {
                return _processManager.ActivateGameMode(targets, ignoredSnapshot, graceful, protectUnsaved, true,
                    delegate(GameModeSession sessionInProgress)
                    {
                        // Saved with the plan, so an interrupted session still ends with its game
                        sessionInProgress.AutoActivatedBySteam = true;
                        sessionInProgress.SteamAppId = appId;
                        sessionInProgress.SteamGameName = gameName;
                        sessionInProgress.PendingRestores = pendingSnapshot;
                        bool saved = _configManager.SaveSession(sessionInProgress);
                        if (saved) lastSaved = sessionInProgress;
                        return saved;
                    });
            }).ContinueWith(delegate(Task<GameModeSession> t)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_isReallyExiting) return;

                    if (t.IsFaulted)
                    {
                        _configManager.LogError("SteamAutoActivateGameMode", t.Exception);
                        RecoverFailedActivation(lastSaved);
                        EndBusy();
                        UpdateHeroAndMetrics();
                        return;
                    }

                    if (t.Result.PlanSaveFailed)
                    {
                        string failMsg = PlanSaveFailedMessage();
                        EndBusy();
                        UpdateHeroAndMetrics();
                        SetFooterStatus(failMsg);
                        _trayManager.ShowNotification(Strings.Get("AppTitle"), failMsg, System.Windows.Forms.ToolTipIcon.Warning);
                        return;
                    }

                    AdoptActivatedSession(t.Result);
                    _session.AutoActivatedBySteam = true;
                    _session.SteamAppId = appId;
                    _session.SteamGameName = gameName;
                    _showRunningWhileActive = false;
                    SaveSessionWithFeedback();
                    EndBusy();
                    UpdateHeroAndMetrics();
                    UpdateOfflineSavedStrip();
                    UpdateIgnoredAppsStrip();
                    RenderFailedRestorePanel();
                    RenderList(true);
                    SyncTrayState();
                    RefreshDataAsync();

                    string baseMsg = GameModeMessages.Activated(_session);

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
                if (_isBusy) return; // K2: EndBusy -> ReconcileSteam will see ConfirmedAppId == 0 and stop automatically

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
