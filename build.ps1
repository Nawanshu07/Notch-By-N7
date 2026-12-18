$ErrorActionPreference = 'Stop'
if (-not [Environment]::Is64BitProcess) { throw 'Run this build in 64-bit Windows PowerShell or PowerShell.' }
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$metadata = Join-Path $env:WINDIR 'System32\WinMetadata'
$refs = @(
    "$fx\System.dll",
    "$fx\System.Core.dll",
    "$fx\System.Drawing.dll",
    "$fx\System.IO.Compression.dll",
    "$fx\System.IO.Compression.FileSystem.dll",
    "$fx\System.Management.dll",
    "$fx\System.Net.Http.dll",
    "$fx\System.Web.Extensions.dll",
    "$fx\System.Xaml.dll",
    "$fx\System.Windows.Forms.dll",
    "$fx\System.Runtime.dll",
    "$fx\System.Runtime.InteropServices.WindowsRuntime.dll",
    "$fx\WPF\WindowsBase.dll",
    "$fx\WPF\PresentationCore.dll",
    "$fx\WPF\PresentationFramework.dll",
    "$metadata\Windows.Media.winmd",
    "$metadata\Windows.Foundation.winmd",
    "$metadata\Windows.Storage.winmd"
)
# Use the Framework resource writer so embedded WPF fonts work when built from either PowerShell edition.
& "$env:WINDIR\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File "$PSScriptRoot\scripts\embed-fonts.ps1" -ProjectRoot $PSScriptRoot
if ($LASTEXITCODE -ne 0) { throw 'Font resource generation failed.' }
$icon = Join-Path $PSScriptRoot 'src\NotchX.ico'
$argsList = @(
    '/nologo',
    '/target:winexe',
    '/platform:x64',
    '/optimize+',
    '/codepage:65001',
    "/out:$PSScriptRoot\.build\UnseenN7.exe",
    "/win32manifest:$PSScriptRoot\src\app.manifest",
    "/win32icon:$icon",
    "/resource:$PSScriptRoot\.build\UnseenN7.g.resources,UnseenN7.g.resources",
    "/resource:$PSScriptRoot\src\SettingsWindow.xaml,SettingsWindow.xaml",
    "/resource:$PSScriptRoot\src\Notch.xaml,Notch.xaml",
    "/resource:$PSScriptRoot\src\OverlayWindow.xaml,OverlayWindow.xaml"
)
foreach ($ref in $refs) { $argsList += "/reference:$ref" }
$sources = Get-ChildItem -LiteralPath "$PSScriptRoot\src" -Filter '*.cs' -File | Sort-Object Name
& "$fx\csc.exe" @argsList @($sources.FullName)
if ($LASTEXITCODE -ne 0) { throw "UnseenN7 build failed (compiler exit $LASTEXITCODE)." }
Get-Item -LiteralPath "$PSScriptRoot\.build\UnseenN7.exe" | Select-Object FullName, Length
