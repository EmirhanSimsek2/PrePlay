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
$ElevatedDummyDir = $null
$DummyAppDir = $TempWork

$Identity = [Security.Principal.WindowsIdentity]::GetCurrent()
try {
    $Principal = New-Object Security.Principal.WindowsPrincipal($Identity)
    if ($Principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        $ElevatedDummyDir = Join-Path $env:ProgramFiles ("PrePlayTests_" + [Guid]::NewGuid().ToString("N"))
        New-Item -ItemType Directory -Force -Path $ElevatedDummyDir | Out-Null
        $DummyAppDir = $ElevatedDummyDir
    }
}
finally {
    $Identity.Dispose()
}

try {
    # 1. Headless dummy app (12 MB Private RAM)
    $dummyCs = Join-Path $TempWork "OyunOncesiDummyApp.cs"
    $dummyExe = Join-Path $DummyAppDir "OyunOncesiDummyApp.exe"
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

    # 4b2. Hidden tray app that opens a visible prompt on WM_CLOSE and stays alive (K6)
    $promptCs = Join-Path $TempWork "OyunOncesiPromptApp.cs"
    $promptExe = Join-Path $TempWork "OyunOncesiPromptApp.exe"
    @"
using System;
using System.Windows.Forms;
class PromptTrayForm : Form {
    private Form _prompt;
    public PromptTrayForm() {
        Text = "Hidden Prompt Test";
        ShowInTaskbar = false;
        CreateHandle();
        FormClosing += (s, e) => {
            e.Cancel = true;
            if (_prompt == null) {
                _prompt = new Form { Text = "Save changes?", Width = 240, Height = 120, ShowInTaskbar = false };
                _prompt.FormClosing += (s2, e2) => { e2.Cancel = true; };
                _prompt.Show();
            }
        };
    }
    protected override void SetVisibleCore(bool value) {
        base.SetVisibleCore(false);
    }
    [STAThread]
    static void Main() {
        Application.EnableVisualStyles();
        PromptTrayForm f = new PromptTrayForm();
        Application.Run();
        GC.KeepAlive(f);
    }
}
"@ | Set-Content -Path $promptCs -Encoding UTF8
    & $Csc /nologo /target:winexe /out:$promptExe "/r:$FwDir\System.Windows.Forms.dll" "/r:$FwDir\System.Drawing.dll" $promptCs
    if ($LASTEXITCODE -ne 0) { throw "Prompt app build failed" }

    # 4b3. Fake Squirrel layout: Update.exe starts the app only when launch.txt exists (tests restore verification)
    $squirrelDir = Join-Path $TempWork "SquirrelTest"
    $squirrelAppDir = Join-Path $squirrelDir "app-1.0.0"
    New-Item -ItemType Directory -Force -Path $squirrelAppDir | Out-Null
    $squirrelExe = Join-Path $squirrelAppDir "OyunOncesiSquirrelApp.exe"
    Copy-Item $dummyExe $squirrelExe -Force
    $updateCs = Join-Path $TempWork "OyunOncesiUpdateStub.cs"
    @"
using System;
using System.Diagnostics;
using System.IO;
class UpdateStub {
    static void Main() {
        string dir = AppDomain.CurrentDomain.BaseDirectory;
        if (File.Exists(Path.Combine(dir, "launch.txt")))
            Process.Start(Path.Combine(dir, "app-1.0.0", "OyunOncesiSquirrelApp.exe"));
    }
}
"@ | Set-Content -Path $updateCs -Encoding UTF8
    & $Csc /nologo /target:winexe "/out:$(Join-Path $squirrelDir 'Update.exe')" $updateCs
    if ($LASTEXITCODE -ne 0) { throw "Update stub build failed" }

    # 4c. Launch-critical dummy copies (EADesktop.exe & steamapps game exe - tests K4 live!)
    $eaExe = Join-Path $TempWork "EADesktop.exe"
    Copy-Item $dummyExe $eaExe -Force
    $steamGameDir = Join-Path $TempWork "steamapps\common\TestGame"
    New-Item -ItemType Directory -Force -Path $steamGameDir | Out-Null
    $steamGameExe = Join-Path $steamGameDir "OyunOncesiSteamGame.exe"
    Copy-Item $dummyExe $steamGameExe -Force

    # 5. Copy latest PrePlay.exe into temp dir for assembly loading
    Copy-Item (Join-Path $ProjDir "out\PrePlay.exe") (Join-Path $TempWork "PrePlay.exe") -Force

    # 6. Build verification harness
    $testCs = Join-Path $ProjDir "tests\VerifySuite.cs"
    $testExe = Join-Path $TempWork "VerifySuite.exe"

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

    & $testExe $dummyExe $pathExeA $pathExeB $unsavedExe $flushExe $flushMarker $trayExe $trayMarker $eaExe $steamGameExe $promptExe $squirrelExe
    if ($LASTEXITCODE -ne 0) { throw "Verification suite failed" }
}
finally {
    if (Test-Path $TempWork) {
        Remove-Item -Path $TempWork -Recurse -Force -ErrorAction SilentlyContinue
    }
    if ($ElevatedDummyDir -and (Test-Path $ElevatedDummyDir)) {
        Remove-Item -Path $ElevatedDummyDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}
