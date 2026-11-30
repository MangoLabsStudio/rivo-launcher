$ErrorActionPreference = "Stop"
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$assets = Join-Path $root "assets"
New-Item -ItemType Directory -Force -Path $assets | Out-Null

Add-Type -AssemblyName System.Drawing
$brandPath = Join-Path $assets "brand-orbit.png"
if (-not (Test-Path -LiteralPath $brandPath)) {
    throw "Missing brand asset: $brandPath"
}
$brandImage = [System.Drawing.Image]::FromFile($brandPath)

function New-IconBitmap([int]$size) {
    $bitmap = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    try {
        $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $graphics.Clear([System.Drawing.Color]::Transparent)

        $pad = [Math]::Max(1, [int]($size * 0.055))
        $rect = New-Object System.Drawing.Rectangle($pad, $pad, ($size - 2 * $pad), ($size - 2 * $pad))
        $path = New-Object System.Drawing.Drawing2D.GraphicsPath
        $radius = [Math]::Max(2, [int]($size * 0.2))
        $diameter = $radius * 2
        $arc = New-Object System.Drawing.Rectangle($rect.X, $rect.Y, $diameter, $diameter)
        $path.AddArc($arc, 180, 90)
        $arc.X = $rect.Right - $diameter
        $path.AddArc($arc, 270, 90)
        $arc.Y = $rect.Bottom - $diameter
        $path.AddArc($arc, 0, 90)
        $arc.X = $rect.X
        $path.AddArc($arc, 90, 90)
        $path.CloseFigure()

        $background = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(10, 12, 16))
        $graphics.FillPath($background, $path)

        $innerPad = [Math]::Max(1, [int]($size * 0.105))
        $innerX = [int]($rect.X + $innerPad)
        $innerY = [int]($rect.Y + $innerPad)
        $innerWidth = [int]($rect.Width - 2 * $innerPad)
        $innerHeight = [int]($rect.Height - 2 * $innerPad)
        $innerRect = New-Object System.Drawing.Rectangle -ArgumentList @($innerX, $innerY, $innerWidth, $innerHeight)
        $innerRadius = [Math]::Max(2, [int]($size * 0.14))
        $innerDiameter = $innerRadius * 2
        $innerPath = New-Object System.Drawing.Drawing2D.GraphicsPath
        $innerArc = New-Object System.Drawing.Rectangle($innerRect.X, $innerRect.Y, $innerDiameter, $innerDiameter)
        $innerPath.AddArc($innerArc, 180, 90)
        $innerArc.X = $innerRect.Right - $innerDiameter
        $innerPath.AddArc($innerArc, 270, 90)
        $innerArc.Y = $innerRect.Bottom - $innerDiameter
        $innerPath.AddArc($innerArc, 0, 90)
        $innerArc.X = $innerRect.X
        $innerPath.AddArc($innerArc, 90, 90)
        $innerPath.CloseFigure()

        $white = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White)
        $graphics.FillPath($white, $innerPath)
        $graphics.SetClip($innerPath)
        $graphics.DrawImage($brandImage, $innerRect)
        $graphics.ResetClip()

        $ringPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(95, 255, 255, 255), [Math]::Max(1, $size * 0.012))
        $graphics.DrawPath($ringPen, $innerPath)

        $background.Dispose()
        $white.Dispose()
        $ringPen.Dispose()
        $innerPath.Dispose()
        $path.Dispose()
        return $bitmap
    }
    finally {
        $graphics.Dispose()
    }
}

$sizes = @(16, 24, 32, 48, 64, 128, 256)
$images = @()
foreach ($size in $sizes) {
    $bitmap = New-IconBitmap $size
    $stream = New-Object System.IO.MemoryStream
    $bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
    $images += ,@($size, $stream.ToArray(), $bitmap)
    $stream.Dispose()
}

$iconPath = Join-Path $assets "app.ico"
$file = [System.IO.File]::Open($iconPath, [System.IO.FileMode]::Create)
$writer = New-Object System.IO.BinaryWriter($file)
try {
    $writer.Write([UInt16]0)
    $writer.Write([UInt16]1)
    $writer.Write([UInt16]$images.Count)
    $offset = 6 + 16 * $images.Count
    foreach ($image in $images) {
        $size = [int]$image[0]
        $bytes = [byte[]]$image[1]
        $writer.Write([byte]$(if ($size -ge 256) { 0 } else { $size }))
        $writer.Write([byte]$(if ($size -ge 256) { 0 } else { $size }))
        $writer.Write([byte]0)
        $writer.Write([byte]0)
        $writer.Write([UInt16]1)
        $writer.Write([UInt16]32)
        $writer.Write([UInt32]$bytes.Length)
        $writer.Write([UInt32]$offset)
        $offset += $bytes.Length
    }
    foreach ($image in $images) {
        $writer.Write([byte[]]$image[1])
    }
}
finally {
    $writer.Dispose()
    $file.Dispose()
    foreach ($image in $images) {
        ([System.Drawing.Bitmap]$image[2]).Dispose()
    }
}

$preview = New-IconBitmap 256
$preview.Save((Join-Path $assets "app-icon.png"), [System.Drawing.Imaging.ImageFormat]::Png)
$preview.Dispose()
$brandImage.Dispose()
Write-Host "Generated $iconPath"

