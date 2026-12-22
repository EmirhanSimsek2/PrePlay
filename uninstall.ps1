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
$resolvedInstallExe = [IO.Path]::GetFullPath((Join-Path $InstallDir "PrePlay.exe"))
$settingsDir = [IO.Path]::GetFullPath((Join-Path $env:LOCALAPPDATA "PrePlay"))
$settingsDirPrefix = $settingsDir.TrimEnd([IO.Path]::DirectorySeparatorChar) +
    [IO.Path]::DirectorySeparatorChar
if ([string]::Equals($resolvedInstallDir, $settingsDir, [StringComparison]::OrdinalIgnoreCase) -or
    $resolvedInstallDir.StartsWith($settingsDirPrefix, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Refusing to remove the user data directory: $resolvedInstallDir"
}

$desktopDir = [Environment]::GetFolderPath("Desktop")
$shell = New-Object -ComObject WScript.Shell
$desktopShortcuts = @()
foreach ($file in (Get-ChildItem -LiteralPath $desktopDir -Filter "*.lnk" -Recurse -File)) {
    try {
        $shortcut = $shell.CreateShortcut($file.FullName)
        if ([string]::IsNullOrWhiteSpace($shortcut.TargetPath)) {
            continue
        }
        $target = [IO.Path]::GetFullPath($shortcut.TargetPath)
    }
    catch {
        Write-Warning ("Skipped shortcut with an invalid target: {0}" -f $file.FullName)
        continue
    }

    if ([string]::Equals($target, $resolvedInstallExe, [StringComparison]::OrdinalIgnoreCase)) {
        $desktopShortcuts += $file.FullName
    }
}

$runKey = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey(
    "Software\Microsoft\Windows\CurrentVersion\Run", $true)
if ($runKey) {
    try {
        $runValue = $runKey.GetValue("PrePlay", $null)
        if ($null -eq $runValue) {
            Write-Host 'Run startup value "PrePlay" not found.'
        }
        else {
            $runCommand = [Environment]::ExpandEnvironmentVariables([string]$runValue)
            $runTarget = $null
            if ($runCommand -match '^\s*"([^"]+)"(?:\s|$)') {
                $runTarget = $matches[1]
            }
            elseif ($runCommand -notmatch '\s') {
                $runTarget = $runCommand.Trim()
            }

            $removeRunValue = $false
            if (-not [string]::IsNullOrWhiteSpace($runTarget)) {
                try {
                    $resolvedRunTarget = [IO.Path]::GetFullPath($runTarget)
                    $removeRunValue = [string]::Equals(
                        $resolvedRunTarget, $resolvedInstallExe, [StringComparison]::OrdinalIgnoreCase)
                }
                catch {
                    $removeRunValue = $false
                }
            }

            if ($removeRunValue) {
                $runKey.DeleteValue("PrePlay", $false)
                Write-Host 'Removed Run startup value "PrePlay" because it pointed to the installed executable.'
            }
            else {
                Write-Host ('Kept Run startup value "PrePlay" because its target was not the installed executable: {0}' -f $runValue)
            }
        }
    }
    finally {
        $runKey.Close()
    }
}
else {
    Write-Host "Run startup key not found; no startup value was changed."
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

if ($desktopShortcuts.Count -gt 0) {
    Write-Warning "These desktop shortcuts will no longer work:"
    foreach ($shortcutPath in $desktopShortcuts) {
        Write-Host "  $shortcutPath"
    }
}
else {
    Write-Host "No desktop shortcuts target the installed executable."
}

Write-Host "User settings and session data under %LOCALAPPDATA%\PrePlay were not changed."
