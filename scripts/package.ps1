param([string]$Compiler)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
if (!$Compiler) {
    $Compiler = @(
        "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
        "$([Environment]::GetFolderPath('ProgramFilesX86'))\Inno Setup 6\ISCC.exe"
        (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source
    ) | Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Select-Object -First 1
}
if (!$Compiler) { throw 'Install Inno Setup 6 or specify -Compiler with the path to ISCC.exe.' }
& "$root\build.ps1"
$dist = Join-Path $root 'dist'
[void][IO.Directory]::CreateDirectory($dist)

# Render the wizard panels from the app icon.
Add-Type -AssemblyName System.Drawing
$logo = [Drawing.Image]::FromFile("$root\assets\logo.png")
function Write-WizardPanel($name, $width, $height, $size) {
    $panel = [Drawing.Bitmap]::new($width, $height)
    $graphics = [Drawing.Graphics]::FromImage($panel)
    $brush = [Drawing.Drawing2D.LinearGradientBrush]::new(
        [Drawing.Rectangle]::new(0,0,$width,$height),
        [Drawing.Color]::FromArgb(65,58,124), [Drawing.Color]::FromArgb(12,14,26), 70.0)
    try {
        $graphics.FillRectangle($brush,0,0,$width,$height)
        if ($width -eq $height) { $graphics.Clear([Drawing.Color]::White) }
        $graphics.InterpolationMode = 'HighQualityBicubic'
        $graphics.DrawImage($logo, [int](($width-$size)/2), [int](($height-$size)/2), $size, $size)
        $panel.Save("$root\.build\$name.bmp", [Drawing.Imaging.ImageFormat]::Bmp)
    } finally { $brush.Dispose(); $graphics.Dispose(); $panel.Dispose() }
}
try {
    Write-WizardPanel welcome 328 628 192
    Write-WizardPanel icon 110 110 96
} finally { $logo.Dispose() }

& $Compiler /Q "$root\installer\NotchX.iss"
if ($LASTEXITCODE) { throw 'Setup compilation failed.' }

Add-Type -AssemblyName System.IO.Compression,System.IO.Compression.FileSystem
$archive = "$dist\UnseenN7-win-x64.zip"
$stream = [IO.File]::Create($archive)
try {
    $zip = [IO.Compression.ZipArchive]::new($stream, 'Create')
    foreach ($file in '.build/UnseenN7.exe','LICENSE','THIRD_PARTY_NOTICES.md','assets/fonts/LICENSE.txt','README.md','assets/logo.png','assets/notch-logo.png','docs/appearance.png') {
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, "$root\$file", ($file -replace '^\.build/', ''))
    }
} finally { if ($zip) { $zip.Dispose() }; $stream.Dispose() }

Get-FileHash -Algorithm SHA256 -LiteralPath "$dist\UnseenN7-Setup.exe",$archive |
    ForEach-Object { '{0}  {1}' -f $_.Hash.ToLowerInvariant(), (Split-Path $_.Path -Leaf) } |
    Set-Content "$dist\SHA256SUMS.txt" -Encoding ASCII
