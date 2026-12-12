# Run in Windows PowerShell with the approved PNG. The original is copied byte for byte.
param([Parameter(Mandatory)][string]$Source)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$target = Join-Path $PSScriptRoot '../assets/branding'
[IO.Directory]::CreateDirectory($target) | Out-Null
$original = Join-Path $target 'qaltiq-logo.png'
if ([IO.Path]::GetFullPath($Source) -ne [IO.Path]::GetFullPath($original)) {
    Copy-Item -LiteralPath $Source -Destination $original
}
$image = [Drawing.Image]::FromFile([IO.Path]::GetFullPath($original))
try {
    $sizes = @(16, 24, 32, 48, 64, 128, 192, 256, 512)
    $frames = @{}
    foreach ($size in $sizes) {
        $bitmap = [Drawing.Bitmap]::new($size, $size, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $canvas = [Drawing.Graphics]::FromImage($bitmap)
        $canvas.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $canvas.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $canvas.CompositingMode = [Drawing.Drawing2D.CompositingMode]::SourceCopy
        try {
            $canvas.DrawImage($image, 0, 0, $size, $size)
            $png = [IO.MemoryStream]::new()
            try {
                $bitmap.Save($png, [Drawing.Imaging.ImageFormat]::Png)
                $frames[$size] = $png.ToArray()
                [IO.File]::WriteAllBytes((Join-Path $target "icon-$size.png"), $frames[$size])
            } finally { $png.Dispose() }
        } finally { $canvas.Dispose(); $bitmap.Dispose() }
    }

    $icoSizes = @(16, 24, 32, 48, 64, 128, 256)
    $ico = [IO.BinaryWriter]::new([IO.File]::Create((Join-Path $target 'qaltiq.ico')))
    try {
        $ico.Write([uint16]0)
        $ico.Write([uint16]1)
        $ico.Write([uint16]$icoSizes.Count)
        $offset = 6 + 16 * $icoSizes.Count
        foreach ($size in $icoSizes) {
            $ico.Write([byte]($size % 256))
            $ico.Write([byte]($size % 256))
            $ico.Write([uint16]0)
            $ico.Write([uint16]1)
            $ico.Write([uint16]32)
            $ico.Write([uint32]$frames[$size].Length)
            $ico.Write([uint32]$offset)
            $offset += $frames[$size].Length
        }
        foreach ($size in $icoSizes) { $ico.Write([byte[]]$frames[$size]) }
    } finally { $ico.Dispose() }
} finally { $image.Dispose() }
