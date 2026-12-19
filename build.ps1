$ErrorActionPreference = "Stop"

$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$SrcDir = Join-Path $Root "src"
$AssetsDir = Join-Path $Root "assets"
$IconPath = Join-Path $AssetsDir "app.ico"
$OutDir = Join-Path $Root "out"
$OutExe = Join-Path $OutDir "PrePlay.exe"
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

New-Item -ItemType Directory -Force -Path $AssetsDir | Out-Null

# 1. Generate crisp multi-resolution ICO file (PNG-compressed 16/32/48/256px)
Add-Type -AssemblyName System.Drawing

function New-IconPngBytes([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)

    $pad = [float]($size * 0.05)
    $w = [float]($size - $pad * 2)
    $r = [float]($size * 0.22)
    $d = $r * 2

    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc($pad, $pad, $d, $d, 180, 90)
    $path.AddArc($pad + $w - $d, $pad, $d, $d, 270, 90)
    $path.AddArc($pad + $w - $d, $pad + $w - $d, $d, $d, 0, 90)
    $path.AddArc($pad, $pad + $w - $d, $d, $d, 90, 90)
    $path.CloseFigure()

    $rect = New-Object System.Drawing.RectangleF(0, 0, $size, $size)
    $c1 = [System.Drawing.Color]::FromArgb(99, 102, 241)
    $c2 = [System.Drawing.Color]::FromArgb(139, 92, 246)
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect, $c1, $c2, 45.0)
    $g.FillPath($brush, $path)

    $s = [float]$size / 32.0
    $pts = @(
        (New-Object System.Drawing.PointF((18.5 * $s), (5.5 * $s))),
        (New-Object System.Drawing.PointF((9.5 * $s), (17.5 * $s))),
        (New-Object System.Drawing.PointF((15.5 * $s), (17.5 * $s))),
        (New-Object System.Drawing.PointF((13.5 * $s), (26.5 * $s))),
        (New-Object System.Drawing.PointF((22.5 * $s), (14.5 * $s))),
        (New-Object System.Drawing.PointF((16.5 * $s), (14.5 * $s)))
    )
    $white = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White)
    $g.FillPolygon($white, $pts)

    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bytes = $ms.ToArray()

    $ms.Dispose()
    $white.Dispose()
    $brush.Dispose()
    $path.Dispose()
    $g.Dispose()
    $bmp.Dispose()
    return ,$bytes
}

$sizes = @(16, 32, 48, 256)
$images = @()
foreach ($sz in $sizes) {
    $images += ,@($sz, (New-IconPngBytes $sz))
}

$icoStream = New-Object System.IO.FileStream($IconPath, [System.IO.FileMode]::Create)
$bw = New-Object System.IO.BinaryWriter($icoStream)
$bw.Write([UInt16]0)
$bw.Write([UInt16]1)
$bw.Write([UInt16]$images.Count)

$offset = 6 + (16 * $images.Count)
foreach ($entry in $images) {
    $sz = $entry[0]
    $data = $entry[1]
    $bSz = if ($sz -ge 256) { [byte]0 } else { [byte]$sz }
    $bw.Write($bSz)
    $bw.Write($bSz)
    $bw.Write([byte]0)
    $bw.Write([byte]0)
    $bw.Write([UInt16]1)
    $bw.Write([UInt16]32)
    $bw.Write([UInt32]$data.Length)
    $bw.Write([UInt32]$offset)
    $offset += $data.Length
}
foreach ($entry in $images) {
    $bw.Write([byte[]]$entry[1])
}
$bw.Close()
$icoStream.Close()

# 2. Locate .NET Framework 4.x csc.exe using $env:WINDIR
$WinDir = if ($env:WINDIR) { $env:WINDIR } else { "C:\Windows" }
$FwDir = Join-Path $WinDir "Microsoft.NET\Framework64\v4.0.30319"
if (-not (Test-Path (Join-Path $FwDir "csc.exe"))) {
    $FwDir = Join-Path $WinDir "Microsoft.NET\Framework\v4.0.30319"
}
$Csc = Join-Path $FwDir "csc.exe"
if (-not (Test-Path $Csc)) {
    throw ".NET Framework 4.x derleyicisi (csc.exe) bulunamadi: $Csc"
}
$WpfDir = Join-Path $FwDir "WPF"

$sources = Get-ChildItem -Path $SrcDir -Filter "*.cs" | Sort-Object Name | ForEach-Object { $_.FullName }

$argsList = @(
    "/nologo",
    "/target:winexe",
    "/platform:anycpu",
    "/optimize+",
    "/codepage:65001",
    "/utf8output",
    "/out:$OutExe",
    "/win32icon:$IconPath",
    "/win32manifest:$(Join-Path $SrcDir 'app.manifest')",
    "/r:$WpfDir\PresentationFramework.dll",
    "/r:$WpfDir\PresentationCore.dll",
    "/r:$WpfDir\WindowsBase.dll",
    "/r:$FwDir\System.Xaml.dll",
    "/r:$FwDir\System.Windows.Forms.dll",
    "/r:$FwDir\System.Drawing.dll",
    "/r:$FwDir\System.Web.Extensions.dll",
    "/r:$FwDir\System.Management.dll",
    "/r:$FwDir\System.Core.dll"
) + $sources

Write-Host "Derleniyor: $OutExe"
& $Csc @argsList
if ($LASTEXITCODE -ne 0) {
    throw "Derleme basarisiz oldu (kod: $LASTEXITCODE)."
}

$fi = Get-Item $OutExe
Write-Host ("Basarili! {0} ({1:0.0} KB)" -f $fi.FullName, ($fi.Length / 1024.0))
