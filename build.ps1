$ErrorActionPreference = "Stop"
$ProjectRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$AssetsDir = Join-Path $ProjectRoot "assets"
if (-not (Test-Path $AssetsDir)) {
    New-Item -ItemType Directory -Path $AssetsDir -Force | Out-Null
}

# 1. Generate a crisp 256x256 PNG-backed .ico file for SequoiaDock.exe
Add-Type -AssemblyName System.Drawing
$IcoPath = Join-Path $AssetsDir "SequoiaDock.ico"

$bmp = New-Object System.Drawing.Bitmap(256, 256, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic

# Rounded squircle background
$path = New-Object System.Drawing.Drawing2D.GraphicsPath
$r = 54
$x = 20; $y = 20; $w = 216; $h = 216
$path.AddArc($x, $y, $r*2, $r*2, 180, 90)
$path.AddArc($x + $w - $r*2, $y, $r*2, $r*2, 270, 90)
$path.AddArc($x + $w - $r*2, $y + $h - $r*2, $r*2, $r*2, 0, 90)
$path.AddArc($x, $y + $h - $r*2, $r*2, $r*2, 90, 90)
$path.CloseFigure()

$grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
    (New-Object System.Drawing.Rectangle(20, 20, 216, 216)),
    [System.Drawing.Color]::FromArgb(255, 36, 42, 58),
    [System.Drawing.Color]::FromArgb(255, 18, 20, 28),
    90.0
)
$g.FillPath($grad, $path)

$rimPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(90, 255, 255, 255), 3.0)
$g.DrawPath($rimPen, $path)

# Draw stylized floating macOS Dock pill + 3 glowing app chiclet icons inside
$pillPath = New-Object System.Drawing.Drawing2D.GraphicsPath
$pillPath.AddArc(44, 152, 44, 44, 90, 180)
$pillPath.AddArc(168, 152, 44, 44, 270, 180)
$pillPath.CloseFigure()
$pillBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(120, 255, 255, 255))
$g.FillPath($pillBrush, $pillPath)

$b1 = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 10, 132, 255))
$b2 = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 94, 92, 230))
$b3 = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 52, 199, 89))
$g.FillEllipse($b1, 58, 118, 38, 38)
$g.FillEllipse($b2, 105, 98, 46, 46)
$g.FillEllipse($b3, 160, 118, 38, 38)

$g.Dispose()

# Encode PNG inside ICO container
$pngMs = New-Object System.IO.MemoryStream
$bmp.Save($pngMs, [System.Drawing.Imaging.ImageFormat]::Png)
$pngBytes = $pngMs.ToArray()
$pngMs.Dispose()
$bmp.Dispose()

$icoFs = [System.IO.File]::Create($IcoPath)
$bw = New-Object System.IO.BinaryWriter($icoFs)
$bw.Write([UInt16]0)       # Reserved
$bw.Write([UInt16]1)       # Type 1 = ICO
$bw.Write([UInt16]1)       # 1 image
$bw.Write([byte]0)         # Width 0 = 256
$bw.Write([byte]0)         # Height 0 = 256
$bw.Write([byte]0)         # Palette
$bw.Write([byte]0)         # Reserved
$bw.Write([UInt16]1)       # Color planes
$bw.Write([UInt16]32)      # 32 bpp
$bw.Write([UInt32]$pngBytes.Length)
$bw.Write([UInt32]22)      # Offset = 6 + 16
$bw.Write($pngBytes)
$bw.Flush()
$bw.Close()

# 2. Compile SequoiaDock.exe using built-in .NET Framework 4.8 WPF compiler
$FwDir = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$WpfDir = Join-Path $FwDir "WPF"
$Csc = Join-Path $FwDir "csc.exe"
$OutExe = Join-Path $ProjectRoot "SequoiaDock.exe"
$SrcFiles = Get-ChildItem (Join-Path $ProjectRoot "src\*.cs") | ForEach-Object { $_.FullName }

$Refs = @(
    "/r:System.dll",
    "/r:System.Core.dll",
    "/r:System.Drawing.dll",
    "/r:System.Management.dll",
    "/r:System.Xml.dll",
    "/r:System.Xml.Linq.dll",
    "/r:System.Xaml.dll",
    "/r:$(Join-Path $WpfDir 'WindowsBase.dll')",
    "/r:$(Join-Path $WpfDir 'PresentationCore.dll')",
    "/r:$(Join-Path $WpfDir 'PresentationFramework.dll')"
)

$ArgsList = @(
    "/nologo",
    "/target:winexe",
    "/optimize+",
    "/platform:x64",
    "/win32icon:$IcoPath",
    "/out:$OutExe"
) + $Refs + $SrcFiles

& $Csc @ArgsList
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}

Write-Host "Build succeeded: $OutExe ($((Get-Item $OutExe).Length) bytes)"
