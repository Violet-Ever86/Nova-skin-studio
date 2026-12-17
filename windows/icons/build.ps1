# Compile the path artwork with WPF. Run from Windows PowerShell or pwsh on Windows.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore
[xml]$svg = Get-Content -Encoding utf8 -Raw -LiteralPath (Join-Path $PSScriptRoot 'studio.svg')
$gradients = @{}
foreach ($node in $svg.svg.defs.linearGradient) {
    $brush = [Windows.Media.LinearGradientBrush]::new()
    $brush.StartPoint = [Windows.Point]::Parse("$($node.x1),$($node.y1)")
    $brush.EndPoint = [Windows.Point]::Parse("$($node.x2),$($node.y2)")
    foreach ($stop in $node.stop) {
        $color = [Windows.Media.ColorConverter]::ConvertFromString($stop.'stop-color')
        $brush.GradientStops.Add([Windows.Media.GradientStop]::new($color, [double]$stop.offset))
    }
    $gradients[$node.id] = $brush
}
function New-StudioFrame([int]$size) {
    $visual = [Windows.Media.DrawingVisual]::new()
    $context = $visual.RenderOpen()
    $factor = $size * 4.0 / 256
    $context.PushTransform([Windows.Media.ScaleTransform]::new($factor, $factor))
    foreach ($path in $svg.svg.path) {
        if ($size -le 32 -and $path.id -in 'dust','drop','arcLight','lowerLight','twinkle','handleLight') { continue }
        if ($size -le 24 -and $path.id -in 'skyDrop','paintLight','cheeks','starLight') { continue }
        if ($size -le 20 -and $path.id -in 'smile','eyes') { continue }
        $brush = if ($path.fill -match '^url\(#(.+)\)$') { $gradients[$Matches[1]] }
                 else { [Windows.Media.BrushConverter]::new().ConvertFromString($path.fill) }
        $context.DrawGeometry($brush, $null, [Windows.Media.Geometry]::Parse($path.d))
    }
    $context.Pop()
    $context.Close()
    $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new(4*$size,4*$size,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $scaled = [Windows.Media.Imaging.TransformedBitmap]::new($bitmap, [Windows.Media.ScaleTransform]::new(0.25,0.25))
    $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($scaled))
    $buffer = [IO.MemoryStream]::new()
    try {
        $encoder.Save($buffer)
        return ,$buffer.ToArray()
    } finally { $buffer.Dispose() }
}
$sizes = @(16,20,24,32,40,48,64,96,128,256)
$images = @{}
$buffer = [IO.MemoryStream]::new()
$writer = [IO.BinaryWriter]::new($buffer)
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$sizes.Count)
    $offset = 6 + 16*$sizes.Count
    foreach ($size in $sizes) {
        $png = New-StudioFrame $size
        $images[$size] = $png
        $writer.Write([byte]($size % 256))
        $writer.Write([byte]($size % 256))
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]$png.Length)
        $writer.Write([uint32]$offset)
        $offset += $png.Length
    }
    foreach ($size in $sizes) { $writer.Write([byte[]]$images[$size]) }
    $writer.Flush()
    [IO.File]::WriteAllBytes((Join-Path $PSScriptRoot 'studio.ico'), $buffer.ToArray())
} finally {
    $writer.Dispose()
    $buffer.Dispose()
}
