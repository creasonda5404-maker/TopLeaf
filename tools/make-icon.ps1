# Draws the TopLeaf icon (original artwork: a sage leaf over a slim status-bar line on a near-black rounded square)
# and writes a multi-size .ico. Uses only System.Drawing, which ships with Windows.
param([Parameter(Mandatory)][string]$Out)
Add-Type -AssemblyName System.Drawing
$sizes = 16, 20, 24, 32, 48, 64, 256
$pngs = @()
function Col([string]$h) { [System.Drawing.ColorTranslator]::FromHtml($h) }
foreach ($s in $sizes) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::Transparent)
    $f = $s / 64.0
    # rounded square
    $r = 15 * $f; $x = 2 * $f; $w = 60 * $f
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $p.AddArc($x, $x, 2 * $r, 2 * $r, 180, 90); $p.AddArc($x + $w - 2 * $r, $x, 2 * $r, 2 * $r, 270, 90)
    $p.AddArc($x + $w - 2 * $r, $x + $w - 2 * $r, 2 * $r, 2 * $r, 0, 90); $p.AddArc($x, $x + $w - 2 * $r, 2 * $r, 2 * $r, 90, 90); $p.CloseFigure()
    $bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush((New-Object System.Drawing.PointF 0, 0), (New-Object System.Drawing.PointF 0, $s), (Col '#13241A'), (Col '#060A07'))
    $g.FillPath($bg, $p)
    # status-bar line with a centre gap (time on the left, icons on the right)
    $bar = New-Object System.Drawing.SolidBrush (Col '#5E7F63')
    $g.FillRectangle($bar, 10 * $f, 12 * $f, 13 * $f, [Math]::Max(1, 3 * $f))
    $g.FillRectangle($bar, 41 * $f, 12 * $f, 13 * $f, [Math]::Max(1, 3 * $f))
    $g.FillEllipse((New-Object System.Drawing.SolidBrush (Col '#0A0F0B')), 26 * $f, 9.5 * $f, 12 * $f, 8 * $f)
    # leaf
    $leaf = New-Object System.Drawing.Drawing2D.GraphicsPath
    $leaf.AddBezier(18 * $f, 52 * $f, 16 * $f, 34 * $f, 30 * $f, 22 * $f, 50 * $f, 22 * $f)
    $leaf.AddBezier(50 * $f, 22 * $f, 50 * $f, 42 * $f, 38 * $f, 54 * $f, 18 * $f, 52 * $f)
    $lb = New-Object System.Drawing.Drawing2D.LinearGradientBrush((New-Object System.Drawing.PointF 0, (20 * $f)), (New-Object System.Drawing.PointF 0, (54 * $f)), (Col '#C8E6BA'), (Col '#7FB57A'))
    $g.FillPath($lb, $leaf)
    if ($s -ge 24) {
        $vein = New-Object System.Drawing.Pen (Col '#2E5A39'), ([Math]::Max(1, 1.8 * $f))
        $vein.StartCap = 'Round'; $vein.EndCap = 'Round'
        $g.DrawBezier($vein, 20 * $f, 50 * $f, 28 * $f, 42 * $f, 36 * $f, 34 * $f, 45 * $f, 27 * $f)
    }
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngs += , $ms.ToArray()
    $bmp.Dispose()
}
$fs = [System.IO.File]::Create($Out)
$w = New-Object System.IO.BinaryWriter $fs
$w.Write([UInt16]0); $w.Write([UInt16]1); $w.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $sz = $sizes[$i]; $dim = if ($sz -ge 256) { 0 } else { $sz }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([UInt16]1); $w.Write([UInt16]32); $w.Write([UInt32]$pngs[$i].Length); $w.Write([UInt32]$offset)
    $offset += $pngs[$i].Length
}
foreach ($p in $pngs) { $w.Write($p) }
$w.Flush(); $fs.Close()
