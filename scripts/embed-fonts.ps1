param([Parameter(Mandatory=$true)][string]$ProjectRoot)
$ErrorActionPreference = 'Stop'
$build = Join-Path $ProjectRoot '.build'
[void][IO.Directory]::CreateDirectory($build)
$writer = New-Object System.Resources.ResourceWriter (Join-Path $build 'UnseenN7.g.resources')
try {
    foreach ($font in Get-ChildItem -LiteralPath (Join-Path $ProjectRoot 'assets\fonts') -Filter '*.ttf') {
        $stream = [IO.File]::OpenRead($font.FullName)
        $writer.AddResource(('assets/fonts/' + $font.Name.ToLowerInvariant()), $stream, $true)
    }
    $writer.Generate()
} finally { $writer.Dispose() }
