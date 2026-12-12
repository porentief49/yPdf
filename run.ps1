<#
.SYNOPSIS
    Builds pdf-x in Release and starts it.
.EXAMPLE
    .\run.ps1
    .\run.ps1 C:\docs\a.pdf C:\docs\b.pdf    # PDFs to add as sources at start-up
#>
param(
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$Pdfs
)

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'src\PdfX.App\PdfX.App.csproj'

dotnet build $project -c Release --nologo -v q
if ($LASTEXITCODE -ne 0) {
    Write-Error "Build failed (exit code $LASTEXITCODE)."
    exit $LASTEXITCODE
}

$exe = Join-Path $PSScriptRoot 'src\PdfX.App\bin\Release\net10.0\pdf-x.exe'
$arguments = @($Pdfs | Where-Object { $_ } | ForEach-Object { '"{0}"' -f (Resolve-Path $_).Path })
if ($arguments.Count -gt 0) {
    Start-Process -FilePath $exe -ArgumentList $arguments
} else {
    Start-Process -FilePath $exe
}
