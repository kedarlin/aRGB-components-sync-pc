# Draws the app icon (a rainbow ARGB fan ring on a dark tile) and saves it as a multi-size .ico.
# Run from anywhere: powershell -NoProfile -File build/make-icon.ps1
param([string]$Out = (Join-Path $PSScriptRoot '..\src\ArgbSync.App\Assets\app.ico'))

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

function New-IconPng([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::Transparent)

    # Rounded dark tile
    $r = [Math]::Max(2, $size * 0.22)
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc(0, 0, $r, $r, 180, 90)
    $path.AddArc($size - $r - 1, 0, $r, $r, 270, 90)
    $path.AddArc($size - $r - 1, $size - $r - 1, $r, $r, 0, 90)
    $path.AddArc(0, $size - $r - 1, $r, $r, 90, 90)
    $path.CloseFigure()
    $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 24, 24, 30))), $path)

    # Fan ring: 12 hue segments
    $ringWidth = $size * 0.14
    $inset = $size * 0.17
    $box = New-Object System.Drawing.RectangleF ($inset, $inset, ($size - 2 * $inset), ($size - 2 * $inset))
    $segments = 12
    for ($i = 0; $i -lt $segments; $i++) {
        $hue = $i * 360 / $segments
        $color = ConvertFrom-Hsv $hue
        $pen = New-Object System.Drawing.Pen $color, $ringWidth
        $g.DrawArc($pen, $box, ($i * 360 / $segments) - 90, (360 / $segments) + 0.8)
        $pen.Dispose()
    }

    # Hub with three blades
    $hub = $size * 0.16
    $c = $size / 2
    $bladeBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 235, 235, 242))
    if ($size -ge 32) {
        for ($b = 0; $b -lt 3; $b++) {
            $state = $g.Save()
            $g.TranslateTransform($c, $c)
            $g.RotateTransform($b * 120)
            $g.FillEllipse($bladeBrush, -$size * 0.07, -$size * 0.27, $size * 0.14, $size * 0.24)
            $g.Restore($state)
        }
    }
    $g.FillEllipse($bladeBrush, $c - $hub / 2, $c - $hub / 2, $hub, $hub)

    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    return , $ms.ToArray()
}

function ConvertFrom-Hsv([double]$h) {
    $x = 1 - [Math]::Abs((($h / 60) % 2) - 1)
    $rgb = switch ([int][Math]::Floor($h / 60) % 6) {
        0 { 1, $x, 0 } 1 { $x, 1, 0 } 2 { 0, 1, $x } 3 { 0, $x, 1 } 4 { $x, 0, 1 } default { 1, 0, $x }
    }
    [System.Drawing.Color]::FromArgb(255, [int]($rgb[0] * 255), [int]($rgb[1] * 255), [int]($rgb[2] * 255))
}

# ICO container holding PNG images, one per size
$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$images = foreach ($s in $sizes) { , (New-IconPng $s) }
New-Item -ItemType Directory -Force (Split-Path $Out) | Out-Null
$fs = [System.IO.File]::Create($Out)
$w = New-Object System.IO.BinaryWriter $fs
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]
    $dim = if ($s -ge 256) { 0 } else { $s }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$images[$i].Length); $w.Write([uint32]$offset)
    $offset += $images[$i].Length
}
foreach ($img in $images) { $w.Write($img) }
$w.Close()
Write-Host "Wrote $Out"
