param([string]$Output = (Join-Path $PSScriptRoot '../dist/desktop-preview'))
$ErrorActionPreference = 'Stop'
$Output = [System.IO.Path]::GetFullPath($Output)
foreach ($item in @('Agent', 'Panel')) {
    $folder = if ($item -eq 'Panel') { Join-Path $Output 'ui' } else { $Output }
    dotnet publish (Join-Path $PSScriptRoot "$item/$item.csproj") -c Release -r win-x64 --self-contained false -o $folder
    if ($LASTEXITCODE -ne 0) { throw "Build failed: $item" }
}
