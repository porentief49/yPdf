<#
.SYNOPSIS
    Generates trimmed documentation screenshots into media/ using the live Avalonia UI.
.EXAMPLE
    .\tools\Generate-Screenshots.ps1
    .\tools\Generate-Screenshots.ps1 -Interactive
#>
param(
    [string]$OutputDir = (Join-Path $PSScriptRoot '..\media'),
    [switch]$Interactive
)

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'YPdf.Screenshots\YPdf.Screenshots.csproj'

$appArgs = @((Resolve-Path $OutputDir).Path)
if ($Interactive) {
    $appArgs += '--interactive'
}

dotnet run --project $project -c Release -- @appArgs
if ($LASTEXITCODE -ne 0) {
    Write-Error "Screenshot generation failed (exit code $LASTEXITCODE)."
    exit $LASTEXITCODE
}

if (-not $Interactive) {
    Write-Host "Screenshots updated in $OutputDir"
}
