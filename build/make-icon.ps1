# Renders the VoiceSync X mark to assets/voicesyncx.ico and PNGs.
# Identity 1.2: ink tile, an "X" built from two rounded strokes (mint + off-white), with three
# short sample ticks on the mint stroke that read as a waveform.
# Run after changing the design: powershell -File build/make-icon.ps1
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

    # Tile
    $r = [single]($size * 0.24)
    $w = [single]($size - 1)
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc(0, 0, 2 * $r, 2 * $r, 180, 90)
    $path.AddArc($w - 2 * $r, 0, 2 * $r, 2 * $r, 270, 90)
    $path.AddArc($w - 2 * $r, $w - 2 * $r, 2 * $r, 2 * $r, 0, 90)
    $path.AddArc(0, $w - 2 * $r, 2 * $r, 2 * $r, 90, 90)
    $path.CloseFigure()
    $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 17, 20, 24))), $path)

    $mint = [System.Drawing.Color]::FromArgb(255, 94, 200, 168)
    $white = [System.Drawing.Color]::FromArgb(255, 236, 238, 240)
    $stroke = [single]([Math]::Max(1.6, $size * 0.13))
    $a = [single]($size * 0.30); $b = [single]($size * 0.70)

    # Off-white stroke (top-left to bottom-right)
    $pw = New-Object System.Drawing.Pen $white, $stroke
    $pw.StartCap = [System.Drawing.Drawing2D.LineCap]::Round; $pw.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawLine($pw, $a, $a, $b, $b)

    # Gap around the crossing so the mint stroke reads as "in front"
    $gap = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(255, 17, 20, 24)), ([single]($stroke * 1.9))
    $gap.StartCap = [System.Drawing.Drawing2D.LineCap]::Flat; $gap.EndCap = [System.Drawing.Drawing2D.LineCap]::Flat
    $c = [single]($size * 0.5); $d = [single]($size * 0.075)
    $g.DrawLine($gap, $c + $d, $c - $d, $c - $d, $c + $d)

    # Mint stroke (top-right to bottom-left)
    $pm = New-Object System.Drawing.Pen $mint, $stroke
    $pm.StartCap = [System.Drawing.Drawing2D.LineCap]::Round; $pm.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawLine($pm, $b, $a, $a, $b)

    # Sample ticks (only where they stay legible)
    if ($size -ge 32) {
        $tick = New-Object System.Drawing.SolidBrush $mint
        $t = [single]($size * 0.055)
        foreach ($f in 0.14, 0.86) {
            $x = [single]($size * $f); $y = [single]($size * 0.5)
            $g.FillEllipse($tick, $x - $t, $y - $t, 2 * $t, 2 * $t)
        }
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
