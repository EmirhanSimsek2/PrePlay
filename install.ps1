$ErrorActionPreference = "Stop"

$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$OutExe = Join-Path $Root "out\PrePlay.exe"
$BuildScript = Join-Path $Root "build.ps1"
$InstallDir = Join-Path $env:LOCALAPPDATA "Programs\PrePlay"
$InstallExe = Join-Path $InstallDir "PrePlay.exe"
$StartMenuDir = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs"
$StartMenuShortcut = Join-Path $StartMenuDir "PrePlay.lnk"

$running = Get-Process -Name "PrePlay" -ErrorAction SilentlyContinue
if ($running) {
    Write-Warning "PrePlay is running. Close it normally, then run install.ps1 again. No files were copied."
    foreach ($process in $running) {
        Write-Host ("Running process: PID {0} ({1})" -f $process.Id, $process.Path)
    }
    exit 1
}

$needsBuild = -not (Test-Path -LiteralPath $OutExe -PathType Leaf)
if (-not $needsBuild) {
    $outputTime = (Get-Item -LiteralPath $OutExe).LastWriteTimeUtc
    $buildInputs = @((Get-Item -LiteralPath $BuildScript), (Get-Item -LiteralPath (Join-Path $Root "src\app.manifest")))
    $buildInputs += Get-ChildItem -Path (Join-Path $Root "src") -Filter "*.cs"
    $needsBuild = @($buildInputs | Where-Object { $_.LastWriteTimeUtc -gt $outputTime }).Count -gt 0
}

if ($needsBuild) {
    Write-Host "Building PrePlay..."
    & $BuildScript
    if ($LASTEXITCODE -ne 0) {
        throw "build.ps1 failed with exit code $LASTEXITCODE."
    }
}

if (-not (Test-Path -LiteralPath $OutExe -PathType Leaf)) {
    throw "Build output was not found: $OutExe"
}

New-Item -ItemType Directory -Force -Path $InstallDir | Out-Null
Copy-Item -LiteralPath $OutExe -Destination $InstallExe -Force

New-Item -ItemType Directory -Force -Path $StartMenuDir | Out-Null
$shell = New-Object -ComObject WScript.Shell
$startShortcut = $shell.CreateShortcut($StartMenuShortcut)
$startShortcut.TargetPath = $InstallExe
$startShortcut.WorkingDirectory = $InstallDir
$startShortcut.IconLocation = "$InstallExe,0"
$startShortcut.Save()

$desktopDir = [Environment]::GetFolderPath("Desktop")
$desktopShortcuts = Get-ChildItem -LiteralPath $desktopDir -Filter "*.lnk" -Recurse -File
# Older versions kept the executable in the repository root
$legacyTarget = [IO.Path]::GetFullPath((Join-Path $Root "PrePlay.exe"))
$outputSuffix = "\out\PrePlay.exe"
$changedShortcuts = @()

foreach ($file in $desktopShortcuts) {
    $shortcut = $shell.CreateShortcut($file.FullName)
    if ([string]::IsNullOrWhiteSpace($shortcut.TargetPath)) {
        continue
    }

    try {
        $target = [IO.Path]::GetFullPath($shortcut.TargetPath)
    }
    catch {
        Write-Warning ("Skipped shortcut with an invalid target: {0}" -f $file.FullName)
        continue
    }
    $isLegacyTarget = [string]::Equals($target, $legacyTarget, [StringComparison]::OrdinalIgnoreCase)
    $isBuildOutputTarget = $target.EndsWith($outputSuffix, [StringComparison]::OrdinalIgnoreCase)
    if ($isLegacyTarget -or $isBuildOutputTarget) {
        $shortcut.TargetPath = $InstallExe
        $shortcut.WorkingDirectory = $InstallDir
        $shortcut.IconLocation = "$InstallExe,0"
        $shortcut.Save()
        $changedShortcuts += $file.FullName
    }
}

Write-Host "Installed: $InstallExe"
Write-Host "Start menu shortcut: $StartMenuShortcut"
if ($changedShortcuts.Count -eq 0) {
    Write-Host "Updated desktop shortcuts: none"
}
else {
    Write-Host "Updated desktop shortcuts:"
    foreach ($shortcutPath in $changedShortcuts) {
        Write-Host "  $shortcutPath"
    }
}
