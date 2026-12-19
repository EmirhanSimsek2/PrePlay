using System;
using System.Collections.Generic;

namespace PrePlay
{
    public class SavedAppRule
    {
        public string RuleKey { get; set; }
        public string ProcessName { get; set; }
        public string ExecutablePath { get; set; }
        public string AppUserModelId { get; set; }
        public string DisplayName { get; set; }
    }

    public class AppConfig
    {
        // Legacy name-only list kept for backward compatibility with v1.0 configs
        public List<string> SelectedProcessNames { get; set; }
        // Path-aware rules (K2)
        public List<SavedAppRule> SavedRules { get; set; }
        // User-hidden apps that should always stay running (whitelist)
        public List<SavedAppRule> IgnoredApps { get; set; }
        public bool RestoreOnExit { get; set; }
        public bool MinimizeToTrayOnClose { get; set; }
        public bool GracefulCloseFirst { get; set; }
        public bool ProtectUnsavedWindows { get; set; }
        public bool ShowBackgroundProcesses { get; set; }
        public bool AutoSteamGameMode { get; set; }
        public bool StartWithWindows { get; set; }
        public string Language { get; set; }

        public AppConfig()
        {
            SelectedProcessNames = new List<string>();
            SavedRules = new List<SavedAppRule>();
            IgnoredApps = new List<SavedAppRule>();
            RestoreOnExit = true;
            MinimizeToTrayOnClose = true;
            GracefulCloseFirst = true;
            ProtectUnsavedWindows = true;
            ShowBackgroundProcesses = true;
            AutoSteamGameMode = false;
            StartWithWindows = false;
            Language = "en";
        }
    }

    public class RunningAppGroup
    {
        public string GroupKey { get; set; }
        public string ProcessName { get; set; }
        public string DisplayName { get; set; }
        public string ExecutablePath { get; set; }
        public string AppUserModelId { get; set; }
        public int ProcessCount { get; set; }
        public long MemoryBytes { get; set; }
        public double CpuPercent { get; set; }
        public bool HasVisibleWindow { get; set; }
        public bool IsSelected { get; set; }
        public bool IsSuggested { get; set; }
        public bool IsEditorApp { get; set; }
        public bool IsLaunchCritical { get; set; }
        public List<int> ProcessIds { get; set; }

        public RunningAppGroup()
        {
            ProcessIds = new List<int>();
        }
    }

    public class ClosedAppRecord
    {
        public string GroupKey { get; set; }
        public string ProcessName { get; set; }
        public string DisplayName { get; set; }
        public string ExecutablePath { get; set; }
        public string AppUserModelId { get; set; }
        public string WorkingDirectory { get; set; }
        public int ProcessCount { get; set; }
        public long FreedMemoryBytes { get; set; }
        public double FreedCpuPercent { get; set; }
        public bool Restored { get; set; }
        public bool SkippedForSafety { get; set; }
        public bool ForceTerminated { get; set; }
        public string Arguments { get; set; }
        public string ErrorMessage { get; set; }
    }

    public class GameModeSession
    {
        public bool IsActive { get; set; }
        public bool AutoActivatedBySteam { get; set; }
        public int SteamAppId { get; set; }
        public string SteamGameName { get; set; }
        public long BootTimeUtcTicks { get; set; }
        public string StartedAtIso { get; set; }
        public long TotalFreedBytes { get; set; }
        public long SystemMemoryGainBytes { get; set; }
        public double TotalFreedCpuPercent { get; set; }
        public int TotalProcessesClosed { get; set; }
        public List<ClosedAppRecord> ClosedApps { get; set; }
        public List<string> Warnings { get; set; }

        public GameModeSession()
        {
            ClosedApps = new List<ClosedAppRecord>();
            Warnings = new List<string>();
        }
    }

    public class SystemMemoryInfo
    {
        public ulong TotalBytes { get; set; }
        public ulong AvailableBytes { get; set; }
        public ulong UsedBytes { get { return TotalBytes > AvailableBytes ? TotalBytes - AvailableBytes : 0; } }
        public int LoadPercent { get; set; }
    }

    public class RestoreResult
    {
        public int RestoredCount { get; set; }
        public int AlreadyRunningCount { get; set; }
        public List<string> FailedApps { get; set; }

        public RestoreResult()
        {
            FailedApps = new List<string>();
        }
    }
}
