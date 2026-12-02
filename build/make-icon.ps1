# Renders the VoiceSync X logo (rounded tile + waveform) to assets/voicesyncx.ico and PNGs.
# Run once after changing the design: powershell -File build/make-icon.ps1
param([string]$OutDir = (Join-Path $PSScriptRoot "..\assets"))
Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = "Stop"
New-Item -ItemType Directory -Force $OutDir | Out-Null

function New-Logo([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    $r = [single]($size * 0.22)
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $w = [single]($size - 1)
    $path.AddArc(0, 0, 2 * $r, 2 * $r, 180, 90)
    $path.AddArc($w - 2 * $r, 0, 2 * $r, 2 * $r, 270, 90)
    $path.AddArc($w - 2 * $r, $w - 2 * $r, 2 * $r, 2 * $r, 0, 90)
    $path.AddArc(0, $w - 2 * $r, 2 * $r, 2 * $r, 90, 90)
    $path.CloseFigure()
    $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 24, 26, 32))), $path)

    # Waveform: five rounded bars, centre bars in the accent colour.
    $heights = @(0.28, 0.52, 0.74, 0.52, 0.28)
    $colors = @(
        [System.Drawing.Color]::FromArgb(255, 236, 237, 239),
        [System.Drawing.Color]::FromArgb(255, 110, 139, 255),
        [System.Drawing.Color]::FromArgb(255, 110, 139, 255),
        [System.Drawing.Color]::FromArgb(255, 110, 139, 255),
        [System.Drawing.Color]::FromArgb(255, 236, 237, 239))
    $barW = [single]($size * 0.095)
    $gap = [single]($size * 0.055)
    $total = 5 * $barW + 4 * $gap
    $x0 = ($size - $total) / 2
    for ($i = 0; $i -lt 5; $i++) {
        $h = [single]($size * $heights[$i])
        $x = [single]($x0 + $i * ($barW + $gap))
        $y = [single](($size - $h) / 2)
        $bar = New-Object System.Drawing.Drawing2D.GraphicsPath
        $br = $barW / 2
        $bar.AddArc($x, $y, $barW, $barW, 180, 180)
        $bar.AddArc($x, $y + $h - $barW, $barW, $barW, 0, 180)
        $bar.CloseFigure()
        $g.FillPath((New-Object System.Drawing.SolidBrush $colors[$i]), $bar)
    }
    $g.Dispose()
    return $bmp
}

$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
$pngs = @()
foreach ($s in $sizes) {
    $bmp = New-Logo $s
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngs += , $ms.ToArray()
    if ($s -in 64, 256) { $bmp.Save((Join-Path $OutDir "logo-$s.png"), [System.Drawing.Imaging.ImageFormat]::Png) }
    $bmp.Dispose()
}

# ICO container with PNG-compressed images (Vista+).
$ico = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter $ico
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $len = $pngs[$i].Length
    $bw.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
    $bw.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
    $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32)
    $bw.Write([uint32]$len); $bw.Write([uint32]$offset)
    $offset += $len
}
foreach ($p in $pngs) { $bw.Write($p) }
$bw.Flush()
[System.IO.File]::WriteAllBytes((Join-Path $OutDir "voicesyncx.ico"), $ico.ToArray())
Write-Host "Icon written to $OutDir"
