$ErrorActionPreference = "Stop"

$InstallDir = Join-Path $env:LOCALAPPDATA "Programs\PrePlay"
$StartMenuShortcut = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\PrePlay.lnk"

$running = Get-Process -Name "PrePlay" -ErrorAction SilentlyContinue
if ($running) {
    Write-Warning "PrePlay is running. Close it normally, then run uninstall.ps1 again. Nothing was removed."
    foreach ($process in $running) {
        Write-Host ("Running process: PID {0}" -f $process.Id)
    }
    exit 1
}

$resolvedInstallDir = [IO.Path]::GetFullPath($InstallDir)
$settingsDir = [IO.Path]::GetFullPath((Join-Path $env:LOCALAPPDATA "PrePlay"))
$settingsDirPrefix = $settingsDir.TrimEnd([IO.Path]::DirectorySeparatorChar) +
    [IO.Path]::DirectorySeparatorChar
if ([string]::Equals($resolvedInstallDir, $settingsDir, [StringComparison]::OrdinalIgnoreCase) -or
    $resolvedInstallDir.StartsWith($settingsDirPrefix, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Refusing to remove the user data directory: $resolvedInstallDir"
}

if (Test-Path -LiteralPath $InstallDir) {
    Remove-Item -LiteralPath $InstallDir -Recurse -Force
    Write-Host "Removed installation folder: $InstallDir"
}
else {
    Write-Host "Installation folder not found: $InstallDir"
}

if (Test-Path -LiteralPath $StartMenuShortcut -PathType Leaf) {
    Remove-Item -LiteralPath $StartMenuShortcut -Force
    Write-Host "Removed Start menu shortcut: $StartMenuShortcut"
}
else {
    Write-Host "Start menu shortcut not found: $StartMenuShortcut"
}

Write-Host "User settings and session data under %LOCALAPPDATA%\PrePlay were not changed."
