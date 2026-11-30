Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Core

$root = Split-Path -Parent $PSScriptRoot
$logoPath = Join-Path $root 'Launcher\SummerLink-logo.png'
$outPath = Join-Path $root 'Launcher\SummerLink-icon.ico'
if (-not (Test-Path -LiteralPath $logoPath)) { throw "Logo not found: $logoPath" }

$source = [System.Drawing.Bitmap]::FromFile($logoPath)
$width = $source.Width
$height = $source.Height
$visited = New-Object 'bool[]' ($width * $height)
$queue = New-Object 'System.Collections.Generic.Queue[int]'

function Add-DarkBorderPixel([int]$x, [int]$y) {
    $index = $y * $script:width + $x
    if ($script:visited[$index]) { return }
    $pixel = $script:source.GetPixel($x, $y)
    if ($pixel.A -gt 0 -and $pixel.R -lt 24 -and $pixel.G -lt 24 -and $pixel.B -lt 24) {
        $script:visited[$index] = $true
        $script:queue.Enqueue($index)
    }
}

for ($x = 0; $x -lt $width; $x++) {
    Add-DarkBorderPixel $x 0
    Add-DarkBorderPixel $x ($height - 1)
}
for ($y = 0; $y -lt $height; $y++) {
    Add-DarkBorderPixel 0 $y
    Add-DarkBorderPixel ($width - 1) $y
}

$removed = 0
while ($queue.Count -gt 0) {
    $index = $queue.Dequeue()
    $x = $index % $width
    $y = [int][Math]::Floor($index / $width)
    $source.SetPixel($x, $y, [System.Drawing.Color]::Transparent)
    $removed++
    if ($x -gt 0) { Add-DarkBorderPixel ($x - 1) $y }
    if ($x -lt ($width - 1)) { Add-DarkBorderPixel ($x + 1) $y }
    if ($y -gt 0) { Add-DarkBorderPixel $x ($y - 1) }
    if ($y -lt ($height - 1)) { Add-DarkBorderPixel $x ($y + 1) }
}

$minX = $width; $minY = $height; $maxX = -1; $maxY = -1
for ($y = 0; $y -lt $height; $y++) {
    for ($x = 0; $x -lt $width; $x++) {
        if ($source.GetPixel($x, $y).A -gt 0) {
            if ($x -lt $minX) { $minX = $x }
            if ($x -gt $maxX) { $maxX = $x }
            if ($y -lt $minY) { $minY = $y }
            if ($y -gt $maxY) { $maxY = $y }
        }
    }
}
if ($maxX -lt 0) { $source.Dispose(); throw 'Logo became fully transparent while preparing the icon.' }

$boundsWidth = $maxX - $minX + 1
$boundsHeight = $maxY - $minY + 1
$side = [Math]::Max($boundsWidth, $boundsHeight)
$pad = [Math]::Max(1, [int][Math]::Round($side * 0.025))
$canvasSide = $side + (2 * $pad)
$canvas = [System.Drawing.Bitmap]::new($canvasSide, $canvasSide, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$graphics = [System.Drawing.Graphics]::FromImage($canvas)
$graphics.Clear([System.Drawing.Color]::Transparent)
$graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
$graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
$graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
$destX = $pad + [int][Math]::Floor(($side - $boundsWidth) / 2)
$destY = $pad + [int][Math]::Floor(($side - $boundsHeight) / 2)
$graphics.DrawImage($source, [System.Drawing.Rectangle]::new($destX, $destY, $boundsWidth, $boundsHeight), [System.Drawing.Rectangle]::new($minX, $minY, $boundsWidth, $boundsHeight), [System.Drawing.GraphicsUnit]::Pixel)
$graphics.Dispose()
$source.Dispose()

function New-IconImageData([System.Drawing.Bitmap]$baseImage, [int]$size) {
    $bitmap = [System.Drawing.Bitmap]::new($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bitmap)
    $g.Clear([System.Drawing.Color]::Transparent)
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.DrawImage($baseImage, 0, 0, $size, $size)
    $g.Dispose()

    $xorBytes = $size * $size * 4
    $maskRowBytes = [int]([Math]::Ceiling($size / 32.0) * 4)
    $maskBytes = $maskRowBytes * $size
    $imageBytes = [System.IO.MemoryStream]::new()
    $writer = [System.IO.BinaryWriter]::new($imageBytes)

    $writer.Write([uint32]40)
    $writer.Write([int32]$size)
    $writer.Write([int32]($size * 2))
    $writer.Write([uint16]1)
    $writer.Write([uint16]32)
    $writer.Write([uint32]0)
    $writer.Write([uint32]($xorBytes + $maskBytes))
    $writer.Write([int32]0)
    $writer.Write([int32]0)
    $writer.Write([uint32]0)
    $writer.Write([uint32]0)

    for ($y = $size - 1; $y -ge 0; $y--) {
        for ($x = 0; $x -lt $size; $x++) {
            $c = $bitmap.GetPixel($x, $y)
            if ($c.A -eq 0) {
                $writer.Write([byte]0); $writer.Write([byte]0); $writer.Write([byte]0); $writer.Write([byte]0)
            } else {
                $writer.Write([byte]$c.B); $writer.Write([byte]$c.G); $writer.Write([byte]$c.R); $writer.Write([byte]$c.A)
            }
        }
    }

    for ($y = $size - 1; $y -ge 0; $y--) {
        $maskRow = New-Object byte[] $maskRowBytes
        for ($x = 0; $x -lt $size; $x++) {
            if ($bitmap.GetPixel($x, $y).A -lt 128) {
                $byteIndex = [int][Math]::Floor($x / 8)
                $maskRow[$byteIndex] = $maskRow[$byteIndex] -bor (1 -shl (7 - ($x % 8)))
            }
        }
        $writer.Write($maskRow)
    }

    $writer.Flush()
    $result = $imageBytes.ToArray()
    $writer.Dispose()
    $imageBytes.Dispose()
    $bitmap.Dispose()
    return ,$result
}

$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
$images = @()
foreach ($size in $sizes) { $images += ,(New-IconImageData $canvas $size) }

$stream = [System.IO.File]::Create($outPath)
$icoWriter = [System.IO.BinaryWriter]::new($stream)
$icoWriter.Write([uint16]0)
$icoWriter.Write([uint16]1)
$icoWriter.Write([uint16]$sizes.Count)
$offset = 6 + (16 * $sizes.Count)
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $size = $sizes[$i]
    $data = $images[$i]
    $icoWriter.Write([byte]$(if ($size -eq 256) { 0 } else { $size }))
    $icoWriter.Write([byte]$(if ($size -eq 256) { 0 } else { $size }))
    $icoWriter.Write([byte]0)
    $icoWriter.Write([byte]0)
    $icoWriter.Write([uint16]1)
    $icoWriter.Write([uint16]32)
    $icoWriter.Write([uint32]$data.Length)
    $icoWriter.Write([uint32]$offset)
    $offset += $data.Length
}
foreach ($data in $images) { $icoWriter.Write([byte[]]$data) }
$icoWriter.Flush()
$stream.Dispose()
$icoWriter.Dispose()
$canvas.Dispose()

Write-Output "Created: $outPath"
Write-Output ("Sizes: " + ($sizes -join ', ') + " px")
Write-Output ("Removed dark outer-background pixels: $removed")
Write-Output ("File size: " + (Get-Item $outPath).Length + " bytes")
