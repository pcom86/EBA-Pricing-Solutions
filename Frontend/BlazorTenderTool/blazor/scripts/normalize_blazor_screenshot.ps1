param(
    [Parameter(Mandatory)]
    [string]$InputPath,
    [Parameter(Mandatory)]
    [string]$OutputPath,
    [ValidateRange(1, 10000)]
    [int]$Width = 1200,
    [ValidateRange(1, 10000)]
    [int]$Height = 800
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$sourcePath = [System.IO.Path]::GetFullPath($InputPath)
$destinationPath = [System.IO.Path]::GetFullPath($OutputPath)
if ($sourcePath -eq $destinationPath) {
    throw 'InputPath and OutputPath must refer to different files.'
}
if (-not (Test-Path -LiteralPath $sourcePath -PathType Leaf)) {
    throw "Screenshot not found: $sourcePath"
}

$source = [System.Drawing.Bitmap]::new($sourcePath)
try {
    $targetRatio = $Width / $Height
    $sourceRatio = $source.Width / $source.Height
    if ([Math]::Abs($targetRatio - $sourceRatio) -gt 0.0001) {
        throw "Screenshot aspect ratio $sourceRatio does not match target ratio $targetRatio."
    }

    $target = [System.Drawing.Bitmap]::new($Width, $Height)
    try {
        $graphics = [System.Drawing.Graphics]::FromImage($target)
        try {
            $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
            $graphics.DrawImage($source, 0, 0, $Width, $Height)
            $outputDirectory = [System.IO.Path]::GetDirectoryName($destinationPath)
            [System.IO.Directory]::CreateDirectory($outputDirectory) | Out-Null
            $target.Save($destinationPath, [System.Drawing.Imaging.ImageFormat]::Png)
        }
        finally {
            $graphics.Dispose()
        }
    }
    finally {
        $target.Dispose()
    }
}
finally {
    $source.Dispose()
}

Write-Output "Normalized ${Width}x${Height} screenshot: $destinationPath"
