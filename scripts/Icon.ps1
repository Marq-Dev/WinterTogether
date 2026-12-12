# Draw the same moon, forest and snow road motif at Windows shell icon sizes.
param([string]$Output)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$images = foreach ($size in 16,32,48,64,128,256) {
    $bitmap = [Drawing.Bitmap]::new($size, $size)
    $g = [Drawing.Graphics]::FromImage($bitmap)
    $stream = [IO.MemoryStream]::new()
    $night = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(17,36,56))
    $moon = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(255,211,147))
    $aqua = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(130,232,221))
    try {
        $g.SmoothingMode = 'AntiAlias'
        $g.ScaleTransform($size/128, $size/128)
        $g.FillEllipse($night, 0, 0, 128, 128)
        $g.FillEllipse($moon, 61, 18, 43, 43)
        foreach ($tree in @(@(34,28,58),@(52,42,41),@(95,44,39))) {
            $x, $y, $h = $tree
            $w = [int]($h / 3.5)
            $g.FillPolygon($aqua, [Drawing.Point[]]@([Drawing.Point]::new($x,$y),[Drawing.Point]::new(($x-$w),($y+$h)),[Drawing.Point]::new(($x+$w),($y+$h))))
        }
        $g.FillPolygon([Drawing.Brushes]::White, [Drawing.Point[]]@(
            [Drawing.Point]::new(74,68), [Drawing.Point]::new(53,86), [Drawing.Point]::new(70,94),
            [Drawing.Point]::new(38,111), [Drawing.Point]::new(68,116), [Drawing.Point]::new(90,92),
            [Drawing.Point]::new(67,84), [Drawing.Point]::new(78,68)))
        $bitmap.Save($stream, [Drawing.Imaging.ImageFormat]::Png)
        [pscustomobject]@{ Size = $size % 256; Data = $stream.ToArray() }
    } finally {
        $aqua.Dispose(); $night.Dispose(); $moon.Dispose()
        $g.Dispose(); $bitmap.Dispose(); $stream.Dispose()
    }
}
$writer = [IO.BinaryWriter]::new([IO.File]::Create($Output))
try {
    $writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$images.Count)
    $pos = 6 + 16 * $images.Count
    foreach ($img in $images) {
        $writer.Write([byte]$img.Size); $writer.Write([byte]$img.Size); $writer.Write([uint16]0)
        $writer.Write([uint16]1); $writer.Write([uint16]32)
        $writer.Write([int]$img.Data.Length); $writer.Write([int]$pos)
        $pos += $img.Data.Length
    }
    foreach ($img in $images) { $writer.Write([byte[]]$img.Data) }
} finally { $writer.Dispose() }
