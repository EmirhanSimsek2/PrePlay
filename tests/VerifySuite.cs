using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using PrePlay;

class Verifier
{
    static int _passed = 0;

    static void Assert(bool cond, string msg)
    {
        if (!cond) throw new Exception("ASSERT FAILED: " + msg);
        _passed++;
        Console.WriteLine("[PASS] " + msg);
    }

    static bool WaitForVisibleWindow(int pid, int timeoutMs)
    {
        DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (NativeMethods.ProcessHasAnyVisibleWindow(pid)) return true;
            Thread.Sleep(50);
        }
        return NativeMethods.ProcessHasAnyVisibleWindow(pid);
    }

    static bool WaitForHiddenWindow(int pid, int timeoutMs)
    {
        DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            Dictionary<int, List<IntPtr>> hidden = NativeMethods.GetHiddenOwnerlessWindowsByPid();
            if (hidden.ContainsKey(pid) && hidden[pid].Count > 0) return true;
            Thread.Sleep(50);
        }
        return false;
    }

    [STAThread]
    static int Main(string[] args)
    {
        string dummyExe = args[0];
        string pathExeA = args[1];
        string pathExeB = args[2];
        string unsavedExe = args[3];
        string flushExe = args[4];
        string flushMarker = args[5];
        string trayExe = args[6];
        string trayMarker = args[7];
        string eaExe = args[8];
        string steamGameExe = args[9];
        string promptExe = args[10];
        string squirrelExe = args[11];
        string tempData = Path.Combine(Path.GetTempPath(), "OyunOncesiData_" + Guid.NewGuid().ToString("N"));

        List<Process> spawned = new List<Process>();

        try
        {
            ConfigManager cfgMgr = new ConfigManager(tempData);
            ProcessManager pm = new ProcessManager();

            // 1. Atomic config persistence + .bak recovery + default English language (O4)
            AppConfig cfg = cfgMgr.LoadConfig();
            Assert(cfg.RestoreOnExit && cfg.ProtectUnsavedWindows, "Defaults: RestoreOnExit & ProtectUnsavedWindows enabled");
            Assert(cfg.Language == "en", "Default UI language is English ('en')");
            Assert(pm.IsProtected("PrePlay"), "PrePlay self-protection active");
            cfg.RestoreOnExit = false;
            cfg.SavedRules.Add(new SavedAppRule { RuleKey = "test|c:\\app\\test.exe", ProcessName = "test", ExecutablePath = @"C:\app\test.exe", DisplayName = "Test" });
            Assert(cfgMgr.SaveConfig(cfg), "Atomic SaveConfig #1 succeeded");
            cfg.ProtectUnsavedWindows = false;
            Assert(cfgMgr.SaveConfig(cfg), "Atomic SaveConfig #2 created .bak");

            string cfgPath = Path.Combine(tempData, "config.json");
            string logPath = cfgMgr.LogFilePath;
            File.WriteAllText(logPath, new string('X', 1024 * 1024));
            cfgMgr.LogMessage("P2-4 rotation test");
            Assert(File.Exists(logPath + ".1"), "P2-4: Error log rotates when it reaches 1 MB");
            Assert(File.Exists(cfgPath + ".bak"), "Backup file config.json.bak exists");
            File.WriteAllText(cfgPath, "{ CORRUPTED JSON !!!");
            AppConfig recovered = cfgMgr.LoadConfig();
            Assert(recovered.RestoreOnExit == false && recovered.SavedRules.Count == 1, "Corrupt config.json recovered automatically from .bak");
            string originalBak = File.ReadAllText(cfgPath + ".bak");
            Assert(cfgMgr.SaveConfig(recovered), "P2-1: Save after backup recovery succeeded");
            Assert(File.ReadAllText(cfgPath + ".bak") == originalBak, "P2-1: Saving recovered config preserved the good .bak");
            Assert(Directory.GetFiles(tempData, "config.json.corrupt-*").Length > 0, "P2-1: Corrupt config.json archived instead of replacing backup");

            // 2. System, Anti-Cheat, Peripheral, GPU, VPN, Store User-App Protection (K2 & K3)
            Assert(pm.IsProtected("vgtray", @"C:\Program Files\Riot Vanguard\vgtray.exe"), "Vanguard vgtray protected");
            Assert(pm.IsProtected("RiotClientServices", @"C:\Riot Games\Riot Client\RiotClientServices.exe"), "RiotClientServices protected");
            Assert(pm.IsProtected("lghub_agent", @"C:\Program Files\LGHUB\lghub_agent.exe"), "Logitech G HUB protected");
            Assert(pm.IsProtected("SteelSeriesSonar", @"C:\Program Files\SteelSeries\GG\apps\sonar\SteelSeriesSonar.exe"), "SteelSeries Sonar protected");
            Assert(pm.IsProtected("NVIDIA Overlay", @"C:\Program Files\NVIDIA Corporation\NVIDIA App\CEF\NVIDIA Overlay.exe"), "NVIDIA Overlay protected");
            Assert(pm.IsProtected("wireguard", @"C:\Program Files\WireGuard\wireguard.exe"), "WireGuard VPN protected");
            Assert(pm.IsProtected("anything", @"C:\Windows\System32\anything.exe"), "C:\\Windows\\System32 binary always protected");
            Assert(pm.IsProtected("SomeTool", @"C:\Program Files\WindowsApps\Microsoft.GamingServices_1.0\SomeTool.exe"), "Microsoft.GamingServices protected");
            Assert(pm.IsProtected("SecHealthUI", @"C:\Program Files\WindowsApps\Microsoft.SecHealthUI_1000.0\SecHealthUI.exe"), "Microsoft.SecHealthUI protected");
            Assert(pm.IsProtected("GameInputRedistService", @"C:\Program Files\Microsoft GameInput\x64\GameInputRedistService.exe"), "GameInput gamepad service protected");
            Assert(pm.IsProtected("XboxService", @"C:\Program Files\XboxService\XboxService.exe"), "XboxService protected");
            Assert(pm.IsProtected("OverlayHelper", @"C:\Program Files\WindowsApps\AD2F1837.OMENCommandCenter_1101.0_x64__v10z8vjag6ke6\OmenCap\OverlayHelper.exe"), "HP OMEN Gaming Hub protected");
            Assert(pm.IsProtected("OverlayHelper", @"C:\Program Files\HP\HP OMEN Gaming Hub\OverlayHelper.exe"), "HP OMEN OverlayHelper protected on alternate path");
            Assert(pm.IsProtected("HPMediaNetwork", @"C:\Program Files\HP\Media\HPMediaNetwork.exe"), "HP System Notifications (HPMediaNetwork) protected");
            Assert(pm.IsProtected("MicrosoftStartFeedProvider", @"C:\Program Files\WindowsApps\Microsoft.StartExperiencesApp_1.0\MicrosoftStartFeedProvider.exe"), "MicrosoftStartFeedProvider protected");
            Assert(pm.IsProtected("crashpad_handler", @"C:\Users\u\AppData\Roaming\Spotify\crashpad_handler.exe"), "crashpad_handler filtered/protected");
            Assert(pm.IsProtected("SpotifyCrashHandler", @"C:\Users\u\AppData\Roaming\Spotify\SpotifyCrashHandler.exe"), "CrashHandler suffix filtered/protected");
            Assert(ProcessManager.IsSteamCoreProcess("steam") && ProcessManager.IsSteamCoreProcess("steamwebhelper") && !ProcessManager.IsSteamCoreProcess("chrome"), "Steam core process detection accurate");
            Assert(pm.IsProtected("OmenCommandCenterBackground", @"C:\Program Files\HP\OMEN\OmenCommandCenterBackground.exe"), "HP OMEN background service protected");
            Assert(pm.IsProtected("CrossDeviceService", @"C:\Program Files\WindowsApps\MicrosoftWindows.CrossDevice_1.0_x64__cw5n1h2txyewy\CrossDeviceService.exe"), "MicrosoftWindows.* Store system package protected");
            Assert(pm.IsProtected("TabTip", @"C:\Program Files\Common Files\microsoft shared\ink\TabTip.exe"), "TabTip touch keyboard protected");
            Assert(pm.IsProtected("uihost", @"C:\Program Files\McAfee\WebAdvisor\uihost.exe"), "McAfee antivirus protected");
            Assert(pm.IsProtected("egui", @"C:\Program Files\ESET\ESET Security\egui.exe"), "ESET in Program Files protected (L5)");
            Assert(!pm.IsProtected("MyApp", @"C:\Users\Eset\Tools\MyApp.exe"), "L5: Username 'Eset' under C:\\Users is NOT falsely protected");
            Assert(ProcessManager.IsLaunchCritical("steam", @"C:\Program Files (x86)\Steam\steam.exe"), "K4: Steam marked launch-critical");
            Assert(ProcessManager.IsLaunchCritical("EADesktop", @"C:\Program Files\Electronic Arts\EA Desktop\EADesktop.exe"), "K4: EADesktop marked launch-critical");
            Assert(ProcessManager.IsLaunchCritical("eldenring", @"D:\SteamLibrary\steamapps\common\ELDEN RING\Game\eldenring.exe"), "K4: steamapps game marked launch-critical");
            Assert(ProcessManager.IsLaunchCritical("epiclauncher", @"C:\Epic Games\Fortnite\Fortnite.exe"), "P2-6: Epic Games library marked launch-critical");
            Assert(ProcessManager.IsLaunchCritical("riotgame", @"D:\Riot Games\League of Legends\League.exe"), "P2-6: Riot Games library marked launch-critical");
            Assert(pm.IsProtected("EAAntiCheat.GameServiceLauncher", @"C:\Program Files\EA\EA AntiCheat\EAAntiCheat.GameServiceLauncher.exe"), "P2-6: EA AntiCheat protected");
            Assert(pm.IsProtected("EAAntiCheat.GameServiceLauncher", null), "B-8: EA AntiCheat real process name protected independently of path");
            Assert(ProcessManager.IsLaunchCritical("Launcher", @"C:\Program Files\Rockstar Games\Launcher\Launcher.exe") &&
                   ProcessManager.IsLaunchCritical("UplayWebCore", @"C:\Program Files (x86)\Ubisoft\Ubisoft Game Launcher\UplayWebCore.exe") &&
                   ProcessManager.IsLaunchCritical("GalaxyClient Helper", @"C:\Program Files (x86)\GOG Galaxy\GalaxyClient Helper.exe") &&
                   ProcessManager.IsLaunchCritical("GalaxyCommunication", @"C:\ProgramData\GOG.com\Galaxy\redists\GalaxyCommunication.exe"),
                "OR8: Rockstar, Ubisoft and GOG helper processes are launch-critical by folder");
            Assert(pm.IsProtected("NordVPN", @"C:\Program Files\NordVPN\NordVPN.exe") &&
                   pm.IsProtected("ProtonVPN.Client", @"C:\Program Files\Proton\VPN\v4.0.0\ProtonVPN.Client.exe") &&
                   pm.IsProtected("Mullvad VPN", @"C:\Program Files\Mullvad VPN\Mullvad VPN.exe") &&
                   pm.IsProtected("NortonUI", @"C:\Program Files\Norton\Suite\NortonUI.exe") &&
                   pm.IsProtected("Sophos UI", @"C:\Program Files\Sophos\Sophos UI\Sophos UI.exe"),
                "OR8: NordVPN, Proton VPN, Mullvad, Norton and Sophos are protected");
            Assert(!pm.IsProtected("Notepad", @"C:\Program Files\WindowsApps\Microsoft.WindowsNotepad_11.2405.13.0_x64__8wekyb3d8bbwe\Notepad\Notepad.exe"), "Store Notepad allowed as user app");
            Assert(!pm.IsProtected("CalculatorApp", @"C:\Program Files\WindowsApps\Microsoft.WindowsCalculator_11.2405.2.0_x64__8wekyb3d8bbwe\CalculatorApp.exe"), "Store Calculator allowed as user app");

            Assert(!ConfigManager.SuggestedHeavyApps.Contains("winword"), "Word excluded from 1-click suggestions");
            Assert(!ConfigManager.SuggestedHeavyApps.Contains("devenv"), "Visual Studio excluded from 1-click suggestions");
            Assert(!ConfigManager.SuggestedHeavyApps.Contains("discord"), "Discord excluded from 1-click suggestions");
            Assert(!ConfigManager.SuggestedHeavyApps.Contains("eadesktop"), "EA Desktop excluded from suggestions");
            Assert(!ConfigManager.SuggestedHeavyApps.Contains("com.docker.backend"), "Docker backend excluded from suggestions");
            Assert(!ConfigManager.SuggestedHeavyApps.Contains("googledrivefs"), "O1: Google Drive FS excluded from auto-suggestions");
            Assert(!ConfigManager.SuggestedHeavyApps.Contains("qbittorrent"), "O1: qBittorrent excluded from auto-suggestions");
            foreach (string cloud in new[] { "onedrive", "dropbox", "megasync", "nextcloud", "iclouddrive", "protondrive", "yandexdisk" })
            {
                Assert(!ConfigManager.SuggestedHeavyApps.Contains(cloud), "P1-2: Cloud sync " + cloud + " excluded from auto-suggestions");
            }
            Assert(ConfigManager.SuggestedHeavyApps.Contains("chrome") && ConfigManager.SuggestedHeavyApps.Contains("spotify") &&
                   ConfigManager.SuggestedHeavyApps.Contains("spotifylauncher") && ConfigManager.SuggestedHeavyApps.Contains("ccxprocess"), "Expanded safe heavy apps kept in suggestions");
            Assert(ConfigManager.DocumentEditorApps.Contains("code") && ConfigManager.DocumentEditorApps.Contains("antigravity"), "Editor apps recognized for Select All safety");
            Assert(ProcessManager.ShouldSkipDocumentEditor(true, true), "P1-1: Automatic Steam mode skips document editors");
            Assert(!ProcessManager.ShouldSkipDocumentEditor(false, true), "P1-1: Manual Game Mode still allows document editor handling");
            ClosedAppRecord skippedEditor = ProcessManager.CreateSteamSkippedEditorRecord("code", @"C:\Apps\Microsoft VS Code\Code.exe", null);
            Assert(skippedEditor.SkippedForSafety && skippedEditor.ProcessCount == 0 && !string.IsNullOrEmpty(skippedEditor.ErrorMessage),
                "B-3: Steam-skipped editor becomes a protected summary record");
            Assert(skippedEditor.DisplayName == "Code",
                "B-3: Steam-skipped editor displays a friendly process name");
            Assert(skippedEditor.CloseNotAttempted, "OR7: Steam-skipped editor is marked so a graceful close is offered first");
            Assert(ProcessManager.ExtractProcessArguments("\"C:\\Program Files\\App\\app.exe\" --minimized --profile test") == "--minimized --profile test",
                "P1-4: Quoted executable command line extracts only original arguments");
            Assert(ProcessManager.ExtractProcessArguments(@"C:\Apps\app.exe --hidden") == "--hidden",
                "P1-4: Unquoted executable command line extracts only original arguments");
            string[] threeProcessArguments = new string[] { "--type=renderer --disable-gpu", "--profile Default", "--type=gpu-process" };
            bool[] threeProcessVisible = new bool[] { false, true, false };
            Assert(ProcessManager.SelectPrimaryArguments(threeProcessArguments, threeProcessVisible) == "--profile Default",
                "P1-4: Main visible process argument wins over Chromium helper arguments");
            Assert(ProcessManager.SanitizeRestoredArguments("--profile Default --token=secret") == "--profile Default",
                "B-9: Sensitive token arguments are removed before session persistence");
            Assert(ProcessManager.SanitizeRestoredArguments("--profile Default --token secret --password hunter2") == "--profile Default",
                "B-9: Sensitive token arguments in separate-value form are removed");
            Assert(ProcessManager.SanitizeRestoredArguments("--password \"a b c\" --minimized") == "--minimized",
                "OR6: A quoted secret with spaces is removed completely");
            Assert(ProcessManager.SanitizeRestoredArguments("--auth-token X --minimized") == "--minimized" &&
                   ProcessManager.SanitizeRestoredArguments("/password:X /tray") == "/tray" &&
                   ProcessManager.SanitizeRestoredArguments("--db_password=X --tray") == "--tray",
                "OR6: --auth-token, colon and prefixed key forms are removed");
            Assert(ProcessManager.SanitizeRestoredArguments("--password \"a\\\"b c\" --tray") == "--tray",
                "OR6: An escaped quote does not end the secret early");
            Assert(ProcessManager.SanitizeRestoredArguments("--tray --password \"a b") == null &&
                   ProcessManager.SanitizeRestoredArguments("--tray --password= abc") == null,
                "OR6: Ambiguous argument lists are dropped completely");
            Assert(ProcessManager.SanitizeRestoredArguments("--profile-directory=\"Profile 1\" \"C:\\My Docs\\a.txt\"") ==
                   "--profile-directory=\"Profile 1\" \"C:\\My Docs\\a.txt\"",
                "OR6: Harmless quoted arguments keep their original text");
            Assert(ProcessManager.ExtractProcessArguments(@"C:\Program Files\App\App.exe --hidden") == "--hidden",
                "B-9: Executable paths containing spaces are split correctly");
            string chromePath = @"C:\Program Files\Google\Chrome\Application\chrome.exe";
            Assert(ProcessManager.BuildBrowserRestoreArguments("chrome", chromePath, null) == "--restore-last-session",
                "Restore args: Chrome receives last-session flag without saved args");
            Assert(ProcessManager.BuildBrowserRestoreArguments("chrome", chromePath, "--profile-directory=\"Profile 1\"") ==
                   "--profile-directory=\"Profile 1\" --restore-last-session",
                "Restore args: Chrome profile argument is preserved before last-session flag");
            string edgePath = @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe";
            Assert(ProcessManager.BuildBrowserRestoreArguments("msedge", edgePath, "--app=https://example.com") ==
                   "--app=https://example.com",
                "Restore args: Edge app mode does not receive last-session flag");
            Assert(ProcessManager.BuildBrowserRestoreArguments("chrome", chromePath, "https://example.com") ==
                   "https://example.com",
                "Restore args: URL launch does not receive last-session flag");
            Assert(ProcessManager.BuildBrowserRestoreArguments("chrome", chromePath, "--restore-last-session") ==
                   "--restore-last-session",
                "Restore args: existing last-session flag is not duplicated");
            Assert(ProcessManager.BuildBrowserRestoreArguments("Discord", @"C:\Users\u\AppData\Local\Discord\app-1.0.9000\Discord.exe", "--profile-directory=Default") ==
                   "--profile-directory=Default",
                "Restore args: Discord/Electron does not receive Chromium last-session flag");
            Assert(ProcessManager.BuildBrowserRestoreArguments("chrome", @"C:\Apps\chrome.exe", "--profile-directory=Default") ==
                   "--profile-directory=Default",
                "Restore args: chrome process name with non-Chrome path does not receive last-session flag");

            // 3. Path-aware rules: Generic runtimes, Squirrel, Store WindowsApps & JetBrains version folders
            SavedAppRule genericNoPath = new SavedAppRule { ProcessName = "javaw", ExecutablePath = null };
            Assert(!ProcessManager.MatchesRule(genericNoPath, "javaw", @"C:\Games\Minecraft\javaw.exe"), "Name-only rule rejected for generic 'javaw'");

            SavedAppRule javaToolRule = new SavedAppRule { ProcessName = "javaw", ExecutablePath = @"C:\Tools\MyTool\javaw.exe" };
            Assert(!ProcessManager.MatchesRule(javaToolRule, "javaw", @"C:\Games\Minecraft\javaw.exe"), "Path mismatch protects Minecraft javaw");
            Assert(ProcessManager.MatchesRule(javaToolRule, "javaw", @"C:\Tools\MyTool\javaw.exe"), "Exact path matches Tool javaw");

            // Versioned runtime isolation (nvm, pyenv, multi-JDK must NEVER cross-match or merge groups)
            SavedAppRule nvm18 = new SavedAppRule { ProcessName = "node", ExecutablePath = @"C:\nvm\v18.20.0\node.exe" };
            Assert(!ProcessManager.MatchesRule(nvm18, "node", @"C:\nvm\v20.11.1\node.exe"), "nvm node v18 rule does NOT match node v20");
            Assert(ProcessManager.ComputeGroupKey("node", @"C:\nvm\v18.20.0\node.exe") != ProcessManager.ComputeGroupKey("node", @"C:\nvm\v20.11.1\node.exe"),
                "nvm node v18 and v20 stay in separate UI groups");

            SavedAppRule py311 = new SavedAppRule { ProcessName = "python", ExecutablePath = @"C:\pyenv\3.11.9\python.exe" };
            Assert(!ProcessManager.MatchesRule(py311, "python", @"C:\pyenv\3.12.4\python.exe"), "pyenv python 3.11 rule does NOT match python 3.12");

            SavedAppRule jdk17 = new SavedAppRule { ProcessName = "javaw", ExecutablePath = @"C:\Java\17.0.8\bin\javaw.exe" };
            Assert(!ProcessManager.MatchesRule(jdk17, "javaw", @"C:\Java\21.0.2\bin\javaw.exe"), "Java 17 rule does NOT match Java 21");

            SavedAppRule squirrelOld = new SavedAppRule { ProcessName = "Discord", ExecutablePath = @"C:\Users\u\AppData\Local\Discord\app-1.0.9100\Discord.exe" };
            Assert(ProcessManager.MatchesRule(squirrelOld, "Discord", @"C:\Users\u\AppData\Local\Discord\app-1.0.9250\Discord.exe"), "Squirrel version update still matches rule");

            SavedAppRule teamsOld = new SavedAppRule
            {
                ProcessName = "ms-teams",
                ExecutablePath = @"C:\Program Files\WindowsApps\MSTeams_24295.605.3225.8804_x64__8wekyb3d8bbwe\ms-teams.exe",
                AppUserModelId = "MSTeams_8wekyb3d8bbwe!MSTeams"
            };
            Assert(ProcessManager.MatchesRule(teamsOld, "ms-teams", @"C:\Program Files\WindowsApps\MSTeams_25100.100.4000.9999_x64__8wekyb3d8bbwe\ms-teams.exe", "MSTeams_8wekyb3d8bbwe!MSTeams"),
                "WindowsApps Store update matches via normalized package family + AUMID");

            SavedAppRule pycharmOld = new SavedAppRule { ProcessName = "pycharm64", ExecutablePath = @"C:\Users\u\AppData\Local\Programs\PyCharm\2025.1.2\bin\pycharm64.exe" };
            Assert(ProcessManager.MatchesRule(pycharmOld, "pycharm64", @"C:\Users\u\AppData\Local\Programs\PyCharm\2025.2.0\bin\pycharm64.exe"),
                "Numeric versioned folder update (JetBrains) still matches rule");

            // 4. LIVE: Two same-name processes in different directories (K2)
            Process pA = Process.Start(pathExeA); spawned.Add(pA);
            Process pB = Process.Start(pathExeB); spawned.Add(pB);
            Thread.Sleep(500);

            SavedAppRule ruleOnlyA = new SavedAppRule
            {
                RuleKey = ProcessManager.ComputeGroupKey("OyunOncesiPathTest", pathExeA),
                ProcessName = "OyunOncesiPathTest",
                ExecutablePath = pathExeA,
                DisplayName = "PathTestA"
            };
            int progressSaves = 0;
            GameModeSession pathSession = pm.ActivateGameMode(new[] { ruleOnlyA }, null, true, true, false,
                delegate(GameModeSession progressSession) { progressSaves++; });
            Assert(pathSession.TotalProcessesClosed == 1 && pA.HasExited && !pB.HasExited, "LIVE K2: Only DirA closed; DirB same-name process untouched");
            Assert(progressSaves >= 2, "P2-2: Activation persisted an initial plan and final process progress");
            pB.Kill(); pB.WaitForExit(1000);

            // 5. LIVE: Post-window graceful flush wait (Chrome/Firefox/Outlook disk write protection)
            if (File.Exists(flushMarker)) File.Delete(flushMarker);
            Process pFlush = Process.Start(flushExe, "\"" + flushMarker + "\""); spawned.Add(pFlush);
            Assert(WaitForVisibleWindow(pFlush.Id, 5000), "LIVE Flush: Test window is visible");

            SavedAppRule flushRule = new SavedAppRule
            {
                RuleKey = ProcessManager.ComputeGroupKey("OyunOncesiFlushApp", flushExe),
                ProcessName = "OyunOncesiFlushApp",
                ExecutablePath = flushExe,
                DisplayName = "Flush App"
            };
            GameModeSession flushSession = pm.ActivateGameMode(new[] { flushRule }, true, true);
            Assert(pFlush.HasExited && pFlush.ExitCode == 0, "LIVE Flush: Process exited gracefully with ExitCode=0 (not terminated early)");
            Assert(File.Exists(flushMarker) && File.ReadAllText(flushMarker) == "FLUSHED_OK", "LIVE Flush: Post-window disk flush completed intact!");
            Assert(flushSession.TotalProcessesClosed == 1, "LIVE Flush: Session counted 1 cleanly closed process");
            Assert(flushSession.ClosedApps.Count == 1 && !flushSession.ClosedApps[0].ForceTerminated, "P1-2: Clean process exit is not classified as force-terminated");
            Assert(flushSession.BootTimeUtcTicks > 0, "O4: Active session records OS BootTimeUtcTicks");

            // 5b. LIVE O1: Windowless hidden tray app receives graceful WM_CLOSE and exits with ExitCode=0
            if (File.Exists(trayMarker)) File.Delete(trayMarker);
            Process pTray = Process.Start(trayExe, "\"" + trayMarker + "\""); spawned.Add(pTray);
            Assert(WaitForHiddenWindow(pTray.Id, 5000), "LIVE O1: Hidden tray window handle created");
            SavedAppRule trayRule = new SavedAppRule
            {
                RuleKey = ProcessManager.ComputeGroupKey("OyunOncesiTrayApp", trayExe),
                ProcessName = "OyunOncesiTrayApp",
                ExecutablePath = trayExe,
                DisplayName = "Tray App"
            };
            GameModeSession traySession = pm.ActivateGameMode(new[] { trayRule }, true, true);
            Assert(pTray.HasExited && pTray.ExitCode == 0, "LIVE O1: Tray app exited gracefully with ExitCode=0 via hidden WM_CLOSE");
            Assert(File.Exists(trayMarker) && File.ReadAllText(trayMarker) == "TRAY_GRACEFUL_OK", "LIVE O1: Tray app ran FormClosing cleanly");

            // 5b2. LIVE K6: App that starts hidden and opens a prompt on WM_CLOSE must survive
            Process pPrompt = Process.Start(promptExe); spawned.Add(pPrompt);
            Assert(WaitForHiddenWindow(pPrompt.Id, 5000) && !NativeMethods.ProcessHasAnyVisibleWindow(pPrompt.Id),
                "LIVE K6: Prompt test app starts hidden");
            SavedAppRule promptRule = new SavedAppRule
            {
                RuleKey = ProcessManager.ComputeGroupKey("OyunOncesiPromptApp", promptExe),
                ProcessName = "OyunOncesiPromptApp",
                ExecutablePath = promptExe,
                DisplayName = "Prompt App"
            };
            GameModeSession promptSession = pm.ActivateGameMode(new[] { promptRule }, true, true);
            Assert(!pPrompt.HasExited && NativeMethods.ProcessHasAnyVisibleWindow(pPrompt.Id),
                "LIVE K6: Hidden app that opened a save prompt was NOT terminated");
            Assert(promptSession.ClosedApps.Count == 1 && promptSession.ClosedApps[0].SkippedForSafety &&
                   !promptSession.ClosedApps[0].CloseNotAttempted && !promptSession.ClosedApps[0].IsRestorable(),
                "LIVE K6/OR7: It is reported as protected, with a close attempt on record");
            pPrompt.Kill(); pPrompt.WaitForExit(1000);

            // 5c. LIVE K4 & K5: Launch-critical apps (EADesktop, steamapps game) & IgnoredApps NEVER closed by ActivateGameMode
            Process pEa = Process.Start(eaExe); spawned.Add(pEa);
            Process pGame = Process.Start(steamGameExe); spawned.Add(pGame);
            Process pIgn = Process.Start(dummyExe); spawned.Add(pIgn);
            Thread.Sleep(450);

            SavedAppRule eaRule = new SavedAppRule { RuleKey = ProcessManager.ComputeGroupKey("EADesktop", eaExe), ProcessName = "EADesktop", ExecutablePath = eaExe, DisplayName = "EA Desktop" };
            SavedAppRule gameRule = new SavedAppRule { RuleKey = ProcessManager.ComputeGroupKey("OyunOncesiSteamGame", steamGameExe), ProcessName = "OyunOncesiSteamGame", ExecutablePath = steamGameExe, DisplayName = "Steam Game" };
            SavedAppRule ignRule = new SavedAppRule { RuleKey = ProcessManager.ComputeGroupKey("OyunOncesiDummyApp", dummyExe), ProcessName = "OyunOncesiDummyApp", ExecutablePath = dummyExe, DisplayName = "Ignored App" };

            GameModeSession guardSession = pm.ActivateGameMode(new[] { eaRule, gameRule, ignRule }, new[] { ignRule }, true, true);
            Assert(guardSession.TotalProcessesClosed == 0 && !pEa.HasExited && !pGame.HasExited && !pIgn.HasExited,
                "LIVE K4/K5: EADesktop, steamapps game, and IgnoredApp all stayed untouched even when in targetRules");
            pEa.Kill(); pEa.WaitForExit(1000);
            pGame.Kill(); pGame.WaitForExit(1000);
            pIgn.Kill(); pIgn.WaitForExit(1000);

            // 6. LIVE: Visible window refusing WM_CLOSE is PROTECTED even when gracefulCloseFirst=false if protectUnsavedWindows=true (K1)
            Process pUnsaved = Process.Start(unsavedExe); spawned.Add(pUnsaved);
            Assert(WaitForVisibleWindow(pUnsaved.Id, 5000), "LIVE K1: Unsaved test window is visible");

            SavedAppRule unsavedRule = new SavedAppRule
            {
                RuleKey = ProcessManager.ComputeGroupKey("OyunOncesiUnsavedApp", unsavedExe),
                ProcessName = "OyunOncesiUnsavedApp",
                ExecutablePath = unsavedExe,
                DisplayName = "Unsaved App"
            };
            GameModeSession safeSession = pm.ActivateGameMode(new[] { unsavedRule }, false, true);
            Assert(!pUnsaved.HasExited, "LIVE K1: Unsaved window NOT force-killed (even with gracefulCloseFirst=false)");
            Assert(safeSession.TotalProcessesClosed == 0 && safeSession.TotalFreedBytes == 0 && safeSession.ClosedApps[0].SkippedForSafety,
                "LIVE K1/O1: Skipped app marked SkippedForSafety with 0 closed & 0 MB");
            pUnsaved.Kill(); pUnsaved.WaitForExit(1000);

            // 7. LIVE: Concurrent scan stress + Private Working Set + STA Restore + Failure & UNC handling (K4, O2, O3, O5, O9)
            Process pDummy = Process.Start(dummyExe); spawned.Add(pDummy);
            Thread.Sleep(500);

            SavedAppRule dummyRule = new SavedAppRule
            {
                RuleKey = ProcessManager.ComputeGroupKey("OyunOncesiDummyApp", dummyExe),
                ProcessName = "OyunOncesiDummyApp",
                ExecutablePath = dummyExe,
                DisplayName = "Dummy App"
            };

            int stressFoundDummy = 0;
            Task[] stressTasks = new Task[4];
            for (int i = 0; i < 4; i++)
            {
                stressTasks[i] = Task.Run(() =>
                {
                    for (int j = 0; j < 3; j++)
                    {
                        List<RunningAppGroup> list = pm.ScanRunningApps(new[] { dummyRule }, true);
                        if (list != null && list.Any(g => string.Equals(g.ProcessName, "OyunOncesiDummyApp", StringComparison.OrdinalIgnoreCase)))
                            Interlocked.Increment(ref stressFoundDummy);
                    }
                });
            }
            Task.WaitAll(stressTasks);
            Assert(stressFoundDummy == 12, "LIVE K4: 4-thread concurrent ScanRunningApps consistently found dummy app (12/12)");

            GameModeSession refusedSession = pm.ActivateGameMode(new[] { dummyRule }, null, true, true, false,
                delegate(GameModeSession s) { return false; });
            Assert(refusedSession.PlanSaveFailed && !refusedSession.IsActive && refusedSession.ClosedApps.Count == 0 && !pDummy.HasExited,
                "LIVE OR5/O4: Nothing is closed when the plan cannot be saved");

            bool planSeenBeforeClose = false;
            int planCalls = 0;
            GameModeSession dummySession = pm.ActivateGameMode(new[] { dummyRule }, null, true, true, false,
                delegate(GameModeSession s)
                {
                    if (planCalls++ == 0)
                    {
                        cfgMgr.SaveSession(s);
                        GameModeSession onDisk = cfgMgr.LoadSession();
                        planSeenBeforeClose = !pDummy.HasExited && onDisk.IsActive && onDisk.ClosedApps.Count == 1 &&
                            onDisk.ClosedApps[0].Planned && onDisk.ClosedApps[0].ProcessCount == 0 && onDisk.ClosedApps[0].IsRestorable();
                    }
                    return true;
                });
            Assert(planSeenBeforeClose, "LIVE OR5/O4: A restorable plan is on disk before anything is closed");
            Assert(!dummySession.ClosedApps[0].Planned, "OR5: The plan mark is cleared once the app is closed");
            Assert(dummySession.TotalProcessesClosed == 1 && pDummy.HasExited, "LIVE O2: Held-handle termination succeeded");
            Assert(dummySession.TotalFreedBytes > 8 * 1024 * 1024 && dummySession.TotalFreedBytes < 20 * 1024 * 1024,
                "LIVE O9: Private Working Set RAM accurate without DLL bloat (" + ConfigManager.FormatBytes(dummySession.TotalFreedBytes) + ")");

            dummySession.ClosedApps.Add(new ClosedAppRecord { ProcessName = "MissingApp", DisplayName = "Missing App", ExecutablePath = @"C:\DoesNotExist\MissingApp.exe", ProcessCount = 1 });
            dummySession.ClosedApps.Add(new ClosedAppRecord { ProcessName = "UncApp", DisplayName = "UNC App", ExecutablePath = @"\\evil-host\share\evil.exe", ProcessCount = 1 });

            RestoreResult rr = pm.RestoreApps(dummySession);
            Assert(rr.RestoredCount == 1 && rr.FailedApps.Count == 2, "LIVE O3/O5: Valid app restored on STA; missing & UNC paths rejected and reported");

            Thread.Sleep(400);
            Process[] relaunched = Process.GetProcessesByName("OyunOncesiDummyApp");
            Assert(relaunched.Length >= 1, "LIVE O3: Restored dummy app verified running");
            foreach (Process p in relaunched) { try { p.Kill(); p.WaitForExit(1000); } catch { } p.Dispose(); }

            // 7b. LIVE O3: Starting Update.exe alone is not a successful restore
            if (!NativeMethods.IsRunningAsAdministrator())
            {
                int defaultVerifyTimeout = pm.LaunchVerifyTimeoutMs;
                ClosedAppRecord squirrelRec = new ClosedAppRecord
                {
                    ProcessName = "OyunOncesiSquirrelApp", DisplayName = "Squirrel App", ExecutablePath = squirrelExe, ProcessCount = 1
                };
                pm.LaunchVerifyTimeoutMs = 1200;
                Assert(pm.RestoreSingleApp(squirrelRec) == 0 && !squirrelRec.Restored && !string.IsNullOrEmpty(squirrelRec.ErrorMessage),
                    "LIVE OR4/O3: Update.exe ran but the app did not appear -> reported as failed");
                pm.LaunchVerifyTimeoutMs = defaultVerifyTimeout;
                File.WriteAllText(Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(squirrelExe)), "launch.txt"), "1");
                GameModeSession squirrelSession = new GameModeSession();
                squirrelSession.ClosedApps.Add(squirrelRec);
                RestoreResult squirrelResult = pm.RestoreApps(squirrelSession);
                Assert(squirrelResult.RestoredCount == 1 && squirrelRec.Restored && squirrelRec.ErrorMessage == null,
                    "LIVE OR4/O3: Retry succeeds once the app really starts");
                foreach (Process p in Process.GetProcessesByName("OyunOncesiSquirrelApp")) { try { p.Kill(); p.WaitForExit(1000); } catch { } p.Dispose(); }
            }

            // 8. LIVE: SteamWatcher real registry read + state machine & launcher flicker debounce
            using (SteamWatcher realWatcher = new SteamWatcher())
            {
                int currentSteamId = realWatcher.ReadRunningAppId();
                Assert(currentSteamId >= 0, "LIVE SteamWatcher: Read-only HKCU\\Software\\Valve\\Steam check succeeded (RunningAppID=" + currentSteamId + ")");
                realWatcher.Enabled = true;
                Thread.Sleep(100);
                realWatcher.Enabled = false;
            }

            {
                int simulatedAppId = 99999; // Already running when enabled -> must NOT abruptly trigger!
                int startCount = 0;
                int startedAppId = 0;
                string startedName = null;
                int stoppedAppId = 0;
                int stopCount = 0;
                ManualResetEventSlim startedEvt = new ManualResetEventSlim(false);
                ManualResetEventSlim stoppedEvt = new ManualResetEventSlim(false);

                using (SteamWatcher watcher = new SteamWatcher(
                    () => Volatile.Read(ref simulatedAppId),
                    id => id == 1091500 ? "Cyberpunk 2077" : null,
                    120,
                    300))
                {
                    watcher.GameStarted += (id, name) =>
                    {
                        Interlocked.Increment(ref startCount);
                        startedAppId = id;
                        startedName = name;
                        startedEvt.Set();
                    };
                    watcher.GameStopped += (id) =>
                    {
                        stoppedAppId = id;
                        Interlocked.Increment(ref stopCount);
                        stoppedEvt.Set();
                    };
                    watcher.Enabled = true;
                    Thread.Sleep(250);
                    Assert(startCount == 0, "LIVE SteamWatcher: Enabling mid-game does NOT abruptly fire GameStarted");

                    // Prior game exits -> resets cleanly without firing GameStopped
                    Volatile.Write(ref simulatedAppId, 0);
                    watcher.NotifyStateChanged();
                    Thread.Sleep(420);
                    Assert(stopCount == 0, "LIVE SteamWatcher: Exit of pre-existing game does NOT fire GameStopped");

                    // New game launches (0 -> 1091500)
                    Volatile.Write(ref simulatedAppId, 1091500);
                    watcher.NotifyStateChanged();
                    Assert(startedEvt.Wait(2000) && startedAppId == 1091500 && startedName == "Cyberpunk 2077",
                        "LIVE SteamWatcher: Detected 0 -> 1091500 launch with game name");

                    // Simulate brief launcher handoff flicker (1091500 -> 0 -> 1091500 within stop debounce)
                    Volatile.Write(ref simulatedAppId, 0);
                    watcher.NotifyStateChanged();
                    Thread.Sleep(90);
                    Assert(watcher.ReadRunningAppId() == 0 && watcher.ConfirmedAppId == 1091500 &&
                           MainWindow.ComputeSteamReconcileAction(true, true, watcher.ConfirmedAppId, 0) == SteamReconcileAction.None,
                        "OR2/K1: Reconcile during a launcher handoff does not stop Game Mode");
                    Volatile.Write(ref simulatedAppId, 1091500);
                    watcher.NotifyStateChanged();
                    Thread.Sleep(380);
                    Assert(stopCount == 0, "LIVE SteamWatcher: Launcher handoff flicker did NOT prematurely end Game Mode");

                    // Simulate game switch within stop debounce (1091500 -> 0 -> 200000)
                    Volatile.Write(ref simulatedAppId, 0);
                    watcher.NotifyStateChanged();
                    Thread.Sleep(90);
                    Volatile.Write(ref simulatedAppId, 200000);
                    watcher.NotifyStateChanged();
                    Thread.Sleep(380);
                    Assert(stopCount == 0, "LIVE SteamWatcher: A -> 0 -> B switch within stop debounce did NOT fire GameStopped");

                    // Genuine game exit (200000 -> 0)
                    Volatile.Write(ref simulatedAppId, 0);
                    watcher.NotifyStateChanged();
                    Assert(stoppedEvt.Wait(2000) && stoppedAppId == 200000 && stopCount == 1,
                        "LIVE SteamWatcher: Detected 200000 -> 0 exit after stop debounce");

                    // Start debounce flicker (0 -> 555 -> 0 within start debounce) must NOT fire GameStarted
                    int startsBeforeFlicker = startCount;
                    Volatile.Write(ref simulatedAppId, 555);
                    watcher.NotifyStateChanged();
                    Thread.Sleep(40);
                    Volatile.Write(ref simulatedAppId, 0);
                    watcher.NotifyStateChanged();
                    Thread.Sleep(250);
                    Assert(startCount == startsBeforeFlicker, "LIVE SteamWatcher: 0 -> X -> 0 start flicker did NOT fire GameStarted");
                }
            }

            // 8b. K1 Regression: AdoptActiveGame tracks persisted active Steam session across restart
            {
                int simId = 1091500;
                int starts = 0;
                int stoppedId = 0;
                ManualResetEventSlim adoptedStopEvt = new ManualResetEventSlim(false);
                using (SteamWatcher adoptWatcher = new SteamWatcher(() => Volatile.Read(ref simId), id => "Cyberpunk", 100, 200))
                {
                    adoptWatcher.GameStarted += (id, n) => Interlocked.Increment(ref starts);
                    adoptWatcher.GameStopped += id => { stoppedId = id; adoptedStopEvt.Set(); };
                    adoptWatcher.AdoptActiveGame(1091500);
                    adoptWatcher.Enabled = true;
                    Thread.Sleep(200);
                    Assert(starts == 0, "K1 AdoptActiveGame: Does NOT re-fire GameStarted on restart");
                    Volatile.Write(ref simId, 0);
                    adoptWatcher.NotifyStateChanged();
                    Assert(adoptedStopEvt.Wait(2000) && stoppedId == 1091500, "K1 AdoptActiveGame: Fires GameStopped when adopted game exits");
                }
            }

            // 8b2. K1: Persisted Steam session whose game is already gone at startup still stops
            {
                int goneStopped = 0;
                ManualResetEventSlim goneEvt = new ManualResetEventSlim(false);
                using (SteamWatcher goneWatcher = new SteamWatcher(() => 0, id => null, 100, 200))
                {
                    goneWatcher.GameStopped += id => { goneStopped = id; goneEvt.Set(); };
                    goneWatcher.AdoptActiveGame(1091500);
                    goneWatcher.Enabled = true;
                    Assert(goneEvt.Wait(2000) && goneStopped == 1091500 && goneWatcher.ConfirmedAppId == 0,
                        "OR2/K1: Adopted game that is already gone fires GameStopped after the debounce");
                }
            }

            // 8c. L3 Regression: Dispose during long debounce returns rapidly (< 1500ms)
            {
                int simId = 0;
                Stopwatch sw = Stopwatch.StartNew();
                using (SteamWatcher slowWatcher = new SteamWatcher(() => Volatile.Read(ref simId), id => null, 5000, 5000))
                {
                    slowWatcher.Enabled = true;
                    Thread.Sleep(80);
                    Volatile.Write(ref simId, 12345);
                    slowWatcher.NotifyStateChanged();
                    Thread.Sleep(120);
                }
                sw.Stop();
                Assert(sw.ElapsedMilliseconds < 1500, "L3 SteamWatcher: Dispose during 5s debounce exited promptly (" + sw.ElapsedMilliseconds + " ms)");
            }

            // 8d. Real RegNotifyChangeKeyValue test when HKCU write is permitted (gracefully skipped in read-only sandboxes)
            string testSteamRegPath = @"Software\PrePlayTestSteam_" + Guid.NewGuid().ToString("N");
            bool canWriteReg = false;
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(testSteamRegPath))
                {
                    if (k != null) { k.SetValue("RunningAppID", 0, RegistryValueKind.DWord); canWriteReg = true; }
                }
            }
            catch (UnauthorizedAccessException) { canWriteReg = false; }

            if (canWriteReg)
            {
                try
                {
                    int regStarted = 0;
                    int regStopped = 0;
                    ManualResetEventSlim rsEvt = new ManualResetEventSlim(false);
                    ManualResetEventSlim reEvt = new ManualResetEventSlim(false);
                    using (SteamWatcher regWatcher = new SteamWatcher(testSteamRegPath, 100, 200))
                    {
                        regWatcher.GameStarted += (id, n) => { regStarted = id; rsEvt.Set(); };
                        regWatcher.GameStopped += id => { regStopped = id; reEvt.Set(); };
                        regWatcher.Enabled = true;
                        Thread.Sleep(120);
                        using (RegistryKey k = Registry.CurrentUser.OpenSubKey(testSteamRegPath, true))
                            k.SetValue("RunningAppID", 1091500, RegistryValueKind.DWord);
                        Assert(rsEvt.Wait(2500) && regStarted == 1091500, "LIVE RegNotify: Real HKCU 0 -> 1091500 detected");
                        using (RegistryKey k = Registry.CurrentUser.OpenSubKey(testSteamRegPath, true))
                            k.SetValue("RunningAppID", 0, RegistryValueKind.DWord);
                        Assert(reEvt.Wait(2500) && regStopped == 1091500, "LIVE RegNotify: Real HKCU 1091500 -> 0 detected");
                    }
                }
                finally
                {
                    try { Registry.CurrentUser.DeleteSubKeyTree(testSteamRegPath, false); } catch { }
                }
            }

            // 8e. K2 Table-driven Steam reconciliation decision test
            Assert(MainWindow.ComputeSteamReconcileAction(true, true, 0, 0) == SteamReconcileAction.StopGameMode, "K2 Reconcile: Active Steam session + running=0 -> StopGameMode");
            Assert(MainWindow.ComputeSteamReconcileAction(true, false, 0, 0) == SteamReconcileAction.None, "K2 Reconcile: Manual active session + running=0 -> None (untouched)");
            Assert(MainWindow.ComputeSteamReconcileAction(true, true, 1091500, 0) == SteamReconcileAction.None, "K2 Reconcile: Active Steam session + game still running -> None");
            Assert(MainWindow.ComputeSteamReconcileAction(false, false, 1091500, 1091500) == SteamReconcileAction.StartGameMode, "K2 Reconcile: Inactive + pendingStart + running>0 -> StartGameMode");
            Assert(MainWindow.ComputeSteamReconcileAction(false, false, 0, 1091500) == SteamReconcileAction.None, "K2 Reconcile: Inactive + pendingStart but game already exited -> None");

            GameModeController modeController = new GameModeController();
            Assert(modeController.ResolveToggle(false, false, false, 1) == GameModeTransition.Start, "P3-1: Controller resolves inactive mode with saved rules to Start");
            Assert(modeController.ResolveToggle(false, false, false, 0) == GameModeTransition.NoRules, "B-5: Controller resolves toggle with no saved rules to NoRules");
            Assert(modeController.ResolveToggle(true, false, false, 1) == GameModeTransition.Busy, "B-5: Controller resolves busy toggle separately");
            Assert(MainWindow.ComputeSteamReconcileAction(true, true, 0, 1) == SteamReconcileAction.StopGameMode, "P3-1: Steam session exit resolves to Stop");
            Assert(modeController.ResolveSteamStart(true, false, true) == GameModeTransition.Busy,
                "OR1/K1: Steam start during a restore is kept for later instead of dropped");
            Assert(modeController.ResolveSteamStart(false, false, true) == GameModeTransition.None &&
                   modeController.ResolveSteamStart(false, false, false) == GameModeTransition.Start &&
                   modeController.ResolveSteamStart(true, true, false) == GameModeTransition.Exiting,
                "OR1: Steam start outside a busy operation resolves as before");

            string previousLanguage = Strings.CurrentLanguage;
            Strings.CurrentLanguage = "en";
            GameModeSession messageSession = new GameModeSession { TotalFreedBytes = 4096 };
            messageSession.ClosedApps.Add(new ClosedAppRecord { ProcessCount = 1 });
            Assert(GameModeMessages.Activated(messageSession) ==
                Strings.Format("MsgActivated", 1, ConfigManager.FormatBytes(4096), ""),
                "GameModeMessages: closed app activation message preserved");
            messageSession.ClosedApps.Add(new ClosedAppRecord { ProcessCount = 0, SkippedForSafety = true });
            Assert(GameModeMessages.Activated(messageSession) ==
                Strings.Format("MsgActivated", 1, ConfigManager.FormatBytes(4096), Strings.Format("MsgActivatedSkippedSuffix", 1)),
                "GameModeMessages: closed and safety-skipped activation message preserved");
            GameModeSession skippedMessageSession = new GameModeSession();
            skippedMessageSession.ClosedApps.Add(new ClosedAppRecord { ProcessCount = 0, SkippedForSafety = true });
            Assert(GameModeMessages.Activated(skippedMessageSession) ==
                Strings.Format("MsgActivatedOnlySkipped", 1),
                "GameModeMessages: only-skipped activation message preserved");
            Assert(GameModeMessages.Activated(new GameModeSession()) == Strings.Get("MsgActivatedNone"),
                "GameModeMessages: no-closed-app activation message preserved");
            Assert(GameModeMessages.Deactivated(true, 2, 0) == Strings.Format("MsgDeactivatedRestored", 2) &&
                   GameModeMessages.Deactivated(true, 0, 1) == Strings.Get("MsgDeactivatedAlreadyRunning") &&
                   GameModeMessages.Deactivated(true, 0, 0) == Strings.Get("MsgDeactivatedNoneToRestore") &&
                   GameModeMessages.Deactivated(false, 0, 0) == Strings.Get("MsgDeactivatedNoRestore"),
                "GameModeMessages: restore completion messages preserved");
            Assert(GameModeMessages.DeactivatedPartialFail(1, 2, "A, B") ==
                Strings.Format("MsgDeactivatedPartialFail", 1, 2, "A, B"),
                "GameModeMessages: partial restore failure message preserved");
            Strings.CurrentLanguage = previousLanguage;

            GameModeSession mergeSession = new GameModeSession
            {
                TotalFreedBytes = 100,
                TotalFreedCpuPercent = 90,
                TotalProcessesClosed = 2,
                SystemMemoryGainBytes = 50
            };
            ClosedAppRecord mergedRecord = new ClosedAppRecord
            {
                ProcessCount = 3,
                FreedMemoryBytes = 200,
                FreedCpuPercent = 15
            };
            SessionMerger.MergeClosedApps(mergeSession, new ClosedAppRecord[] { mergedRecord }, 25);
            Assert(mergeSession.ClosedApps.Count == 1 &&
                   mergeSession.ClosedApps[0] == mergedRecord &&
                   mergeSession.TotalFreedBytes == 300 &&
                   mergeSession.TotalProcessesClosed == 5 &&
                   mergeSession.SystemMemoryGainBytes == 75,
                "SessionMerger: new records and session totals merged");
            Assert(mergeSession.TotalFreedCpuPercent == 100,
                "SessionMerger: total CPU percent capped at 100");

            GameModeSession dedupeSession = new GameModeSession();
            ClosedAppRecord firstClose = new ClosedAppRecord { GroupKey = "app|x", ProcessCount = 2, FreedMemoryBytes = 10, Restored = true };
            ClosedAppRecord secondClose = new ClosedAppRecord { GroupKey = "APP|x", ProcessCount = 1, FreedMemoryBytes = 5 };
            SessionMerger.MergeClosedApps(dedupeSession, new[] { firstClose }, 0);
            GameModeSession snapshot = SessionMerger.CreateSnapshot(dedupeSession, new[] { secondClose });
            Assert(dedupeSession.ClosedApps.Count == 1 && dedupeSession.ClosedApps[0] == firstClose && snapshot.ClosedApps.Count == 1,
                "OR5: Progress snapshot does not change the live session");
            SessionMerger.MergeClosedApps(dedupeSession, new[] { secondClose }, 0);
            Assert(dedupeSession.ClosedApps.Count == 1 && dedupeSession.ClosedApps[0].ProcessCount == 3 &&
                   dedupeSession.ClosedApps[0].FreedMemoryBytes == 15 && dedupeSession.ClosedApps[0].IsRestorable() &&
                   dedupeSession.TotalProcessesClosed == 3,
                "DU1: Closing the same app twice keeps one restorable record");

            GameModeSession pendingSession = new GameModeSession();
            SessionMerger.AddPending(pendingSession.PendingRestores, new[] { new ClosedAppRecord { GroupKey = "a", ProcessCount = 1 }, new ClosedAppRecord { GroupKey = "b", ProcessCount = 1 } });
            SessionMerger.AddPending(pendingSession.PendingRestores, new[] { new ClosedAppRecord { GroupKey = "A", ProcessCount = 4 } });
            Assert(cfgMgr.SaveSession(pendingSession) && cfgMgr.LoadSession().PendingRestores.Count == 2,
                "OR3: Pending restores are saved once per app and survive a reload");
            pendingSession.ClosedApps.Add(new ClosedAppRecord { GroupKey = "b", ProcessCount = 1 });
            SessionMerger.RemovePendingTrackedBy(pendingSession.PendingRestores, pendingSession);
            Assert(pendingSession.PendingRestores.Count == 1 && pendingSession.PendingRestores[0].ProcessCount == 4,
                "OR3: A new session takes over only the apps it closed itself");
            File.WriteAllText(Path.Combine(tempData, "session.json"),
                "{\"IsActive\":true,\"ClosedApps\":[{\"ProcessName\":\"old\",\"ProcessCount\":1}],\"PendingRestores\":null}");
            GameModeSession oldFormat = cfgMgr.LoadSession();
            Assert(oldFormat.IsActive && oldFormat.PendingRestores != null && oldFormat.PendingRestores.Count == 0 && oldFormat.ClosedApps[0].IsRestorable(),
                "OR3: session.json from an older version still loads");

            Assert(ProcessManager.NeedsVisibleWindowToCountAsRunning(new ClosedAppRecord { ProcessName = "msedge", HadVisibleWindow = true }) &&
                   !ProcessManager.NeedsVisibleWindowToCountAsRunning(new ClosedAppRecord { ProcessName = "msedge" }) &&
                   !ProcessManager.NeedsVisibleWindowToCountAsRunning(new ClosedAppRecord { ProcessName = "spotify", HadVisibleWindow = true }),
                "DU3: Only browsers that had a window need a visible window to count as running");
            Assert(ProcessManager.HasMultipleInstances("node", new[] { "a.js", "b.js" }) &&
                   !ProcessManager.HasMultipleInstances("node", new[] { "a.js" }) &&
                   !ProcessManager.HasMultipleInstances("chrome", new[] { "x", "y" }),
                "DU4: Several scripts on one runtime are flagged");
            long bootTicks = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).Ticks;
            long hourTicks = TimeSpan.FromHours(1).Ticks;
            Assert(!NativeMethods.IsDifferentBoot(7, 1000, bootTicks, 7, 5000, bootTicks + hourTicks),
                "DU5: A clock change does not look like a new boot");
            Assert(NativeMethods.IsDifferentBoot(7, 1000, bootTicks, 8, 5000, bootTicks) &&
                   NativeMethods.IsDifferentBoot(0, 9000, bootTicks, 0, 100, bootTicks) &&
                   NativeMethods.IsDifferentBoot(0, 0, bootTicks, 7, 5000, bootTicks + hourTicks),
                "DU5: New boot ID, lower uptime and old-format boot times are detected");

            GameModeSession retainedSession = new GameModeSession { IsActive = false };
            retainedSession.ClosedApps.Add(new ClosedAppRecord { ProcessName = "notepad", ProcessCount = 1, ExecutablePath = @"C:\Windows\notepad.exe" });
            retainedSession.ClosedApps.Add(new ClosedAppRecord { ProcessName = "protected", ProcessCount = 0, SkippedForSafety = true });
            Assert(MainWindow.GetRetainedRestoreCandidates(retainedSession).Count == 1,
                "B-4: Retained stale session exposes restorable closed apps, excluding protected records");
            Assert(ProcessManager.ShouldPostHiddenRetry(false, false), "B-6: Hidden retry is sent for a closed, non-protected group");
            Assert(!ProcessManager.ShouldPostHiddenRetry(false, true), "B-6: Hidden retry is skipped when a save-visible window remains");
            Assert(!ProcessManager.ShouldPostHiddenRetry(true, false), "B-6: Hidden retry is not duplicated for the same group");
            int[] shiftRange = MainWindow.GetShiftRangeIndices(new string[] { "a", "b", "c" }, "a", "c");
            Assert(shiftRange[0] == 0 && shiftRange[1] == 2,
                "B-7: Shift selection range uses displayed row order");

            // 8f. EN/TR Strings dictionary key & placeholder parity via Reflection
            {
                FieldInfo enField = typeof(Strings).GetField("En", BindingFlags.NonPublic | BindingFlags.Static);
                FieldInfo trField = typeof(Strings).GetField("Tr", BindingFlags.NonPublic | BindingFlags.Static);
                Dictionary<string, string> enDict = (Dictionary<string, string>)enField.GetValue(null);
                Dictionary<string, string> trDict = (Dictionary<string, string>)trField.GetValue(null);
                bool sameKeys = enDict.Count == trDict.Count && enDict.Keys.All(k => trDict.ContainsKey(k));
                Assert(sameKeys, "Strings parity: EN and TR have identical key sets (" + enDict.Count + " keys)");
                Regex phRx = new Regex(@"\{\d+\}");
                bool placeholdersMatch = true;
                foreach (string k in enDict.Keys)
                {
                    string[] enPh = phRx.Matches(enDict[k]).Cast<Match>().Select(m => m.Value).Distinct().OrderBy(s => s).ToArray();
                    string[] trPh = phRx.Matches(trDict[k]).Cast<Match>().Select(m => m.Value).Distinct().OrderBy(s => s).ToArray();
                    if (!enPh.SequenceEqual(trPh)) { placeholdersMatch = false; break; }
                }
                Assert(placeholdersMatch, "Strings parity: All {n} format placeholders match between EN and TR");
            }

            // 9. IgnoredApps & AutoSteamGameMode persistence + UI/Tray smoke test
            AppConfig extCfg = cfgMgr.LoadConfig();
            extCfg.AutoSteamGameMode = true;
            extCfg.StartWithWindows = true;
            extCfg.IgnoredApps.Add(new SavedAppRule { RuleKey = "eartrumpet|c:\\app\\eartrumpet.exe", ProcessName = "EarTrumpet", ExecutablePath = @"C:\app\EarTrumpet.exe", DisplayName = "EarTrumpet" });
            Assert(cfgMgr.SaveConfig(extCfg), "Config with IgnoredApps & AutoSteamGameMode saved atomically");
            AppConfig extLoaded = cfgMgr.LoadConfig();
            Assert(extLoaded.AutoSteamGameMode && extLoaded.StartWithWindows && extLoaded.IgnoredApps.Count == 1 && extLoaded.IgnoredApps[0].ProcessName == "EarTrumpet",
                "IgnoredApps, AutoSteamGameMode & StartWithWindows persisted and reloaded accurately");
            Assert(StartupManager.BuildStartupCommand(@"C:\Apps\PrePlay.exe") == "\"C:\\Apps\\PrePlay.exe\" --minimized",
                "P1-5: Windows startup command uses minimized launch");
            Assert(StartupManager.CommandsNeedReconcile("\"C:\\Old\\PrePlay.exe\" --minimized",
                "\"C:\\New\\PrePlay.exe\" --minimized"),
                "B-10: Startup registry command is reconciled when exe path changes");
            Assert(ShortcutHelper.GetDesktopShortcutNames()[0] == "PrePlay.lnk" &&
                   ShortcutHelper.GetDesktopShortcutNames()[1] == "PrePlay - Game Mode.lnk",
                "P3-6: Desktop shortcut names are language-independent");
            Assert(ShortcutHelper.GetLegacyDesktopShortcutNames()[0].Contains("1-Click"),
                "B-11: English 1-Click legacy shortcut name is included for safe cleanup");
            Assert(ShortcutHelper.GetLegacyDesktopShortcutNames().Contains("PrePlay - Oyun Modu.lnk") &&
                   ShortcutHelper.GetLegacyDesktopShortcutNames().Contains("PrePlay - Game Mode (One Click).lnk"),
                "DU7: Cleanup uses the full legacy shortcut list");
            extLoaded.AutoSteamGameMode = false;
            cfgMgr.SaveConfig(extLoaded);

            GameModeSession staleSession = new GameModeSession { IsActive = true, BootTimeUtcTicks = 1 };
            staleSession.ClosedApps.Add(new ClosedAppRecord { GroupKey = "stale", ProcessName = "stale", DisplayName = "Stale", ProcessCount = 1 });
            staleSession.PendingRestores.Add(new ClosedAppRecord { GroupKey = "older", ProcessName = "older", DisplayName = "Older", ProcessCount = 1 });
            Assert(cfgMgr.SaveSession(staleSession), "OR3: Stale session prepared");

            using (TrayManager tray = new TrayManager())
            {
                MainWindow win = new MainWindow(cfgMgr, pm, tray);
                GameModeSession afterStart = cfgMgr.LoadSession();
                Assert(!afterStart.IsActive && afterStart.PendingRestores.Count == 2,
                    "OR3: After a reboot, closed and earlier pending apps both stay in the retry list on disk");
                Assert(win != null && win.Content != null, "WPF MainWindow constructed cleanly");
                Assert(Strings.CurrentLanguage == "en" && Strings.Get("HeroReady") == "Game Mode Ready", "English UI active by default");
                win.SetLanguage("tr");
                Assert(Strings.CurrentLanguage == "tr" && Strings.Get("HeroReady") == "Oyun Modu Hazır", "Live switch to Turkish succeeded");
                AppConfig langSaved = cfgMgr.LoadConfig();
                Assert(langSaved.Language == "tr", "Selected language persisted to config.json");
                win.SetLanguage("en");
                Assert(Strings.CurrentLanguage == "en", "Live switch back to English succeeded");
                tray.UpdateState(true, false, true, "14 MB RAM");
                Assert(true, "TrayManager state update succeeded");
            }

            Console.WriteLine(string.Format("ALL {0} TESTS PASSED!", _passed));
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.ToString());
            return 1;
        }
        finally
        {
            foreach (Process p in spawned)
            {
                try { if (!p.HasExited) p.Kill(); } catch { }
                try { p.Dispose(); } catch { }
            }
            foreach (string n in new[] { "OyunOncesiDummyApp", "OyunOncesiPathTest", "OyunOncesiUnsavedApp", "OyunOncesiFlushApp", "OyunOncesiTrayApp", "OyunOncesiSteamGame", "OyunOncesiPromptApp", "OyunOncesiSquirrelApp" })
            {
                foreach (Process p in Process.GetProcessesByName(n))
                {
                    try { p.Kill(); } catch { }
                    p.Dispose();
                }
            }
            try { if (Directory.Exists(tempData)) Directory.Delete(tempData, true); } catch { }
        }
    }
}
