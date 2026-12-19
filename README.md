[![PrePlay CI](https://github.com/EmirhanSimsek2/PrePlay/actions/workflows/ci.yml/badge.svg?branch=emirhansimsek2-publishing-preplay)](https://github.com/EmirhanSimsek2/PrePlay/actions/workflows/ci.yml)

# PrePlay

An ultra-lightweight (~216 KB), zero-bloat, portable Windows desktop utility that safely clears background apps before you start gaming — and restores them when you're done.

No account required, no background telemetry, no installer, and **0% CPU** usage while minimized to the system tray.

## Features

- **One-Click Game Mode:** Toggle Game Mode from the main window, the system tray right-click menu, or a desktop shortcut (`PrePlay.exe --toggle`).
- **Built-In English / Turkish UI (`EN | TR`):** Starts in English by default with a live one-click language switcher in the header that updates the entire window, notifications, and tray menu immediately.
- **Optional Auto-Restore on Exit:** Toggle **"Automatically restore closed apps when exiting Game Mode"** right inside the app or from the tray menu.
  - Supports standard **Win32** apps, **Microsoft Store / MSIX** apps (via `AppUserModelId`), and **Squirrel/Electron** apps (such as Discord via `Update.exe --processStart`).
  - Chromium-based browsers (Chrome, Edge, Brave, and Vivaldi) are launched with `--restore-last-session` to reopen their last session.
  - Any app that fails to relaunch appears in a dedicated retry banner with per-app **Retry** buttons instead of failing silently.
- **Steam and Startup Automation:** Automatically enter Game Mode for detected Steam sessions, and optionally start PrePlay with Windows in minimized tray mode.
- **Session Recovery:** Active close sessions are saved progressively during closing. A crash during the initial WM_CLOSE/flush phase may still leave only a partial or no restore record.
- **Unsaved Data Protection (On by Default):**
  - Sends `WM_CLOSE` in parallel to windowed apps and waits for windows to close **plus** an additional post-window flush period (up to 3.5s) so browsers (Chrome, Edge, Firefox) and Office/Outlook finish writing profiles and data cleanly to disk.
  - If an app refuses to close and keeps a visible window open (e.g., a *"Save changes?"* prompt in Word or Paint), it is **never force-killed** — it is safely skipped and marked as **Protected** (with an optional confirmed **Force Close** button if an app is frozen).
- **Accurate RAM & CPU Summary:**
  - Measures **Private Working Set** memory (`PROCESS_MEMORY_COUNTERS_EX2`) to avoid shared-DLL inflation on multi-process apps like Chrome/Electron, alongside real OS available memory gain and smoothed CPU estimates.
- **Multi-Layered System & Gaming Protection:**
  - Protects critical Windows core & shell processes (`C:\Windows\`, Session 0, `explorer`, `svchost`, `dwm`, `TabTip`, `OpenConsole`, `MicrosoftWindows.*`),
  - Gamepad & gaming input services (Microsoft GameInput, `XboxService`, `GamingServices`),
  - Security & antivirus suites (Windows Defender, McAfee, Avast, AVG, Kaspersky, Bitdefender, ESET, Malwarebytes),
  - Anti-cheat & required game clients (Riot Vanguard, EasyAntiCheat, BattlEye, FACEIT, `RiotClientServices`),
  - GPU overlays & drivers (NVIDIA, AMD, Intel, RTSS/Afterburner),
  - OEM performance/fan & audio/peripheral suites (HP OMEN, Armoury Crate, Logitech G HUB, Razer Synapse, Corsair iCUE, SteelSeries GG/Sonar, Realtek, Voicemeeter),
  - VPN clients (WireGuard, OpenVPN, Tailscale, Cloudflare WARP)
  by both process name and folder path.
- **Path-Aware Rules & PID-Reuse Safety:**
  - Generic runtimes (`node`, `python`, `java`, `javaw`, etc.) require exact full-path matching so `nvm`, `pyenv`, or multi-JDK installations (including Minecraft) never collide.
  - Non-generic versioned apps (Microsoft Store `WindowsApps`, Squirrel, JetBrains Toolbox) normalize version folders so rules keep working across automatic updates.
  - Holds open Win32 process handles throughout shutdown to prevent PID-reuse bugs.
- **Atomic Config & Session Persistence:**
  - Saves settings and active sessions atomically (`.tmp` + `.bak` automatic recovery) under `%LocalAppData%\PrePlay\`.

> **Microsoft Edge Tip:** If you close Edge and it restarts background processes a few seconds later, disable **Startup boost** in Edge under *Settings → System and performance* to keep that RAM freed.

## Usage

1. Run `PrePlay.exe` (no installation needed).
2. Check the running apps you want closed before gaming (or click **Select Suggested** for safe heavy background apps).
3. Toggle **Auto-restore on exit** and **Data protection** as you prefer (or switch language via **EN | TR** in the top-right corner).
4. Click **Start Game Mode** — or use **Create Desktop Shortcuts** in the footer for a one-click desktop toggle.

## Installation

Run `powershell -ExecutionPolicy Bypass -File .\install.ps1` to build if needed and install PrePlay for the current user. To update an existing installation, run the same command again.

### Advanced Settings

- **Start with Windows (minimized)** registers PrePlay under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` with `--minimized`.
- **Graceful close first** and **Data protection** control when WM_CLOSE is attempted and when process termination is blocked.
- Runtime errors are limited to 1 MB and rotated to `error.log.1` at `%LocalAppData%\PrePlay\error.log`.

### Command-Line Arguments
- `PrePlay.exe` — Opens the UI (or brings the running tray instance to the foreground).
- `PrePlay.exe --toggle` — Toggles Game Mode immediately without opening the window and shows a tray notification.
- `PrePlay.exe --minimized` — Starts quietly in the system tray.

## Build & Verify from Source

Zero external SDKs or packages required — compiles directly with the built-in Windows .NET Framework 4.x compiler (`csc.exe`):

```powershell
# Build single portable executable
powershell -ExecutionPolicy Bypass -File .\build.ps1

# Run the automated security & functional test suite
powershell -ExecutionPolicy Bypass -File .\tests\run_tests.ps1
```

The build produces `out\PrePlay.exe`; test runs copy it into a temporary test directory and do not overwrite repository source artifacts.

## Known Limitations

- Steam is the only integrated automatic game-launch detector.
- Apps that hide themselves to the tray can be force-terminated after the configured graceful-close and flush waits; confirmed data-safety protection still prevents visible save dialogs from being force-killed.
- Safe process arguments are preserved for standard-user relaunches; arguments containing token, password, secret, API key, or authorization values are removed. Elevated relaunches do not accept restored arguments.
- Firefox restores tabs only when **Open previous windows and tabs** is enabled in its startup settings. Electron apps are not given Chromium's session-restore flag.
