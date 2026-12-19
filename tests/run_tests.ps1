$ErrorActionPreference = "Stop"

$TestsDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$ProjDir = Split-Path -Parent $TestsDir

# Always build fresh PrePlay.exe before running tests (prevents testing stale binaries)
& (Join-Path $ProjDir "build.ps1")

$WinDir = if ($env:WINDIR) { $env:WINDIR } else { "C:\Windows" }
$FwDir = Join-Path $WinDir "Microsoft.NET\Framework64\v4.0.30319"
if (-not (Test-Path (Join-Path $FwDir "csc.exe"))) {
    $FwDir = Join-Path $WinDir "Microsoft.NET\Framework\v4.0.30319"
}
$Csc = Join-Path $FwDir "csc.exe"
$WpfDir = Join-Path $FwDir "WPF"

$TempWork = Join-Path $env:TEMP ("OyunOncesiTests_" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Force -Path $TempWork | Out-Null

try {
    # 1. Headless dummy app (12 MB Private RAM)
    $dummyCs = Join-Path $TempWork "OyunOncesiDummyApp.cs"
    $dummyExe = Join-Path $TempWork "OyunOncesiDummyApp.exe"
    @"
using System;
using System.Threading;
class DummyApp {
    static void Main() {
        byte[] mem = new byte[12 * 1024 * 1024];
        for (int i = 0; i < mem.Length; i += 4096) mem[i] = 1;
        Thread.Sleep(60000);
        GC.KeepAlive(mem);
    }
}
"@ | Set-Content -Path $dummyCs -Encoding UTF8
    & $Csc /nologo /target:winexe /out:$dummyExe $dummyCs
    if ($LASTEXITCODE -ne 0) { throw "Dummy build failed" }

    # 2. Same-name dummy in two different folders (K2 path isolation)
    $dirA = Join-Path $TempWork "PathTestA"
    $dirB = Join-Path $TempWork "PathTestB"
    New-Item -ItemType Directory -Force -Path $dirA, $dirB | Out-Null
    $pathExeA = Join-Path $dirA "OyunOncesiPathTest.exe"
    $pathExeB = Join-Path $dirB "OyunOncesiPathTest.exe"
    Copy-Item $dummyExe $pathExeA -Force
    Copy-Item $dummyExe $pathExeB -Force

    # 3. Visible window refusing WM_CLOSE (simulates "Save changes?" dialog - K1)
    $unsavedCs = Join-Path $TempWork "OyunOncesiUnsavedApp.cs"
    $unsavedExe = Join-Path $TempWork "OyunOncesiUnsavedApp.exe"
    @"
using System;
using System.Windows.Forms;
class UnsavedForm : Form {
    public UnsavedForm() {
        Text = "Unsaved Test Window";
        Width = 240; Height = 120;
        ShowInTaskbar = false;
        FormClosing += (s, e) => { e.Cancel = true; };
    }
    [STAThread]
    static void Main() {
        Application.EnableVisualStyles();
        Application.Run(new UnsavedForm());
    }
}
"@ | Set-Content -Path $unsavedCs -Encoding UTF8
    & $Csc /nologo /target:winexe /out:$unsavedExe "/r:$FwDir\System.Windows.Forms.dll" "/r:$FwDir\System.Drawing.dll" $unsavedCs
    if ($LASTEXITCODE -ne 0) { throw "Unsaved app build failed" }

    # 4. Windowed app that hides window on WM_CLOSE, flushes data to disk for 1.2s, then exits cleanly (simulates Chrome/Outlook flush!)
    $flushCs = Join-Path $TempWork "OyunOncesiFlushApp.cs"
    $flushExe = Join-Path $TempWork "OyunOncesiFlushApp.exe"
    $flushMarker = Join-Path $TempWork "flush_complete.txt"
    @"
using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;
class FlushForm : Form {
    private readonly string _marker;
    public FlushForm(string marker) {
        _marker = marker;
        Text = "Flush Test Window";
        Width = 240; Height = 120;
        ShowInTaskbar = false;
        FormClosed += (s, e) => {
            Thread.Sleep(1200);
            File.WriteAllText(_marker, "FLUSHED_OK");
        };
    }
    [STAThread]
    static void Main(string[] args) {
        Application.EnableVisualStyles();
        Application.Run(new FlushForm(args[0]));
    }
}
"@ | Set-Content -Path $flushCs -Encoding UTF8
    & $Csc /nologo /target:winexe /out:$flushExe "/r:$FwDir\System.Windows.Forms.dll" "/r:$FwDir\System.Drawing.dll" $flushCs
    if ($LASTEXITCODE -ne 0) { throw "Flush app build failed" }

    # 4b. Hidden ownerless tray app that exits cleanly with marker on WM_CLOSE (tests O1 graceful tray shutdown!)
    $trayCs = Join-Path $TempWork "OyunOncesiTrayApp.cs"
    $trayExe = Join-Path $TempWork "OyunOncesiTrayApp.exe"
    $trayMarker = Join-Path $TempWork "tray_graceful.txt"
    @"
using System;
using System.IO;
using System.Windows.Forms;
class TrayForm : Form {
    private readonly string _marker;
    public TrayForm(string marker) {
        _marker = marker;
        Text = "Hidden Tray Test";
        ShowInTaskbar = false;
        CreateHandle();
        FormClosing += (s, e) => {
            File.WriteAllText(_marker, "TRAY_GRACEFUL_OK");
        };
        FormClosed += (s, e) => {
            Application.ExitThread();
        };
    }
    protected override void SetVisibleCore(bool value) {
        base.SetVisibleCore(false);
    }
    [STAThread]
    static void Main(string[] args) {
        Application.EnableVisualStyles();
        TrayForm f = new TrayForm(args[0]);
        Application.Run();
    }
}
"@ | Set-Content -Path $trayCs -Encoding UTF8
    & $Csc /nologo /target:winexe /out:$trayExe "/r:$FwDir\System.Windows.Forms.dll" "/r:$FwDir\System.Drawing.dll" $trayCs
    if ($LASTEXITCODE -ne 0) { throw "Tray app build failed" }

    # 4c. Launch-critical dummy copies (EADesktop.exe & steamapps game exe - tests K4 live!)
    $eaExe = Join-Path $TempWork "EADesktop.exe"
    Copy-Item $dummyExe $eaExe -Force
    $steamGameDir = Join-Path $TempWork "steamapps\common\TestGame"
    New-Item -ItemType Directory -Force -Path $steamGameDir | Out-Null
    $steamGameExe = Join-Path $steamGameDir "OyunOncesiSteamGame.exe"
    Copy-Item $dummyExe $steamGameExe -Force

    # 5. Copy latest PrePlay.exe into temp dir for assembly loading
    Copy-Item (Join-Path $ProjDir "PrePlay.exe") (Join-Path $TempWork "PrePlay.exe") -Force

    # 6. Build verification harness
    $testCs = Join-Path $TempWork "VerifySuite.cs"
    $testExe = Join-Path $TempWork "VerifySuite.exe"
    @"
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
            Assert(ProcessManager.ExtractProcessArguments("\"C:\\Program Files\\App\\app.exe\" --minimized --profile test") == "--minimized --profile test",
                "P1-4: Quoted executable command line extracts only original arguments");
            Assert(ProcessManager.ExtractProcessArguments(@"C:\Apps\app.exe --hidden") == "--hidden",
                "P1-4: Unquoted executable command line extracts only original arguments");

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

            GameModeSession dummySession = pm.ActivateGameMode(new[] { dummyRule }, true, true);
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
            Assert(ShortcutHelper.GetDesktopShortcutNames()[0] == "PrePlay.lnk" &&
                   ShortcutHelper.GetDesktopShortcutNames()[1] == "PrePlay - Game Mode.lnk",
                "P3-6: Desktop shortcut names are language-independent");
            extLoaded.AutoSteamGameMode = false;
            cfgMgr.SaveConfig(extLoaded);

            using (TrayManager tray = new TrayManager())
            {
                MainWindow win = new MainWindow(cfgMgr, pm, tray);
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
            foreach (string n in new[] { "OyunOncesiDummyApp", "OyunOncesiPathTest", "OyunOncesiUnsavedApp", "OyunOncesiFlushApp", "OyunOncesiTrayApp", "OyunOncesiSteamGame" })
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
"@ | Set-Content -Path $testCs -Encoding UTF8

    & $Csc /nologo /target:exe /platform:anycpu /codepage:65001 /out:$testExe `
        "/r:$(Join-Path $TempWork 'PrePlay.exe')" `
        "/r:$WpfDir\PresentationFramework.dll" `
        "/r:$WpfDir\PresentationCore.dll" `
        "/r:$WpfDir\WindowsBase.dll" `
        "/r:$FwDir\System.Xaml.dll" `
        "/r:$FwDir\System.Windows.Forms.dll" `
        "/r:$FwDir\System.Drawing.dll" `
        "/r:$FwDir\System.Management.dll" `
        "/r:$FwDir\System.Core.dll" `
        $testCs
    if ($LASTEXITCODE -ne 0) { throw "Test harness build failed" }

    & $testExe $dummyExe $pathExeA $pathExeB $unsavedExe $flushExe $flushMarker $trayExe $trayMarker $eaExe $steamGameExe
    if ($LASTEXITCODE -ne 0) { throw "Verification suite failed" }
}
finally {
    if (Test-Path $TempWork) {
        Remove-Item -Path $TempWork -Recurse -Force -ErrorAction SilentlyContinue
    }
}
