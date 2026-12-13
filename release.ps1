<#
.SYNOPSIS
    Builds, tests, packages, and uploads a Draft GitHub Release for yPdf.
.PARAMETER dryrun
    Runs tests, formatting check, publish, and zip packaging locally without touching Git or GitHub.
.EXAMPLE
    .\release.ps1
    .\release.ps1 -dryrun
#>
param(
    [switch]$dryrun
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$solution = Join-Path $root 'src\YPdf.slnx'
$appProject = Join-Path $root 'src\YPdf.App\YPdf.App.csproj'

function Fail([string]$message) {
    Write-Error $message
    exit 1
}

Push-Location $root
try {
    if (-not $dryrun) {
        $branch = (git rev-parse --abbrev-ref HEAD).Trim()
        if ($branch -ne 'main') {
            Fail "Releases must run from 'main' (currently on '$branch')."
        }

        $dirty = git status --porcelain
        if ($dirty) {
            Fail 'Working tree is not clean. Commit or stash your changes before releasing.'
        }

        gh auth status *> $null
        if ($LASTEXITCODE -ne 0) {
            Fail 'GitHub CLI (gh) is not authenticated. Run "gh auth login" first.'
        }

        Write-Host 'Fetching tags from origin...'
        git fetch --tags origin
        if ($LASTEXITCODE -ne 0) { Fail 'git fetch --tags failed.' }
    }

    Write-Host 'Running tests...'
    dotnet test $solution --nologo -v q
    if ($LASTEXITCODE -ne 0) { Fail 'Tests failed.' }

    Write-Host 'Verifying code formatting...'
    dotnet format $solution --verify-no-changes
    if ($LASTEXITCODE -ne 0) { Fail 'Code formatting check failed. Run "dotnet format src/YPdf.slnx".' }

    $maxVersion = 0
    foreach ($tag in (git tag -l 'v*')) {
        if ($tag -match '^v(\d+)$') {
            $num = [int]$Matches[1]
            if ($num -gt $maxVersion) { $maxVersion = $num }
        }
    }
    $next = $maxVersion + 1
    $tagName = "v$next"
    $assemblyVersion = "$next.0.0"
    Write-Host "Preparing release $tagName (version $assemblyVersion)..."

    $releaseRoot = Join-Path $env:TEMP 'yPdf-release'
    $stageDir = Join-Path $releaseRoot $tagName
    $zipPath = Join-Path $releaseRoot "yPdf-$tagName-win-x64.zip"
    if (Test-Path $stageDir) { Remove-Item -Recurse -Force $stageDir }
    if (Test-Path $zipPath) { Remove-Item -Force $zipPath }
    New-Item -ItemType Directory -Force $stageDir | Out-Null

    Write-Host 'Publishing framework-dependent win-x64...'
    dotnet publish $appProject -c Release -r win-x64 --self-contained false -p:Version=$assemblyVersion -o $stageDir --nologo -v q
    if ($LASTEXITCODE -ne 0) { Fail 'dotnet publish failed.' }

    Copy-Item (Join-Path $root 'LICENSE') $stageDir
    Copy-Item (Join-Path $root 'THIRD-PARTY-NOTICES.md') $stageDir

    Write-Host "Creating $zipPath..."
    Compress-Archive -Path (Join-Path $stageDir '*') -DestinationPath $zipPath -CompressionLevel Optimal
    $sizeMb = [Math]::Round((Get-Item $zipPath).Length / 1MB, 2)
    Write-Host "Package ready: $zipPath ($sizeMb MB)"

    if ($dryrun) {
        Write-Host 'Dry run complete. Git and GitHub were not modified.'
        exit 0
    }

    Write-Host 'Pushing main...'
    git push origin main
    if ($LASTEXITCODE -ne 0) { Fail 'git push origin main failed.' }

    Write-Host "Creating Draft GitHub Release $tagName..."
    $releaseUrl = gh release create $tagName $zipPath --title "yPdf $tagName" --draft --generate-notes --target main
    if ($LASTEXITCODE -ne 0) { Fail 'gh release create failed.' }

    Write-Host ''
    Write-Host "Draft release created: $releaseUrl"
    Write-Host 'Review it on GitHub and click "Publish release" (or "Delete" to cancel).'

    Remove-Item -Recurse -Force $releaseRoot -ErrorAction SilentlyContinue
} finally {
    Pop-Location
}
