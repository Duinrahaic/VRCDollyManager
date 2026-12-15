# Draws the installer splash from the app's logo, with the version being installed.
param(
    [Parameter(Mandatory)] [string] $Version,
    [Parameter(Mandatory)] [string] $OutputPath,
    [int] $Width = 960,
    [int] $Height = 540
)

$ErrorActionPreference = 'Stop'
$OutputPath = $PSCmdlet.GetUnresolvedProviderPathFromPSPath($OutputPath)
Add-Type -AssemblyName System.Drawing

$logo = [System.Drawing.Image]::FromFile((Join-Path $PSScriptRoot '../assets/DollyManagerLogo.png'))
$bitmap = New-Object System.Drawing.Bitmap $Width, $Height
$graphics = [System.Drawing.Graphics]::FromImage($bitmap)
try {
    $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $graphics.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    $graphics.Clear([System.Drawing.Color]::FromArgb(18, 18, 18))
    $graphics.DrawImage($logo, [int](($Width - $logo.Width) / 2), [int](($Height - $logo.Height) / 2), $logo.Width, $logo.Height)

    # Bottom-right, kept above the strip Velopack draws its progress bar over.
    $font = New-Object System.Drawing.Font 'Segoe UI Semibold', 13, ([System.Drawing.GraphicsUnit]::Pixel)
    $brush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(160, 160, 160))
    $text = "v$Version"
    $size = $graphics.MeasureString($text, $font)
    $graphics.DrawString($text, $font, $brush, $Width - $size.Width - 16, $Height - $size.Height - 24)
    $font.Dispose()
    $brush.Dispose()

    $bitmap.Save($OutputPath, [System.Drawing.Imaging.ImageFormat]::Png)
}
finally {
    $graphics.Dispose()
    $bitmap.Dispose()
    $logo.Dispose()
}
