using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Text.RegularExpressions;
using System.Threading;

namespace PrePlay
{
    public class ProcessManager
    {
        private readonly object _syncLock = new object();
        private readonly Dictionary<int, TimeSpan> _lastCpuTimes = new Dictionary<int, TimeSpan>();
        private readonly Dictionary<string, Queue<double>> _cpuHistory = new Dictionary<string, Queue<double>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _displayNameCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private DateTime _lastSampleUtc = DateTime.MinValue;

        private readonly int _currentPid;
        private readonly int _currentSessionId;
        private readonly string _windowsDir;
        private readonly string _programFilesDir;
        private readonly string _programFilesX86Dir;
        private readonly string _programDataDir;

        private static readonly Regex SquirrelVersionRegex = new Regex(@"^app-\d+\.\d+", RegexOptions.IgnoreCase);
        private static readonly Regex NumericVersionDirRegex = new Regex(@"^v?\d+\.\d+(\.\d+)*(-[A-Za-z0-9\.]+)?$", RegexOptions.IgnoreCase);
        private static readonly Regex WindowsAppsPackageRegex = new Regex(@"^(?<name>[^_]+)_\d+\.\d+\.\d+\.\d+_[^_]*_[^_]*_(?<pub>[a-z0-9]+)$", RegexOptions.IgnoreCase);

        private static readonly HashSet<string> ProtectedProcesses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            // Windows OS Core & Shell
            "idle", "system", "registry", "memory compression", "secure system",
            "smss", "csrss", "wininit", "winlogon", "services", "lsass", "lsaiso",
            "svchost", "fontdrvhost", "dwm", "sihost", "taskhostw", "explorer",
            "ctfmon", "conhost", "openconsole", "tabtip", "tabtip32",
            "runtimebroker", "shellexperiencehost", "startmenuexperiencehost",
            "searchhost", "searchindexer", "searchapp", "textinputhost",
            "applicationframehost", "dllhost", "wmiprvse",
            "audiodg", "spoolsv", "dashost", "wlanext", "taskmgr", "perfmon",
            "lockapp", "logonui", "systemsettings", "useroobebroker", "widgets",
            "widgetservice", "widgetboard", "phoneexperiencehost",
            "microsoftstartfeedprovider", "startexperiencesapp", "webexperiencehost",
            "crossdeviceresume", "crossdeviceservice",
            "msedgewebview2", "vmmem", "vmmemwsl", "wslservice",
            "werfault", "werfaultsecure", "wermgr",

            // Game Input & Xbox Gaming Services (killing breaks gamepads/controllers!)
            "gamingservices", "gamingservicesnet",
            "gameinputredistservice", "gameinputrawinputproxy", "gameinputsvc", "xboxservice",

            // Security / Antivirus
            "msmpeng", "nissrv", "securityhealthservice", "securityhealthsystray",
            "smartscreen", "mpdefendercoreservice", "mcshield",

            // Anti-Cheat & Required Game Clients (K3)
            "vgtray", "vgc", "faceitclient", "faceitservice", "faceit",
            "riotclientservices", "riotclientux", "riotclientuxrender", "riotclientcrashhandler",
            "easyanticheat", "easyanticheat_eos", "beservice", "bedaisy", "pba", "pnkbstra", "pnkbstrb",
            "eaanticheat.gameservice",
            "eaanticheat.gameservicelauncher",
            "gamemon", "gamemon64", "xcoronahost", "sguard64", "sguard", "ace-tray",

            // GPU Drivers & Overlays (K3)
            "nvdisplay.container", "nvcontainer", "nvtelemetrycontainer", "nvwebhelper",
            "nvidia share", "nvidia overlay", "nvidia app", "nvsphelper64", "nvprofileupdater64",
            "radeonsoftware", "amdrsserv", "amdrssrcext", "amdow", "amddvr", "cncmd",
            "igfxem", "igfxtray", "igfxcuiservice", "rtss", "rtsshooksloader64", "msiafterburner",

            // Audio, OEM Performance/Fan & Gaming Peripherals (killing cuts audio, fan curves, or Fn keys)
            "rtkauduservice64", "ravbg64", "realtek", "nahimicservice", "nahimicsvc64",
            "lghub", "lghub_agent", "lghub_updater", "lghub_system_tray",
            "rzsynapse", "rzsdkservice", "razer synapse", "razer central", "razerappengine",
            "icue", "corsair.service", "corsairservice",
            "steelseriesgg", "steelseriesggclient", "steelseriessonar", "sonar",
            "voicemeeter", "voicemeeterpro", "voicemeeter8",
            "armourycrate", "armourycrate.usersessionhelper",
            "omencommandcenterbackground", "hpsystemeventutilityhost", "hpsystemeventutilitybackground",
            "overlayhelper", "hpmedianetwork", "omeninstallmonitor", "omengaminghub", "omenoverlay",

            // Crash handlers & standalone telemetry helpers (never close/relaunch independently)
            "crashpad_handler", "googlecrashhandler", "googlecrashhandler64",
            "crashreporter", "electroncrashhandler", "spotifycrashhandler",

            // VPN Clients (K3)
            "wireguard", "openvpn-gui", "openvpn", "tailscale-ipn", "cloudflare warp", "warp-svc",
            "nordvpn", "protonvpn", "protonvpn.client", "mullvad vpn",

            // Self
            "preplay", "oyunoncesi"
        };

        private static readonly string[] ProtectedPathFragments = new string[]
        {
            "\\riot vanguard\\",
            "\\easyanticheat",
            "\\battleye\\",
            "\\faceit ac\\",
            "\\ea anticheat\\",
            "\\nprotect\\",
            "\\xigncode\\",
            "\\microsoft gameinput\\",
            "\\xboxservice\\",
            "\\nvidia corporation\\",
            "\\amd\\cnext\\",
            "\\realtek\\",
            "\\lghub\\",
            "\\logitech gaming software\\",
            "\\razer\\synapse",
            "\\corsair\\corsair icue",
            "\\steelseries\\gg\\",
            "\\hp\\omen",
            "\\hp\\hp omen",
            "\\hp\\hp system",
            "\\hp\\hp system event utility",
            "\\omencommandcenter",
            "\\omengaminghub",
            "\\omencap\\",
            "\\windowsapps\\ad2f1837.",
            "\\common files\\microsoft shared\\ink\\",
            "\\windows\\systemapps\\",
            "\\windows\\immersivecontrolpanel\\",
            "\\windowsapps\\microsoft.windows",
            "\\windowsapps\\microsoftwindows.",
            "\\windowsapps\\microsoft.ui",
            "\\windowsapps\\microsoft.sechealthui",
            "\\windowsapps\\microsoft.desktopappinstaller",
            "\\windowsapps\\microsoft.gamingservices",
            "\\windowsapps\\microsoft.xbox",
            "\\windowsapps\\microsoft.storepurchaseapp",
            "\\windowsapps\\microsoft.startexperiencesapp",
            "\\windowsapps\\microsoft.bing"
        };

        /// <summary>
        /// Antivirus and VPN vendor folder fragments anchored to Program Files / ProgramData so a username
        /// like C:\Users\Eset\... never causes false positives (L5).
        /// </summary>
        private static readonly string[] ProtectedAvProgramFragments = new string[]
        {
            "\\mcafee\\",
            "\\avast software\\",
            "\\avg\\",
            "\\kaspersky lab\\",
            "\\bitdefender\\",
            "\\eset\\",
            "\\malwarebytes\\",
            "\\norton\\",
            "\\norton security\\",
            "\\sophos\\",
            "\\nordvpn\\",
            "\\proton\\vpn\\",
            "\\protonvpn\\",
            "\\mullvad vpn\\"
        };

        /// <summary>
        /// Game launchers required by DRM games (e.g. Steam launching EA/Ubisoft/Rockstar games - K4).
        /// Skipped by Select All and blocked from automatic closure.
        /// </summary>
        private static readonly HashSet<string> GameLauncherProcesses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "eadesktop", "eabackgroundservice", "origin",
            "upc", "ubisoftconnect",
            "battle.net",
            "epicgameslauncher", "epicwebhelper",
            "galaxyclient", "galaxyclientservice",
            "rockstarlauncher", "launcherpatcher", "socialclubhelper",
            "playnite.desktopapp", "playnite.fullscreenapp",
            "hoyoplay", "xboxpcapp"
        };

        private static readonly HashSet<string> AllowedWindowsUserApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "notepad", "mspaint", "calc", "calculatorapp", "wordpad", "snippingtool",
            "windowsterminal", "wt", "photos", "microsoft.photos"
        };

        /// <summary>
        /// Generic runtimes / helpers that MUST match by exact path so different apps never collide (K2).
        /// </summary>
        private static readonly HashSet<string> GenericRuntimeNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "java", "javaw", "python", "pythonw", "node", "electron",
            "update", "helper", "dotnet", "cmd", "powershell", "pwsh", "wscript", "cscript"
        };

        private class TrackedProcess : IDisposable
        {
            public int Pid;
            public IntPtr Handle;
            public string ProcessName;
            public string ExecutablePath;
            public long MemoryBytes;
            public double CpuPercent;
            public bool HadVisibleWindow;
            public string Arguments;
            public List<IntPtr> InitialWindows;
            public List<IntPtr> HiddenWindows;

            public void Dispose()
            {
                if (Handle != IntPtr.Zero)
                {
                    NativeMethods.CloseHandle(Handle);
                    Handle = IntPtr.Zero;
                }
            }
        }

        private class PendingGroupClose
        {
            public string GroupKey;
            public string ProcessName;
            public string DisplayName;
            public string ExecutablePath;
            public string AppUserModelId;
            public bool IsEditorApp;
            public bool HadAnyVisibleWindow;
            public bool SentHiddenClose;
            public ClosedAppRecord Record;
            public List<TrackedProcess> Processes = new List<TrackedProcess>();
        }

        public static bool ShouldSkipDocumentEditor(bool steamAutoMode, bool isDocumentEditor)
        {
            return steamAutoMode && isDocumentEditor;
        }

        public static bool ShouldPostHiddenRetry(bool alreadySentHiddenClose, bool groupStillHasVisibleWindow)
        {
            return !alreadySentHiddenClose && !groupStillHasVisibleWindow;
        }

        public static ClosedAppRecord CreateSteamSkippedEditorRecord(string processName, string exePath, string appUserModelId)
        {
            string displayName = MakeFriendlyName(processName);
            return new ClosedAppRecord
            {
                GroupKey = ComputeGroupKey(processName, exePath),
                ProcessName = processName,
                DisplayName = displayName,
                ExecutablePath = exePath,
                AppUserModelId = appUserModelId,
                WorkingDirectory = !string.IsNullOrEmpty(exePath) ? Path.GetDirectoryName(exePath) : null,
                ProcessCount = 0,
                SkippedForSafety = true,
                CloseNotAttempted = true,
                ErrorMessage = Strings.Format("SteamSkippedEditor", displayName)
            };
        }

        public static string ExtractProcessArguments(string commandLine)
        {
            if (string.IsNullOrWhiteSpace(commandLine)) return null;

            string trimmed = commandLine.TrimStart();
            if (trimmed.StartsWith("\"", StringComparison.Ordinal))
            {
                int closingQuote = trimmed.IndexOf('"', 1);
                if (closingQuote >= 0)
                    return trimmed.Substring(closingQuote + 1).Trim();
            }
            else
            {
                int exeEnd = trimmed.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
                if (exeEnd >= 0)
                    return trimmed.Substring(exeEnd + 4).Trim();

                int firstSpace = trimmed.IndexOf(' ');
                if (firstSpace >= 0)
                    return trimmed.Substring(firstSpace + 1).Trim();
            }
            return null;
        }

        public static string BuildBrowserRestoreArguments(string processName, string exePath, string savedArguments)
        {
            string expectedPath;
            if (string.Equals(processName, "chrome", StringComparison.OrdinalIgnoreCase))
                expectedPath = @"\Google\Chrome\Application\chrome.exe";
            else if (string.Equals(processName, "msedge", StringComparison.OrdinalIgnoreCase))
                expectedPath = @"\Microsoft\Edge\Application\msedge.exe";
            else if (string.Equals(processName, "brave", StringComparison.OrdinalIgnoreCase))
                expectedPath = @"\BraveSoftware\Brave-Browser\Application\brave.exe";
            else if (string.Equals(processName, "vivaldi", StringComparison.OrdinalIgnoreCase))
                expectedPath = @"\Vivaldi\Application\vivaldi.exe";
            else
                return savedArguments;

            if (string.IsNullOrEmpty(exePath) ||
                !exePath.Replace('/', '\\').EndsWith(expectedPath, StringComparison.OrdinalIgnoreCase))
                return savedArguments;

            if (!string.IsNullOrEmpty(savedArguments) &&
                (Regex.IsMatch(savedArguments, @"(?:^|\s)--app(?:-id)?=", RegexOptions.IgnoreCase) ||
                 savedArguments.IndexOf("http://", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 savedArguments.IndexOf("https://", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 savedArguments.IndexOf("file://", StringComparison.OrdinalIgnoreCase) >= 0))
                return savedArguments;

            if (!string.IsNullOrWhiteSpace(savedArguments) &&
                Regex.IsMatch(savedArguments, @"(?:^|\s)--restore-last-session(?:=|\s|$)", RegexOptions.IgnoreCase))
                return savedArguments;

            if (string.IsNullOrWhiteSpace(savedArguments))
                return "--restore-last-session";

            string separator = char.IsWhiteSpace(savedArguments[savedArguments.Length - 1]) ? string.Empty : " ";
            return savedArguments + separator + "--restore-last-session";
        }

        public static string TryGetProcessArguments(int pid)
        {
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "SELECT CommandLine FROM Win32_Process WHERE ProcessId = " + pid.ToString()))
                {
                    foreach (ManagementBaseObject process in searcher.Get())
                    {
                        object commandLine = process["CommandLine"];
                        if (commandLine != null)
                            return SanitizeRestoredArguments(ExtractProcessArguments(commandLine.ToString()));
                    }
                }
            }
            catch { }
            return null;
        }

        public static string SanitizeRestoredArguments(string arguments)
        {
            if (string.IsNullOrWhiteSpace(arguments))
                return null;

            List<string> tokens = SplitRawArguments(arguments);
            if (tokens == null)
                return null;

            List<string> safeTokens = new List<string>();
            for (int i = 0; i < tokens.Count; i++)
            {
                string text = tokens[i].Replace("\"", "").ToLowerInvariant();

                // The value may continue in a token we cannot attribute safely: keep nothing
                if (text.Contains("authorization:"))
                    return null;

                if (text.StartsWith("-", StringComparison.Ordinal) || text.StartsWith("/", StringComparison.Ordinal))
                {
                    int separator = text.IndexOfAny(new char[] { '=', ':' });
                    string name = separator >= 0 ? text.Substring(0, separator) : text;
                    if (IsSensitiveArgumentName(name))
                    {
                        if (separator < 0)
                            i++; // the value is the next argument
                        else if (separator == text.Length - 1)
                            return null; // "--password= value": unclear where the value is
                        continue;
                    }
                }

                if (SensitiveAssignmentRegex.IsMatch(text) || UrlCredentialsRegex.IsMatch(text))
                    continue;

                safeTokens.Add(tokens[i]);
            }
            string result = string.Join(" ", safeTokens.ToArray()).Trim();
            return string.IsNullOrEmpty(result) ? null : result;
        }

        private static readonly Regex SensitiveAssignmentRegex = new Regex(
            @"(token|password|passwd|pwd|secret|api[_-]?key|authorization)=", RegexOptions.IgnoreCase);
        private static readonly Regex UrlCredentialsRegex = new Regex(@"://[^/\s:@]+:[^/\s@]+@");

        private static bool IsSensitiveArgumentName(string name)
        {
            string plain = name.TrimStart('-', '/').Replace("-", "").Replace("_", "");
            if (plain == "auth" || plain == "pw" || plain == "pwd" || plain == "pass" || plain == "passphrase")
                return true;
            return plain.Contains("token") || plain.Contains("password") || plain.Contains("passwd") ||
                   plain.Contains("secret") || plain.Contains("apikey") || plain.Contains("authorization") ||
                   plain.Contains("credential");
        }

        /// <summary>
        /// Splits by Windows quoting rules (quotes, backslash-escaped quotes) but keeps each argument's original
        /// text, so it can be joined back unchanged. Returns null when a quote is never closed.
        /// </summary>
        private static List<string> SplitRawArguments(string arguments)
        {
            List<string> tokens = new List<string>();
            int start = -1;
            int backslashes = 0;
            bool inQuotes = false;
            for (int i = 0; i < arguments.Length; i++)
            {
                char ch = arguments[i];
                if (!inQuotes && char.IsWhiteSpace(ch))
                {
                    if (start >= 0)
                        tokens.Add(arguments.Substring(start, i - start));
                    start = -1;
                    backslashes = 0;
                    continue;
                }
                if (start < 0)
                    start = i;
                if (ch == '"' && backslashes % 2 == 0)
                    inQuotes = !inQuotes;
                backslashes = ch == '\\' ? backslashes + 1 : 0;
            }
            if (inQuotes)
                return null;
            if (start >= 0)
                tokens.Add(arguments.Substring(start));
            return tokens;
        }

        public static Dictionary<int, string> TryGetProcessArgumentsMap()
        {
            Dictionary<int, string> result = new Dictionary<int, string>();
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "SELECT ProcessId, CommandLine FROM Win32_Process"))
                {
                    foreach (ManagementBaseObject process in searcher.Get())
                    {
                        object pidValue = process["ProcessId"];
                        object commandLineValue = process["CommandLine"];
                        if (pidValue == null || commandLineValue == null)
                            continue;

                        int pid;
                        if (!int.TryParse(pidValue.ToString(), out pid))
                            continue;

                        string arguments = ExtractProcessArguments(commandLineValue.ToString());
                        if (!string.IsNullOrEmpty(arguments))
                            result[pid] = SanitizeRestoredArguments(arguments);
                    }
                }
            }
            catch { }
            return result;
        }

        public static bool IsHelperProcessArguments(string arguments)
        {
            if (string.IsNullOrEmpty(arguments))
                return false;

            string lower = arguments.ToLowerInvariant();
            return lower.Contains("--type=") ||
                   lower.Contains("crashpad-handler") ||
                   lower.Contains("renderer") ||
                   lower.Contains("gpu-process");
        }

        public static string SelectPrimaryArguments(IList<string> arguments, IList<bool> visibleWindows)
        {
            if (arguments == null)
                return null;

            for (int i = 0; i < arguments.Count; i++)
            {
                if (visibleWindows != null && i < visibleWindows.Count && visibleWindows[i] &&
                    !IsHelperProcessArguments(arguments[i]))
                {
                    return arguments[i];
                }
            }

            for (int i = 0; i < arguments.Count; i++)
            {
                if (!IsHelperProcessArguments(arguments[i]))
                    return arguments[i];
            }
            return null;
        }

        public ProcessManager()
        {
            using (Process me = Process.GetCurrentProcess())
            {
                _currentPid = me.Id;
                _currentSessionId = me.SessionId;
            }
            _windowsDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\') + "\\";
            _programFilesDir = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles).TrimEnd('\\') + "\\";
            _programFilesX86Dir = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86).TrimEnd('\\') + "\\";
            _programDataDir = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData).TrimEnd('\\') + "\\";
        }

        public bool IsProtected(string processName)
        {
            return IsProtected(processName, null);
        }

        /// <summary>
        /// Enforces name, C:\Windows\, anti-cheat, driver, peripheral, and system WindowsApps protection (K2 & K3).
        /// NEVER bypassed by saved user rules.
        /// </summary>
        public bool IsProtected(string processName, string exePath)
        {
            if (string.IsNullOrWhiteSpace(processName)) return true;
            if (ProtectedProcesses.Contains(processName)) return true;

            string lowerName = processName.ToLowerInvariant();
            if (lowerName.IndexOf("crashpad", StringComparison.Ordinal) >= 0 ||
                lowerName.EndsWith("crashhandler", StringComparison.Ordinal) ||
                lowerName.EndsWith("crashhandler64", StringComparison.Ordinal) ||
                lowerName.EndsWith("crashreporter", StringComparison.Ordinal))
            {
                return true;
            }

            if (!string.IsNullOrEmpty(exePath))
            {
                if (exePath.StartsWith(_windowsDir, StringComparison.OrdinalIgnoreCase))
                {
                    if (!AllowedWindowsUserApps.Contains(processName))
                        return true;
                }

                string lower = exePath.ToLowerInvariant();
                bool isAllowedUserApp = AllowedWindowsUserApps.Contains(processName);
                for (int i = 0; i < ProtectedPathFragments.Length; i++)
                {
                    string frag = ProtectedPathFragments[i];
                    if (isAllowedUserApp && frag == "\\windowsapps\\microsoft.windows")
                        continue;
                    if (lower.IndexOf(frag, StringComparison.Ordinal) >= 0)
                        return true;
                }

                bool inSystemProgramRoot =
                    exePath.StartsWith(_programFilesDir, StringComparison.OrdinalIgnoreCase) ||
                    exePath.StartsWith(_programFilesX86Dir, StringComparison.OrdinalIgnoreCase) ||
                    exePath.StartsWith(_programDataDir, StringComparison.OrdinalIgnoreCase);

                if (inSystemProgramRoot)
                {
                    for (int i = 0; i < ProtectedAvProgramFragments.Length; i++)
                    {
                        if (lower.IndexOf(ProtectedAvProgramFragments[i], StringComparison.Ordinal) >= 0)
                            return true;
                    }
                }
            }

            return false;
        }

        public static bool IsGenericProcessName(string processName)
        {
            if (string.IsNullOrWhiteSpace(processName)) return true;
            return GenericRuntimeNames.Contains(processName);
        }

        public static bool IsSteamCoreProcess(string processName)
        {
            if (string.IsNullOrWhiteSpace(processName)) return false;
            return string.Equals(processName, "steam", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(processName, "steamwebhelper", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(processName, "steamservice", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(processName, "gameoverlayui", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsLaunchCritical(string processName, string exePath)
        {
            if (IsSteamCoreProcess(processName)) return true;
            if (!string.IsNullOrWhiteSpace(processName) && GameLauncherProcesses.Contains(processName))
                return true;
            if (!string.IsNullOrEmpty(exePath) &&
                exePath.IndexOf("\\steamapps\\", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            if (!string.IsNullOrEmpty(exePath))
            {
                string lower = exePath.ToLowerInvariant();
                if (lower.IndexOf("\\epic games\\", StringComparison.Ordinal) >= 0 ||
                    lower.IndexOf("\\xboxgames\\", StringComparison.Ordinal) >= 0 ||
                    lower.IndexOf("\\gog galaxy\\", StringComparison.Ordinal) >= 0 ||
                    lower.IndexOf("\\galaxyclient\\", StringComparison.Ordinal) >= 0 ||
                    lower.IndexOf("\\gog.com\\galaxy\\", StringComparison.Ordinal) >= 0 ||
                    lower.IndexOf("\\rockstar games\\", StringComparison.Ordinal) >= 0 ||
                    lower.IndexOf("\\riot games\\", StringComparison.Ordinal) >= 0 ||
                    lower.IndexOf("\\ubisoft game launcher\\", StringComparison.Ordinal) >= 0 ||
                    lower.IndexOf("\\ea games\\", StringComparison.Ordinal) >= 0)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Produces a stable path-aware group key. For Squirrel versioned dirs (e.g. Discord\app-1.0.9xxx\Discord.exe),
        /// normalizes to the app root folder so version updates don't break saved rules (K2 & O3).
        /// </summary>
        public static string ComputeGroupKey(string processName, string exePath)
        {
            string normName = (processName ?? "").Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(exePath))
                return normName;

            // Generic runtimes (node/python/java) MUST preserve exact versioned paths (nvm/pyenv/JDK)
            string normPath = IsGenericProcessName(processName)
                ? NormalizeExactPath(exePath)
                : NormalizeRulePath(exePath);
            return normName + "|" + normPath;
        }

        public static string NormalizeExactPath(string exePath)
        {
            if (string.IsNullOrWhiteSpace(exePath)) return "";
            try
            {
                return Path.GetFullPath(exePath).TrimEnd('\\').ToLowerInvariant();
            }
            catch
            {
                return exePath.Trim().ToLowerInvariant();
            }
        }

        public static string NormalizeRulePath(string exePath)
        {
            if (string.IsNullOrWhiteSpace(exePath)) return "";
            try
            {
                string full = Path.GetFullPath(exePath).TrimEnd('\\').ToLowerInvariant();
                string[] parts = full.Split('\\');
                List<string> normalized = new List<string>(parts.Length);

                for (int i = 0; i < parts.Length; i++)
                {
                    string seg = parts[i];
                    // 1. Normalize WindowsApps versioned package folders (e.g. MSTeams_24xxx_x64__8wekyb3d8bbwe -> msteams__8wekyb3d8bbwe)
                    if (i > 0 && parts[i - 1] == "windowsapps")
                    {
                        Match m = WindowsAppsPackageRegex.Match(seg);
                        if (m.Success)
                        {
                            normalized.Add(m.Groups["name"].Value + "__" + m.Groups["pub"].Value);
                            continue;
                        }
                    }

                    // 2. Skip versioned subdirectories (Squirrel app-1.0.9xxx or numeric 2025.1.2 / 1.2.3) except the executable filename itself
                    if (i < parts.Length - 1 && (SquirrelVersionRegex.IsMatch(seg) || NumericVersionDirRegex.IsMatch(seg)))
                    {
                        continue;
                    }

                    normalized.Add(seg);
                }

                return string.Join("\\", normalized.ToArray());
            }
            catch
            {
                return exePath.Trim().ToLowerInvariant();
            }
        }

        public static bool MatchesRule(SavedAppRule rule, string processName, string exePath)
        {
            return MatchesRule(rule, processName, exePath, null);
        }

        public static bool MatchesRule(SavedAppRule rule, string processName, string exePath, string aumid)
        {
            if (rule == null || string.IsNullOrWhiteSpace(rule.ProcessName)) return false;

            // Direct Store/MSIX identity match when both have AUMID (immune to Store version updates)
            if (!string.IsNullOrWhiteSpace(rule.AppUserModelId) && !string.IsNullOrWhiteSpace(aumid))
            {
                if (string.Equals(rule.AppUserModelId, aumid, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(rule.ProcessName, processName, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            if (!string.Equals(rule.ProcessName, processName, StringComparison.OrdinalIgnoreCase))
                return false;

            // Generic runtimes (java, python, node, etc.) MUST match exact full path without version stripping (K2)
            if (IsGenericProcessName(processName))
            {
                if (string.IsNullOrWhiteSpace(rule.ExecutablePath) || string.IsNullOrWhiteSpace(exePath))
                    return false;
                return string.Equals(NormalizeExactPath(rule.ExecutablePath), NormalizeExactPath(exePath), StringComparison.OrdinalIgnoreCase);
            }

            // If rule specifies a path, verify it matches normalized path
            if (!string.IsNullOrWhiteSpace(rule.ExecutablePath))
            {
                if (string.IsNullOrWhiteSpace(exePath))
                    return false;
                return string.Equals(NormalizeRulePath(rule.ExecutablePath), NormalizeRulePath(exePath), StringComparison.OrdinalIgnoreCase);
            }

            // Legacy name-only rule for non-generic app
            return true;
        }

        public List<RunningAppGroup> ScanRunningApps(IList<SavedAppRule> savedRules, bool includeBackgroundApps)
        {
            // Single EnumWindows pass for all visible windows (O6)
            Dictionary<int, List<IntPtr>> visibleWindows = NativeMethods.GetVisibleWindowsByPid();

            DateTime nowUtc = DateTime.UtcNow;
            double elapsedMs;
            Dictionary<int, TimeSpan> prevCpuSnapshot;

            lock (_syncLock)
            {
                elapsedMs = _lastSampleUtc == DateTime.MinValue ? 0 : (nowUtc - _lastSampleUtc).TotalMilliseconds;
                prevCpuSnapshot = new Dictionary<int, TimeSpan>(_lastCpuTimes);
            }

            bool canComputeCpu = elapsedMs >= 150 && elapsedMs <= 60000;
            int coreCount = Math.Max(1, Environment.ProcessorCount);

            Dictionary<int, TimeSpan> newCpuTimes = new Dictionary<int, TimeSpan>();
            Dictionary<string, RunningAppGroup> groups = new Dictionary<string, RunningAppGroup>(StringComparer.OrdinalIgnoreCase);

            Process[] processes = Process.GetProcesses();
            foreach (Process proc in processes)
            {
                IntPtr hProc = IntPtr.Zero;
                try
                {
                    int pid = proc.Id;
                    if (pid == _currentPid || pid <= 4)
                        continue;

                    if (proc.SessionId != _currentSessionId)
                        continue;

                    string name = proc.ProcessName;
                    if (ProtectedProcesses.Contains(name))
                        continue;

                    // Single OpenProcess requesting query + terminate capability (K3: skips elevated/protected procs cleanly)
                    hProc = NativeMethods.OpenProcess(
                        NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION | NativeMethods.PROCESS_TERMINATE,
                        false,
                        pid);

                    if (hProc == IntPtr.Zero)
                        continue;

                    string exePath = NativeMethods.TryGetExecutablePath(hProc);
                    if (IsProtected(name, exePath))
                        continue;

                    string aumid = NativeMethods.TryGetAppUserModelId(hProc);
                    bool hasWindow = visibleWindows.ContainsKey(pid);
                    bool isSelectedRule = savedRules != null && savedRules.Any(r => MatchesRule(r, name, exePath, aumid));

                    if (string.IsNullOrEmpty(exePath) && !hasWindow)
                        continue;

                    if (!includeBackgroundApps && !hasWindow && !isSelectedRule)
                        continue;

                    long fallbackMem = 0;
                    try { fallbackMem = proc.PrivateMemorySize64; } catch { }
                    long memBytes = NativeMethods.TryGetPrivateWorkingSetBytes(hProc, fallbackMem);

                    double cpuPct = 0;
                    try
                    {
                        TimeSpan totalCpu = proc.TotalProcessorTime;
                        newCpuTimes[pid] = totalCpu;
                        TimeSpan prevCpu;
                        if (canComputeCpu && prevCpuSnapshot.TryGetValue(pid, out prevCpu))
                        {
                            double deltaMs = (totalCpu - prevCpu).TotalMilliseconds;
                            if (deltaMs > 0)
                            {
                                cpuPct = (deltaMs / (elapsedMs * coreCount)) * 100.0;
                                if (cpuPct > 100.0) cpuPct = 100.0;
                            }
                        }
                    }
                    catch { }

                    string groupKey = ComputeGroupKey(name, exePath);
                    RunningAppGroup group;
                    if (!groups.TryGetValue(groupKey, out group))
                    {
                        group = new RunningAppGroup
                        {
                            GroupKey = groupKey,
                            ProcessName = name,
                            DisplayName = ResolveDisplayName(name, exePath),
                            ExecutablePath = exePath,
                            AppUserModelId = aumid,
                            IsSelected = isSelectedRule,
                            IsSuggested = !IsGenericProcessName(name) && ConfigManager.SuggestedHeavyApps.Contains(name),
                            IsEditorApp = ConfigManager.DocumentEditorApps.Contains(name),
                            IsLaunchCritical = IsLaunchCritical(name, exePath)
                        };
                        groups[groupKey] = group;
                    }
                    else if (string.IsNullOrEmpty(group.AppUserModelId) && !string.IsNullOrEmpty(aumid))
                    {
                        group.AppUserModelId = aumid;
                    }

                    group.ProcessCount++;
                    group.MemoryBytes += memBytes;
                    group.CpuPercent += cpuPct;
                    group.ProcessIds.Add(pid);

                    if (hasWindow)
                    {
                        group.HasVisibleWindow = true;
                        if (!string.IsNullOrEmpty(exePath))
                        {
                            group.ExecutablePath = exePath;
                            group.DisplayName = ResolveDisplayName(name, exePath);
                        }
                    }
                }
                catch
                {
                    // Process exited during scan
                }
                finally
                {
                    if (hProc != IntPtr.Zero)
                        NativeMethods.CloseHandle(hProc);
                    proc.Dispose();
                }
            }

            List<RunningAppGroup> result = new List<RunningAppGroup>();
            lock (_syncLock)
            {
                _lastCpuTimes.Clear();
                foreach (KeyValuePair<int, TimeSpan> kvp in newCpuTimes)
                    _lastCpuTimes[kvp.Key] = kvp.Value;
                _lastSampleUtc = nowUtc;

                foreach (RunningAppGroup g in groups.Values)
                {
                    if (!includeBackgroundApps && !g.HasVisibleWindow && !g.IsSelected)
                        continue;

                    double rawCpu = Math.Min(100.0, g.CpuPercent);
                    Queue<double> hist;
                    if (!_cpuHistory.TryGetValue(g.GroupKey, out hist))
                    {
                        hist = new Queue<double>();
                        _cpuHistory[g.GroupKey] = hist;
                    }
                    if (canComputeCpu)
                    {
                        hist.Enqueue(rawCpu);
                        while (hist.Count > 3) hist.Dequeue();
                    }
                    g.CpuPercent = hist.Count > 0 ? hist.Average() : rawCpu;
                    result.Add(g);
                }

                // Prune stale CPU history keys
                List<string> staleKeys = _cpuHistory.Keys.Where(k => !groups.ContainsKey(k)).ToList();
                foreach (string sk in staleKeys)
                    _cpuHistory.Remove(sk);
            }

            result.Sort((a, b) =>
            {
                int memCmp = b.MemoryBytes.CompareTo(a.MemoryBytes);
                if (memCmp != 0) return memCmp;
                return string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
            });

            return result;
        }

        public GameModeSession ActivateGameMode(IList<SavedAppRule> targetRules, bool gracefulCloseFirst, bool protectUnsavedWindows)
        {
            return ActivateGameMode(targetRules, null, gracefulCloseFirst, protectUnsavedWindows);
        }

        public GameModeSession ActivateGameMode(IList<SavedAppRule> targetRules, IList<SavedAppRule> ignoredRules, bool gracefulCloseFirst, bool protectUnsavedWindows)
        {
            return ActivateGameMode(targetRules, ignoredRules, gracefulCloseFirst, protectUnsavedWindows, false);
        }

        public GameModeSession ActivateGameMode(IList<SavedAppRule> targetRules, IList<SavedAppRule> ignoredRules, bool gracefulCloseFirst, bool protectUnsavedWindows, bool skipDocumentEditorsForSteam)
        {
            return ActivateGameMode(targetRules, ignoredRules, gracefulCloseFirst, protectUnsavedWindows, skipDocumentEditorsForSteam, (Func<GameModeSession, bool>)null);
        }

        public GameModeSession ActivateGameMode(IList<SavedAppRule> targetRules, IList<SavedAppRule> ignoredRules, bool gracefulCloseFirst, bool protectUnsavedWindows, bool skipDocumentEditorsForSteam, Action<GameModeSession> sessionProgressCallback)
        {
            Func<GameModeSession, bool> saver = null;
            if (sessionProgressCallback != null)
                saver = delegate(GameModeSession s) { sessionProgressCallback(s); return true; };
            return ActivateGameMode(targetRules, ignoredRules, gracefulCloseFirst, protectUnsavedWindows, skipDocumentEditorsForSteam, saver);
        }

        /// <summary>
        /// saveProgress is first called with the full plan BEFORE any WM_CLOSE. If it returns false, nothing is closed
        /// and the returned session is inactive with PlanSaveFailed set (O4).
        /// </summary>
        public GameModeSession ActivateGameMode(IList<SavedAppRule> targetRules, IList<SavedAppRule> ignoredRules, bool gracefulCloseFirst, bool protectUnsavedWindows, bool skipDocumentEditorsForSteam, Func<GameModeSession, bool> saveProgress)
        {
            GameModeSession session = new GameModeSession
            {
                IsActive = true,
                BootTimeUtcTicks = NativeMethods.GetSystemBootTimeUtcTicks(),
                BootId = NativeMethods.GetBootId(),
                BootUptimeMs = NativeMethods.GetUptimeMs(),
                StartedAtIso = DateTime.Now.ToString("o")
            };

            if (targetRules == null || targetRules.Count == 0)
                return session;

            // Ensure fresh CPU delta measurement even when triggered from tray (O9)
            bool needWarmup;
            lock (_syncLock)
            {
                needWarmup = _lastSampleUtc == DateTime.MinValue || (DateTime.UtcNow - _lastSampleUtc).TotalSeconds > 5.0;
            }
            if (needWarmup)
            {
                ScanRunningApps(targetRules, true);
                Thread.Sleep(500);
            }

            SystemMemoryInfo memBefore = NativeMethods.GetSystemMemoryInfo();
            List<RunningAppGroup> snapshot = ScanRunningApps(targetRules, true);
            Dictionary<string, RunningAppGroup> snapshotByKey = new Dictionary<string, RunningAppGroup>(StringComparer.OrdinalIgnoreCase);
            foreach (RunningAppGroup g in snapshot)
            {
                if (g.IsSelected && !g.IsLaunchCritical &&
                    (ignoredRules == null || !ignoredRules.Any(r => MatchesRule(r, g.ProcessName, g.ExecutablePath, g.AppUserModelId))))
                {
                    snapshotByKey[g.GroupKey] = g;
                }
            }

            if (snapshotByKey.Count == 0)
                return session;

            Dictionary<int, List<IntPtr>> visibleWindowsBefore = NativeMethods.GetVisibleWindowsByPid();
            Dictionary<int, List<IntPtr>> hiddenWindowsBefore = NativeMethods.GetHiddenOwnerlessWindowsByPid();
            Dictionary<int, string> processArguments = TryGetProcessArgumentsMap();
            Dictionary<string, PendingGroupClose> pendingGroups = new Dictionary<string, PendingGroupClose>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> skippedSteamEditorKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // Step 1: Open & HOLD Win32 handles for every verified target process (prevents PID reuse - O2 & K2)
            Process[] allProcs = Process.GetProcesses();
            foreach (Process proc in allProcs)
            {
                try
                {
                    int pid = proc.Id;
                    if (pid == _currentPid || pid <= 4 || proc.SessionId != _currentSessionId)
                        continue;

                    string name = proc.ProcessName;
                    if (ProtectedProcesses.Contains(name))
                        continue;

                    IntPtr handle = NativeMethods.OpenProcess(
                        NativeMethods.PROCESS_TERMINATE | NativeMethods.SYNCHRONIZE | NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION,
                        false,
                        pid);

                    if (handle == IntPtr.Zero)
                        continue;

                    string exePath = NativeMethods.TryGetExecutablePath(handle);
                    string aumid = NativeMethods.TryGetAppUserModelId(handle);

                    // L4: Derive authoritative process name from the held handle's image path (eliminates PID-reuse name drift)
                    string effectiveName = name;
                    if (!string.IsNullOrEmpty(exePath))
                    {
                        try
                        {
                            string fromPath = Path.GetFileNameWithoutExtension(exePath);
                            if (!string.IsNullOrWhiteSpace(fromPath))
                                effectiveName = fromPath;
                        }
                        catch { }
                    }

                    // Strict safety re-check right before closing (K2, K3, K4 & K5)
                    bool isIgnored = ignoredRules != null && ignoredRules.Any(r => MatchesRule(r, effectiveName, exePath, aumid));
                    if (IsProtected(effectiveName, exePath) ||
                        IsLaunchCritical(effectiveName, exePath) ||
                        isIgnored ||
                        !targetRules.Any(r => MatchesRule(r, effectiveName, exePath, aumid)))
                    {
                        NativeMethods.CloseHandle(handle);
                        continue;
                    }

                    if (ShouldSkipDocumentEditor(skipDocumentEditorsForSteam,
                        ConfigManager.DocumentEditorApps.Contains(effectiveName)))
                    {
                        string editorGroupKey = ComputeGroupKey(effectiveName, exePath);
                        if (skippedSteamEditorKeys.Add(editorGroupKey))
                        {
                            session.ClosedApps.Add(CreateSteamSkippedEditorRecord(effectiveName, exePath, aumid));
                        }
                        NativeMethods.CloseHandle(handle);
                        continue;
                    }

                    string groupKey = ComputeGroupKey(effectiveName, exePath);
                    RunningAppGroup snapGroup;
                    snapshotByKey.TryGetValue(groupKey, out snapGroup);

                    long fallbackMem = 0;
                    try { fallbackMem = proc.PrivateMemorySize64; } catch { }
                    long procMem = NativeMethods.TryGetPrivateWorkingSetBytes(handle, fallbackMem);

                    List<IntPtr> wins;
                    visibleWindowsBefore.TryGetValue(pid, out wins);
                    List<IntPtr> hiddenWins;
                    hiddenWindowsBefore.TryGetValue(pid, out hiddenWins);

                    PendingGroupClose pending;
                    if (!pendingGroups.TryGetValue(groupKey, out pending))
                    {
                        pending = new PendingGroupClose
                        {
                            GroupKey = groupKey,
                            ProcessName = effectiveName,
                            DisplayName = snapGroup != null ? snapGroup.DisplayName : ResolveDisplayName(effectiveName, exePath),
                            ExecutablePath = snapGroup != null && !string.IsNullOrEmpty(snapGroup.ExecutablePath) ? snapGroup.ExecutablePath : exePath,
                            AppUserModelId = snapGroup != null && !string.IsNullOrEmpty(snapGroup.AppUserModelId) ? snapGroup.AppUserModelId : aumid,
                            IsEditorApp = ConfigManager.DocumentEditorApps.Contains(effectiveName)
                        };
                        pendingGroups[groupKey] = pending;
                    }

                    TrackedProcess tp = new TrackedProcess
                    {
                        Pid = pid,
                        Handle = handle,
                        ProcessName = effectiveName,
                        ExecutablePath = exePath,
                        Arguments = processArguments.ContainsKey(pid) ? processArguments[pid] : null,
                        MemoryBytes = procMem,
                        HadVisibleWindow = wins != null && wins.Count > 0,
                        InitialWindows = wins,
                        HiddenWindows = hiddenWins
                    };
                    if (tp.HadVisibleWindow)
                        pending.HadAnyVisibleWindow = true;

                    pending.Processes.Add(tp);
                }
                catch { }
                finally
                {
                    proc.Dispose();
                }
            }

            // Distribute group CPU estimate proportionally across tracked processes
            foreach (PendingGroupClose pg in pendingGroups.Values)
            {
                RunningAppGroup snap;
                if (snapshotByKey.TryGetValue(pg.GroupKey, out snap) && pg.Processes.Count > 0)
                {
                    double perProcCpu = snap.CpuPercent / pg.Processes.Count;
                    foreach (TrackedProcess tp in pg.Processes)
                        tp.CpuPercent = perProcCpu;
                }
            }

            try
            {
                foreach (PendingGroupClose pg in pendingGroups.Values)
                {
                    pg.Record = CreatePlannedRecord(pg);
                    session.ClosedApps.Add(pg.Record);
                }
                if (pendingGroups.Count > 0 && saveProgress != null && !saveProgress(session))
                {
                    session.IsActive = false;
                    session.PlanSaveFailed = true;
                    session.ClosedApps.Clear();
                    return session;
                }

                // ProtectUnsavedWindows requires graceful WM_CLOSE first (no hidden config mismatch)
                bool doGraceful = gracefulCloseFirst || protectUnsavedWindows;

                // Step 2: Send WM_CLOSE in PARALLEL to windowed processes AND hidden tray windows (K1 & O1)
                bool sentAnyVisibleClose = false;
                bool sentAnyHiddenClose = false;
                bool hasAnyEditor = false;
                if (doGraceful)
                {
                    foreach (PendingGroupClose pg in pendingGroups.Values)
                    {
                        if (pg.IsEditorApp && pg.HadAnyVisibleWindow)
                            hasAnyEditor = true;

                        foreach (TrackedProcess tp in pg.Processes)
                        {
                            if (tp.InitialWindows != null)
                            {
                                foreach (IntPtr hwnd in tp.InitialWindows)
                                {
                                    if (NativeMethods.PostMessage(hwnd, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero))
                                        sentAnyVisibleClose = true;
                                }
                            }
                            else if (!pg.HadAnyVisibleWindow && tp.HiddenWindows != null)
                            {
                                foreach (IntPtr hwnd in tp.HiddenWindows)
                                {
                                    if (NativeMethods.PostMessage(hwnd, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero))
                                    {
                                        pg.SentHiddenClose = true;
                                        sentAnyHiddenClose = true;
                                    }
                                }
                            }
                        }
                    }

                    if (sentAnyVisibleClose)
                    {
                        // Stage A: Wait for visible windows to disappear or exit (up to 5s, or 7s if an editor is closing)
                        int windowWaitMs = hasAnyEditor ? 7000 : 5000;
                        DateTime winDeadline = DateTime.UtcNow.AddMilliseconds(windowWaitMs);
                        while (DateTime.UtcNow < winDeadline)
                        {
                            bool anyWindowStillOpen = false;
                            foreach (PendingGroupClose pg in pendingGroups.Values)
                            {
                                foreach (TrackedProcess tp in pg.Processes)
                                {
                                    if (!tp.HadVisibleWindow) continue;
                                    if (NativeMethods.WaitForSingleObject(tp.Handle, 0) == NativeMethods.WAIT_OBJECT_0)
                                        continue;
                                    if (NativeMethods.ProcessHasAnyVisibleWindow(tp.Pid))
                                    {
                                        anyWindowStillOpen = true;
                                        break;
                                    }
                                }
                                if (anyWindowStillOpen) break;
                            }
                            if (!anyWindowStillOpen) break;
                            Thread.Sleep(150);
                        }

                        // Stage B: Post-window graceful flush wait (up to 3.5s) so Chrome/Firefox/Outlook/Office
                        // finish flushing profile DBs / OST files to disk before any TerminateProcess is called!
                        // Breaks IMMEDIATELY as soon as all non-skipped processes have exited cleanly.
                        DateTime flushDeadline = DateTime.UtcNow.AddMilliseconds(3500);
                        while (DateTime.UtcNow < flushDeadline)
                        {
                            bool anyPendingFlush = false;
                            foreach (PendingGroupClose pg in pendingGroups.Values)
                            {
                                if (!pg.HadAnyVisibleWindow) continue;

                                // If this group still has a visible window (Save prompt), don't wait in Stage B for it
                                bool groupStillVisible = false;
                                foreach (TrackedProcess tp in pg.Processes)
                                {
                                    if (NativeMethods.WaitForSingleObject(tp.Handle, 0) != NativeMethods.WAIT_OBJECT_0 &&
                                        NativeMethods.ProcessHasAnyVisibleWindow(tp.Pid))
                                    {
                                        groupStillVisible = true;
                                        break;
                                    }
                                }
                                if (groupStillVisible) continue;

                                // Window is gone: check if any process in this group is still flushing/exiting
                                foreach (TrackedProcess tp in pg.Processes)
                                {
                                    if (NativeMethods.WaitForSingleObject(tp.Handle, 0) != NativeMethods.WAIT_OBJECT_0)
                                    {
                                        anyPendingFlush = true;
                                        break;
                                    }
                                }
                                if (anyPendingFlush) break;
                            }
                            if (!anyPendingFlush) break;
                            Thread.Sleep(150);
                        }
                    }

                    // P1-2: apps that hide themselves after WM_CLOSE may expose ownerless hidden
                    // top-level windows. Send one more graceful close before any forced termination.
                    Dictionary<int, List<IntPtr>> hiddenAfterClose = NativeMethods.GetHiddenOwnerlessWindowsByPid();
                    foreach (PendingGroupClose pg in pendingGroups.Values)
                    {
                        bool groupStillVisible = false;
                        foreach (TrackedProcess tp in pg.Processes)
                        {
                            bool hung;
                            if (NativeMethods.WaitForSingleObject(tp.Handle, 0) != NativeMethods.WAIT_OBJECT_0 &&
                                NativeMethods.ProcessHasAnyVisibleWindow(tp.Pid, out hung))
                            {
                                groupStillVisible = true;
                                break;
                            }
                        }
                        if (!ShouldPostHiddenRetry(pg.SentHiddenClose, groupStillVisible))
                            continue;

                        foreach (TrackedProcess tp in pg.Processes)
                        {
                            if (NativeMethods.WaitForSingleObject(tp.Handle, 0) == NativeMethods.WAIT_OBJECT_0)
                                continue;

                            List<IntPtr> hidden;
                            if (hiddenAfterClose.TryGetValue(tp.Pid, out hidden) && hidden != null)
                            {
                                foreach (IntPtr hwnd in hidden)
                                {
                                    if (NativeMethods.PostMessage(hwnd, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero))
                                    {
                                        pg.SentHiddenClose = true;
                                        sentAnyHiddenClose = true;
                                    }
                                }
                            }
                        }
                    }

                    // Stage C (O1): Short graceful exit wait (up to 2s) for windowless tray apps that received hidden WM_CLOSE
                    if (sentAnyHiddenClose)
                    {
                        DateTime hiddenDeadline = DateTime.UtcNow.AddMilliseconds(2000);
                        while (DateTime.UtcNow < hiddenDeadline)
                        {
                            bool anyHiddenPending = false;
                            foreach (PendingGroupClose pg in pendingGroups.Values)
                            {
                                if (!pg.SentHiddenClose) continue;
                                foreach (TrackedProcess tp in pg.Processes)
                                {
                                    if (NativeMethods.WaitForSingleObject(tp.Handle, 0) != NativeMethods.WAIT_OBJECT_0)
                                    {
                                        anyHiddenPending = true;
                                        break;
                                    }
                                }
                                if (anyHiddenPending) break;
                            }
                            if (!anyHiddenPending) break;
                            Thread.Sleep(120);
                        }
                    }
                }

                // Step 3: Evaluate each group — protect unsaved visible windows, terminate rest via held handles (K1, O1, O2)
                foreach (PendingGroupClose pg in pendingGroups.Values)
                {
                    ClosedAppRecord record = pg.Record;

                    // K6: also covers apps that started hidden and opened a prompt because of WM_CLOSE
                    bool windowIsHung;
                    if (protectUnsavedWindows && GroupHasVisibleWindow(pg, out windowIsHung))
                    {
                        MarkSkippedForOpenWindow(session, record, windowIsHung);
                        if (saveProgress != null)
                            saveProgress(session);
                        continue;
                    }

                    // Close main windowed processes first, then helper/renderer processes (cleaner shutdown for Chrome/Electron)
                    List<TrackedProcess> ordered = pg.Processes
                        .OrderByDescending(p => p.HadVisibleWindow)
                        .ToList();

                    int closedCount = 0;
                    int failedCount = 0;
                    long freedMem = 0;
                    double freedCpu = 0;
                    bool blockedByWindow = false;
                    bool blockingWindowHung = false;

                    foreach (TrackedProcess tp in ordered)
                    {
                        bool exited = NativeMethods.WaitForSingleObject(tp.Handle, 0) == NativeMethods.WAIT_OBJECT_0;
                        if (!exited)
                        {
                            // K6: a prompt may have opened since the group check
                            if (protectUnsavedWindows && GroupHasVisibleWindow(pg, out blockingWindowHung))
                            {
                                blockedByWindow = true;
                                break;
                            }
                            if (NativeMethods.TerminateProcess(tp.Handle, 1))
                            {
                                exited = NativeMethods.WaitForSingleObject(tp.Handle, 1500) == NativeMethods.WAIT_OBJECT_0;
                                if (exited)
                                    record.ForceTerminated = true;
                            }
                        }

                        if (exited)
                        {
                            closedCount++;
                            freedMem += tp.MemoryBytes;
                            freedCpu += tp.CpuPercent;
                        }
                        else
                        {
                            failedCount++;
                        }
                    }

                    if (blockedByWindow)
                    {
                        MarkSkippedForOpenWindow(session, record, blockingWindowHung);
                        if (saveProgress != null)
                            saveProgress(session);
                        continue;
                    }

                    record.Planned = false;
                    record.ProcessCount = closedCount;
                    record.FreedMemoryBytes = freedMem;
                    record.FreedCpuPercent = closedCount > 0 ? freedCpu : 0;

                    if (failedCount > 0)
                    {
                        record.ErrorMessage = Strings.Format("ErrProcsFailed", failedCount);
                        session.Warnings.Add(pg.DisplayName + ": " + record.ErrorMessage);
                    }

                    session.TotalFreedBytes += record.FreedMemoryBytes;
                    session.TotalFreedCpuPercent += record.FreedCpuPercent;
                    session.TotalProcessesClosed += closedCount;
                    if (saveProgress != null)
                        saveProgress(session);
                }
            }
            finally
            {
                foreach (PendingGroupClose pg in pendingGroups.Values)
                {
                    foreach (TrackedProcess tp in pg.Processes)
                        tp.Dispose();
                }
            }

            if (session.TotalFreedCpuPercent > 100.0)
                session.TotalFreedCpuPercent = 100.0;

            // Measure real OS available memory delta after short settle (O9)
            if (session.TotalProcessesClosed > 0)
            {
                Thread.Sleep(450);
                SystemMemoryInfo memAfter = NativeMethods.GetSystemMemoryInfo();
                if (memAfter.AvailableBytes > memBefore.AvailableBytes)
                {
                    session.SystemMemoryGainBytes = (long)(memAfter.AvailableBytes - memBefore.AvailableBytes);
                }
            }

            return session;
        }

        private static ClosedAppRecord CreatePlannedRecord(PendingGroupClose pg)
        {
            List<string> processArgumentList = pg.Processes.Select(p => p.Arguments).ToList();
            List<bool> visibleWindows = pg.Processes.Select(p => p.HadVisibleWindow).ToList();
            return new ClosedAppRecord
            {
                GroupKey = pg.GroupKey,
                ProcessName = pg.ProcessName,
                DisplayName = pg.DisplayName,
                ExecutablePath = pg.ExecutablePath,
                AppUserModelId = pg.AppUserModelId,
                WorkingDirectory = !string.IsNullOrEmpty(pg.ExecutablePath) ? Path.GetDirectoryName(pg.ExecutablePath) : null,
                Arguments = SelectPrimaryArguments(processArgumentList, visibleWindows),
                HadVisibleWindow = pg.HadAnyVisibleWindow,
                MultipleInstances = HasMultipleInstances(pg.ProcessName, processArgumentList),
                Planned = true
            };
        }

        public static bool HasMultipleInstances(string processName, IList<string> arguments)
        {
            return IsGenericProcessName(processName) && arguments.Count(a => !IsHelperProcessArguments(a)) > 1;
        }

        private static bool GroupHasVisibleWindow(PendingGroupClose pg, out bool hung)
        {
            hung = false;
            foreach (TrackedProcess tp in pg.Processes)
            {
                if (NativeMethods.WaitForSingleObject(tp.Handle, 0) != NativeMethods.WAIT_OBJECT_0 &&
                    NativeMethods.ProcessHasAnyVisibleWindow(tp.Pid, out hung))
                    return true;
            }
            return false;
        }

        private static void MarkSkippedForOpenWindow(GameModeSession session, ClosedAppRecord record, bool hung)
        {
            record.Planned = false;
            record.SkippedForSafety = true;
            record.ForceTerminated = false;
            record.ErrorMessage = Strings.Get(hung ? "ErrWindowHung" : "ErrWindowStillOpen");
            session.Warnings.Add(record.DisplayName + ": " + record.ErrorMessage);
        }

        /// <summary>How long a launch made through another program may take to show the real process.</summary>
        public int LaunchVerifyTimeoutMs = 10000;

        public RestoreResult RestoreApps(GameModeSession session)
        {
            RestoreResult result = new RestoreResult();
            if (session == null || session.ClosedApps == null)
                return result;

            // Launch everything first, then verify, so slow apps share one waiting period
            List<ClosedAppRecord> unverified = new List<ClosedAppRecord>();
            foreach (ClosedAppRecord rec in session.ClosedApps)
            {
                if (!rec.IsRestorable())
                    continue;

                bool needsVerification;
                int status = LaunchApp(rec, out needsVerification);
                if (status == 1 && needsVerification)
                    unverified.Add(rec);
                else if (status == 1)
                    result.RestoredCount++;
                else if (status == 2)
                    result.AlreadyRunningCount++;
                else
                    result.FailedApps.Add(rec.DisplayName ?? rec.ProcessName);
            }

            VerifyLaunches(unverified);
            foreach (ClosedAppRecord rec in unverified)
            {
                if (rec.Restored)
                    result.RestoredCount++;
                else
                    result.FailedApps.Add(rec.DisplayName ?? rec.ProcessName);
            }

            return result;
        }

        /// <summary>
        /// Restores a single app cleanly on an STA thread with support for MS Store (AUMID),
        /// Squirrel Electron apps (Update.exe), and Win32 apps (O3 & O5).
        /// Returns: 1 = launched, 2 = already running, 0 = failed.
        /// </summary>
        public int RestoreSingleApp(ClosedAppRecord rec)
        {
            bool needsVerification;
            int status = LaunchApp(rec, out needsVerification);
            if (status == 1 && needsVerification)
            {
                VerifyLaunches(new List<ClosedAppRecord> { rec });
                return rec.Restored ? 1 : 0;
            }
            return status;
        }

        /// <summary>
        /// Starting explorer.exe or Update.exe proves nothing about the app itself, so look for its process (O3).
        /// </summary>
        private void VerifyLaunches(List<ClosedAppRecord> records)
        {
            Stopwatch waited = Stopwatch.StartNew();
            List<ClosedAppRecord> waiting = new List<ClosedAppRecord>(records);
            while (waiting.Count > 0)
            {
                foreach (ClosedAppRecord rec in waiting)
                {
                    if (IsTargetRunning(rec, false))
                    {
                        rec.Restored = true;
                        rec.ErrorMessage = null;
                    }
                }
                waiting.RemoveAll(r => r.Restored);
                if (waiting.Count == 0 || waited.ElapsedMilliseconds >= LaunchVerifyTimeoutMs)
                    break;
                Thread.Sleep(250);
            }
            foreach (ClosedAppRecord rec in waiting)
                rec.ErrorMessage = Strings.Get("ErrLaunchNotVerified");
        }

        private static readonly HashSet<string> BrowserProcesses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "chrome", "msedge", "brave", "vivaldi", "opera", "firefox"
        };

        /// <summary>
        /// Browsers restart background processes on their own; those do not bring the closed window back.
        /// </summary>
        public static bool NeedsVisibleWindowToCountAsRunning(ClosedAppRecord rec)
        {
            return rec.HadVisibleWindow && rec.ProcessName != null && BrowserProcesses.Contains(rec.ProcessName);
        }

        private bool IsTargetRunning(ClosedAppRecord rec, bool requireVisibleWindow)
        {
            // Check if already running in current session (matching path when available)
            try
            {
                Process[] existing = Process.GetProcessesByName(rec.ProcessName);
                bool running = false;
                foreach (Process p in existing)
                {
                    try
                    {
                        if (p.SessionId == _currentSessionId && !p.HasExited &&
                            (!requireVisibleWindow || NativeMethods.ProcessHasAnyVisibleWindow(p.Id)))
                        {
                            if (!string.IsNullOrEmpty(rec.ExecutablePath))
                            {
                                string pPath = NativeMethods.TryGetExecutablePath(p.Id);
                                if (string.IsNullOrEmpty(pPath))
                                {
                                    running = true;
                                }
                                else
                                {
                                    string normRunning = IsGenericProcessName(rec.ProcessName) ? NormalizeExactPath(pPath) : NormalizeRulePath(pPath);
                                    string normTarget = IsGenericProcessName(rec.ProcessName) ? NormalizeExactPath(rec.ExecutablePath) : NormalizeRulePath(rec.ExecutablePath);
                                    if (string.Equals(normRunning, normTarget, StringComparison.OrdinalIgnoreCase))
                                        running = true;
                                }
                            }
                            else
                            {
                                running = true;
                            }
                        }
                    }
                    catch { }
                    finally { p.Dispose(); }
                }
                return running;
            }
            catch { }
            return false;
        }

        private int LaunchApp(ClosedAppRecord rec, out bool needsVerification)
        {
            needsVerification = false;
            if (rec == null)
                return 0;

            if (IsTargetRunning(rec, NeedsVisibleWindowToCountAsRunning(rec)))
            {
                rec.Restored = true;
                return 2;
            }

            bool isElevated = NativeMethods.IsRunningAsAdministrator();

            // Path 1: Microsoft Store / MSIX app via AUMID (O3)
            if (!string.IsNullOrWhiteSpace(rec.AppUserModelId))
            {
                // Sanitize AUMID (must only contain safe identifier chars)
                if (Regex.IsMatch(rec.AppUserModelId, @"^[A-Za-z0-9\._!\-]+$"))
                {
                    bool ok = LaunchOnStaThread(new ProcessStartInfo
                    {
                        FileName = ExplorerPath,
                        Arguments = "shell:AppsFolder\\" + rec.AppUserModelId,
                        UseShellExecute = true
                    });
                    if (ok)
                    {
                        needsVerification = true;
                        return 1;
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(rec.ExecutablePath))
                return 0;

            // Security validation (O5): never launch UNC paths; if elevated, only allow Program Files
            if (!IsSafeRestorePath(rec.ExecutablePath, isElevated))
            {
                rec.ErrorMessage = isElevated
                    ? Strings.Get("ErrElevatedRestoreBlocked")
                    : Strings.Get("ErrUnsafePath");
                return 0;
            }

            // Path 2: Squirrel Electron app (e.g. Discord\app-1.0.9xxx\Discord.exe -> ..\Update.exe --processStart Discord.exe) (O3)
            // Not when elevated: Update.exe would start the app with administrator rights
            ProcessStartInfo squirrelPsi = isElevated ? null : TryBuildSquirrelStartInfo(rec.ExecutablePath);
            if (squirrelPsi != null)
            {
                if (LaunchOnStaThread(squirrelPsi))
                {
                    needsVerification = true;
                    return 1;
                }
            }

            // Path 3: Direct Win32 executable launch
            if (!File.Exists(rec.ExecutablePath))
            {
                rec.ErrorMessage = Strings.Get("ErrExeNotFound");
                return 0;
            }

            if (isElevated)
            {
                // The shell starts it as the normal user. Explorer takes no app arguments, and elevated
                // restores never pass them anyway (O5).
                if (LaunchOnStaThread(new ProcessStartInfo
                {
                    FileName = ExplorerPath,
                    Arguments = "\"" + rec.ExecutablePath + "\"",
                    UseShellExecute = true
                }))
                {
                    needsVerification = true;
                    return 1;
                }
                rec.ErrorMessage = Strings.Get("ErrRelaunchFailed");
                return 0;
            }

            ProcessStartInfo psi = new ProcessStartInfo
            {
                FileName = rec.ExecutablePath,
                UseShellExecute = true
            };
            string restoreArguments = BuildBrowserRestoreArguments(rec.ProcessName, rec.ExecutablePath, rec.Arguments);
            if (!string.IsNullOrEmpty(restoreArguments))
                psi.Arguments = restoreArguments;
            if (!string.IsNullOrEmpty(rec.WorkingDirectory) && Directory.Exists(rec.WorkingDirectory))
            {
                psi.WorkingDirectory = rec.WorkingDirectory;
            }

            if (LaunchOnStaThread(psi))
            {
                rec.Restored = true;
                return 1;
            }

            rec.ErrorMessage = Strings.Get("ErrRelaunchFailed");
            return 0;
        }

        private string ExplorerPath
        {
            get { return _windowsDir + "explorer.exe"; }
        }

        private bool IsSafeRestorePath(string exePath, bool isElevated)
        {
            try
            {
                if (exePath.StartsWith("\\\\", StringComparison.Ordinal))
                    return false;
                if (!Path.IsPathRooted(exePath))
                    return false;
                if (!exePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    return false;

                if (isElevated)
                {
                    // Prevent UAC privilege escalation via user-writable session.json paths (O5)
                    string full = Path.GetFullPath(exePath);
                    bool inTrustedRoot =
                        full.StartsWith(_programFilesDir, StringComparison.OrdinalIgnoreCase) ||
                        full.StartsWith(_programFilesX86Dir, StringComparison.OrdinalIgnoreCase);
                    if (!inTrustedRoot)
                        return false;
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static ProcessStartInfo TryBuildSquirrelStartInfo(string exePath)
        {
            try
            {
                string dir = Path.GetDirectoryName(exePath);
                if (string.IsNullOrEmpty(dir)) return null;
                string leaf = Path.GetFileName(dir);
                if (string.IsNullOrEmpty(leaf) || !SquirrelVersionRegex.IsMatch(leaf))
                    return null;

                string parentDir = Path.GetDirectoryName(dir);
                if (string.IsNullOrEmpty(parentDir)) return null;

                string updateExe = Path.Combine(parentDir, "Update.exe");
                if (!File.Exists(updateExe)) return null;

                string exeName = Path.GetFileName(exePath);
                return new ProcessStartInfo
                {
                    FileName = updateExe,
                    Arguments = "--processStart \"" + exeName + "\"",
                    WorkingDirectory = parentDir,
                    UseShellExecute = true
                };
            }
            catch
            {
                return null;
            }
        }

        private static bool LaunchOnStaThread(ProcessStartInfo psi)
        {
            if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
            {
                try
                {
                    using (Process p = Process.Start(psi)) { }
                    return true;
                }
                catch
                {
                    return false;
                }
            }

            bool ok = false;
            Thread t = new Thread(delegate()
            {
                try
                {
                    using (Process p = Process.Start(psi)) { }
                    ok = true;
                }
                catch
                {
                    ok = false;
                }
            });
            t.SetApartmentState(ApartmentState.STA);
            t.IsBackground = true;
            t.Start();
            t.Join(12000);
            return ok;
        }

        private string ResolveDisplayName(string processName, string exePath)
        {
            string cacheKey = !string.IsNullOrEmpty(exePath) ? exePath : processName;
            lock (_syncLock)
            {
                string cached;
                if (_displayNameCache.TryGetValue(cacheKey, out cached))
                    return cached;
            }

            string display = null;
            if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
            {
                try
                {
                    FileVersionInfo fvi = FileVersionInfo.GetVersionInfo(exePath);
                    if (!string.IsNullOrWhiteSpace(fvi.FileDescription))
                        display = fvi.FileDescription.Trim();
                    else if (!string.IsNullOrWhiteSpace(fvi.ProductName))
                        display = fvi.ProductName.Trim();
                }
                catch { }
            }

            if (string.IsNullOrWhiteSpace(display) ||
                display.Equals("Electron", StringComparison.OrdinalIgnoreCase) ||
                display.Equals("Update", StringComparison.OrdinalIgnoreCase))
            {
                display = MakeFriendlyName(processName);
            }

            lock (_syncLock)
            {
                _displayNameCache[cacheKey] = display;
            }
            return display;
        }

        public static string MakeFriendlyName(string processName)
        {
            if (string.IsNullOrEmpty(processName)) return "App";
            if (processName.Length == 1) return processName.ToUpperInvariant();
            return char.ToUpperInvariant(processName[0]) + processName.Substring(1);
        }
    }
}
