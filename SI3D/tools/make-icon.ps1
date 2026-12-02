# Generates assets/icons/si3d.ico — the SI3D app icon.
# Pure GDI+ drawing, no external tools required.
#
#   .\tools\make-icon.ps1

[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$root = Split-Path $PSScriptRoot -Parent
$iconDir = Join-Path $root 'assets\icons'
New-Item -ItemType Directory -Force -Path $iconDir | Out-Null

$sizes = 16, 24, 32, 48, 64, 128, 256

function New-IconBitmap([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)

    $s = $size / 256.0

    # Rounded dark plate.
    $pad = 6.0 * $s
    $rect = New-Object System.Drawing.RectangleF $pad, $pad, ($size - 2 * $pad), ($size - 2 * $pad)
    $radius = 52.0 * $s
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $radius
    $path.AddArc($rect.X, $rect.Y, $d, $d, 180, 90)
    $path.AddArc($rect.Right - $d, $rect.Y, $d, $d, 270, 90)
    $path.AddArc($rect.Right - $d, $rect.Bottom - $d, $d, $d, 0, 90)
    $path.AddArc($rect.X, $rect.Bottom - $d, $d, $d, 90, 90)
    $path.CloseFigure()

    $plate = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        $rect,
        [System.Drawing.Color]::FromArgb(255, 0x25, 0x29, 0x30),
        [System.Drawing.Color]::FromArgb(255, 0x14, 0x16, 0x19),
        90.0)
    $g.FillPath($plate, $path)

    # Wireframe cube (isometric-ish) in accent blue.
    $cx = $size / 2.0
    $cy = $size / 2.0
    $r = 74.0 * $s
    $h = $r * 0.5

    $top    = New-Object System.Drawing.PointF $cx, ($cy - $r)
    $left   = New-Object System.Drawing.PointF ($cx - $r), ($cy - $h)
    $right  = New-Object System.Drawing.PointF ($cx + $r), ($cy - $h)
    $center = New-Object System.Drawing.PointF $cx, $cy
    $bLeft  = New-Object System.Drawing.PointF ($cx - $r), ($cy + $h)
    $bRight = New-Object System.Drawing.PointF ($cx + $r), ($cy + $h)
    $bottom = New-Object System.Drawing.PointF $cx, ($cy + $r)

    $penWidth = [Math]::Max(1.2, 9.0 * $s)
    $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(255, 0x4C, 0x9A, 0xFF)), $penWidth
    $pen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round

    $topFace = [System.Drawing.PointF[]]@($top, $right, $center, $left)
    $g.DrawPolygon($pen, $topFace)

    $penDim = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(255, 0x2E, 0x62, 0xA8)), $penWidth
    $penDim.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    $g.DrawLine($penDim, $left, $bLeft)
    $g.DrawLine($penDim, $right, $bRight)
    $g.DrawLine($penDim, $center, $bottom)
    $g.DrawLine($penDim, $bLeft, $bottom)
    $g.DrawLine($penDim, $bRight, $bottom)

    $penDim.Dispose()
    $pen.Dispose()
    $plate.Dispose()
    $path.Dispose()
    $g.Dispose()
    return $bmp
}

# Build PNG-compressed frames, then wrap them in a single .ico container.
$frames = @()
foreach ($size in $sizes) {
    $bmp = New-IconBitmap $size
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $frames += @{ Size = $size; Data = $ms.ToArray() }
    $ms.Dispose()
    $bmp.Dispose()
}

$outPath = Join-Path $iconDir 'si3d.ico'
$fs = [System.IO.File]::Create($outPath)
$bw = New-Object System.IO.BinaryWriter $fs

# ICONDIR
$bw.Write([UInt16]0)             # reserved
$bw.Write([UInt16]1)             # type = icon
$bw.Write([UInt16]$frames.Count) # image count

$offset = 6 + 16 * $frames.Count
foreach ($f in $frames) {
    $dim = if ($f.Size -ge 256) { 0 } else { $f.Size }
    $bw.Write([Byte]$dim)        # width
    $bw.Write([Byte]$dim)        # height
    $bw.Write([Byte]0)           # palette count
    $bw.Write([Byte]0)           # reserved
    $bw.Write([UInt16]1)         # color planes
    $bw.Write([UInt16]32)        # bits per pixel
    $bw.Write([UInt32]$f.Data.Length)
    $bw.Write([UInt32]$offset)
    $offset += $f.Data.Length
}

foreach ($f in $frames) {
    $bw.Write($f.Data)
}

$bw.Flush()
$bw.Dispose()
$fs.Dispose()

Write-Host "Wrote $outPath" -ForegroundColor Green
