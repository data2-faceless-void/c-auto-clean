Add-Type -AssemblyName System.Drawing

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function New-RoundedRectanglePath {
    param(
        [float]$X,
        [float]$Y,
        [float]$Width,
        [float]$Height,
        [float]$Radius
    )

    $diameter = $Radius * 2
    $path = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $path.AddArc($X, $Y, $diameter, $diameter, 180, 90)
    $path.AddArc($X + $Width - $diameter, $Y, $diameter, $diameter, 270, 90)
    $path.AddArc($X + $Width - $diameter, $Y + $Height - $diameter, $diameter, $diameter, 0, 90)
    $path.AddArc($X, $Y + $Height - $diameter, $diameter, $diameter, 90, 90)
    $path.CloseFigure()
    return $path
}

function New-SparklePath {
    param(
        [float]$CenterX,
        [float]$CenterY,
        [float]$OuterRadius,
        [float]$InnerRadius
    )

    $path = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $points = [System.Drawing.PointF[]]::new(8)
    for ($index = 0; $index -lt 8; $index++) {
        $angle = (-90 + ($index * 45)) * [Math]::PI / 180
        $radius = if (($index % 2) -eq 0) { $OuterRadius } else { $InnerRadius }
        $points[$index] = [System.Drawing.PointF]::new(
            $CenterX + ([Math]::Cos($angle) * $radius),
            $CenterY + ([Math]::Sin($angle) * $radius)
        )
    }

    $path.AddPolygon($points)
    return $path
}

function New-AppIconBitmap {
    param([int]$Size = 1024)

    $bitmap = [System.Drawing.Bitmap]::new($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
    $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality

    try {
        $scale = $Size / 1024.0
        $graphics.ScaleTransform($scale, $scale)

        $backgroundPath = New-RoundedRectanglePath -X 44 -Y 44 -Width 936 -Height 936 -Radius 210
        $backgroundBrush = [System.Drawing.Drawing2D.LinearGradientBrush]::new(
            [System.Drawing.PointF]::new(190, 80),
            [System.Drawing.PointF]::new(850, 960),
            [System.Drawing.ColorTranslator]::FromHtml("#18D58A"),
            [System.Drawing.ColorTranslator]::FromHtml("#07985B")
        )
        $graphics.FillPath($backgroundBrush, $backgroundPath)

        $highlightPath = New-RoundedRectanglePath -X 82 -Y 82 -Width 860 -Height 420 -Radius 170
        $highlightBrush = [System.Drawing.Drawing2D.LinearGradientBrush]::new(
            [System.Drawing.PointF]::new(512, 80),
            [System.Drawing.PointF]::new(512, 502),
            [System.Drawing.Color]::FromArgb(62, 255, 255, 255),
            [System.Drawing.Color]::FromArgb(0, 255, 255, 255)
        )
        $graphics.FillPath($highlightBrush, $highlightPath)

        $driveShadowPath = New-RoundedRectanglePath -X 170 -Y 379 -Width 684 -Height 430 -Radius 105
        $driveShadowBrush = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(42, 0, 73, 43))
        $graphics.FillPath($driveShadowBrush, $driveShadowPath)

        $drivePath = New-RoundedRectanglePath -X 170 -Y 355 -Width 684 -Height 430 -Radius 105
        $driveBrush = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::White)
        $graphics.FillPath($driveBrush, $drivePath)

        $facePath = New-RoundedRectanglePath -X 230 -Y 585 -Width 564 -Height 126 -Radius 54
        $faceBrush = [System.Drawing.SolidBrush]::new([System.Drawing.ColorTranslator]::FromHtml("#E7FFF4"))
        $graphics.FillPath($faceBrush, $facePath)

        $slotPath = New-RoundedRectanglePath -X 282 -Y 626 -Width 344 -Height 40 -Radius 20
        $slotBrush = [System.Drawing.SolidBrush]::new([System.Drawing.ColorTranslator]::FromHtml("#07985B"))
        $graphics.FillPath($slotBrush, $slotPath)

        $indicatorBrush = [System.Drawing.SolidBrush]::new([System.Drawing.ColorTranslator]::FromHtml("#FF8A34"))
        $graphics.FillEllipse($indicatorBrush, 684, 617, 58, 58)

        $largeSparkle = New-SparklePath -CenterX 644 -CenterY 292 -OuterRadius 150 -InnerRadius 48
        $orangeBrush = [System.Drawing.SolidBrush]::new([System.Drawing.ColorTranslator]::FromHtml("#FF8A34"))
        $graphics.FillPath($orangeBrush, $largeSparkle)

        $smallSparkle = New-SparklePath -CenterX 794 -CenterY 180 -OuterRadius 62 -InnerRadius 20
        $whiteBrush = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::White)
        $graphics.FillPath($whiteBrush, $smallSparkle)

        $tinySparkle = New-SparklePath -CenterX 466 -CenterY 210 -OuterRadius 42 -InnerRadius 14
        $graphics.FillPath($whiteBrush, $tinySparkle)

        return $bitmap
    } finally {
        foreach ($resource in @(
            $backgroundPath, $backgroundBrush, $highlightPath, $highlightBrush,
            $driveShadowPath, $driveShadowBrush, $drivePath, $driveBrush,
            $facePath, $faceBrush, $slotPath, $slotBrush, $indicatorBrush,
            $largeSparkle, $orangeBrush, $smallSparkle, $tinySparkle, $whiteBrush
        )) {
            if ($null -ne $resource) {
                $resource.Dispose()
            }
        }
        $graphics.Dispose()
    }
}

function Convert-BitmapToPngBytes {
    param(
        [System.Drawing.Bitmap]$Source,
        [int]$Size
    )

    $resized = [System.Drawing.Bitmap]::new($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($resized)
    $stream = [System.IO.MemoryStream]::new()
    try {
        $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
        $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $graphics.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
        $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $graphics.DrawImage($Source, 0, 0, $Size, $Size)
        $resized.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
        return $stream.ToArray()
    } finally {
        $stream.Dispose()
        $graphics.Dispose()
        $resized.Dispose()
    }
}

$projectDirectory = Split-Path -Parent $MyInvocation.MyCommand.Path
$iconPath = Join-Path $projectDirectory "app.ico"
$previewPath = Join-Path $projectDirectory "app-icon.png"
$sizes = @(16, 20, 24, 32, 40, 48, 64, 96, 128, 256)
$source = New-AppIconBitmap

try {
    $source.Save($previewPath, [System.Drawing.Imaging.ImageFormat]::Png)
    $images = [System.Collections.Generic.List[byte[]]]::new()
    foreach ($size in $sizes) {
        $images.Add([byte[]](Convert-BitmapToPngBytes -Source $source -Size $size))
    }

    $stream = [System.IO.File]::Open($iconPath, [System.IO.FileMode]::Create, [System.IO.FileAccess]::Write)
    $writer = [System.IO.BinaryWriter]::new($stream)
    try {
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]$sizes.Count)

        $offset = 6 + (16 * $sizes.Count)
        for ($index = 0; $index -lt $sizes.Count; $index++) {
            $size = $sizes[$index]
            $data = $images[$index]
            $dimension = if ($size -eq 256) { [byte]0 } else { [byte]$size }
            $writer.Write($dimension)
            $writer.Write($dimension)
            $writer.Write([byte]0)
            $writer.Write([byte]0)
            $writer.Write([uint16]1)
            $writer.Write([uint16]32)
            $writer.Write([uint32]$data.Length)
            $writer.Write([uint32]$offset)
            $offset += $data.Length
        }

        foreach ($data in $images) {
            $writer.Write($data)
        }
    } finally {
        $writer.Dispose()
        $stream.Dispose()
    }
} finally {
    $source.Dispose()
}

Write-Host "Generated $iconPath"
Write-Host "Preview   $previewPath"
