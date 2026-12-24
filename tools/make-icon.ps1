# Draws app.ico: three stacked tiers of tiles (the dock). Run again after changing the design.
Add-Type -AssemblyName System.Drawing
$out = Join-Path (Split-Path $PSScriptRoot) 'app.ico'
$sizes = 16, 24, 32, 48, 64, 128, 256
$images = @()
foreach ($s in $sizes) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $u = $s / 32.0
    function Fill-Round($color, $x, $y, $w, $h, $r) {
        $p = New-Object System.Drawing.Drawing2D.GraphicsPath
        $d = 2 * $r * $u; $x *= $u; $y *= $u; $w *= $u; $h *= $u
        $p.AddArc($x, $y, $d, $d, 180, 90); $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
        $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90); $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
        $p.CloseFigure()
        $b = New-Object System.Drawing.SolidBrush ([System.Drawing.ColorTranslator]::FromHtml($color))
        $g.FillPath($b, $p); $b.Dispose(); $p.Dispose()
    }
    Fill-Round '#0F2440' 0 0 32 32 7
    $colors = '#FFB020', '#2FD07A', '#2A9DFF'
    for ($row = 0; $row -lt 3; $row++) {
        for ($i = 0; $i -lt 3; $i++) { Fill-Round $colors[$row] (4 + 8.5 * $i) (4 + 8.5 * $row) 7 7 1.6 }
    }
    $g.Dispose()
    $m = New-Object System.IO.MemoryStream
    $bmp.Save($m, [System.Drawing.Imaging.ImageFormat]::Png)
    $images += , $m.ToArray()
    $bmp.Dispose()
}
# An .ico file is a small directory followed by the PNG images.
$w = New-Object System.IO.BinaryWriter ([System.IO.File]::Create($out))
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $b = [byte]($sizes[$i] % 256)
    $w.Write($b); $w.Write($b); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$images[$i].Length); $w.Write([uint32]$offset)
    $offset += $images[$i].Length
}
foreach ($img in $images) { $w.Write($img) }
$w.Close()
Write-Output "Wrote $out"
