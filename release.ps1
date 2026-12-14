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

function Resolve-Tool([string]$name, [string]$fallbackPath) {
    $cmd = Get-Command $name -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    if (Test-Path $fallbackPath) { return $fallbackPath }
    return $null
}

Push-Location $root
try {
    $ghExe = Resolve-Tool 'gh' (Join-Path $env:ProgramFiles 'GitHub CLI\gh.exe')
    $vpkExe = Resolve-Tool 'vpk' (Join-Path $env:USERPROFILE '.dotnet\tools\vpk.exe')
    if (-not $vpkExe) {
        Fail 'Velopack CLI (vpk) is not installed. Run "dotnet tool install -g vpk" first.'
    }

    if (-not $dryrun) {
        if (-not $ghExe) {
            Fail 'GitHub CLI (gh) is not installed. Run "winget install --id GitHub.cli" first.'
        }

        $branch = (git rev-parse --abbrev-ref HEAD).Trim()
        if ($branch -ne 'main') {
            Fail "Releases must run from 'main' (currently on '$branch')."
        }

        $dirty = git status --porcelain
        if ($dirty) {
            Fail 'Working tree is not clean. Commit or stash your changes before releasing.'
        }

        & $ghExe auth status *> $null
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
    $releaseDate = (Get-Date).ToString('yyyy-MM-dd', [System.Globalization.CultureInfo]::InvariantCulture)
    Write-Host "Preparing release $tagName (version $assemblyVersion)..."

    $releaseRoot = Join-Path $env:TEMP 'yPdf-release'
    $stageDir = Join-Path $releaseRoot "$tagName-publish"
    $vpkOutDir = Join-Path $releaseRoot "$tagName-vpk"
    $zipPath = Join-Path $releaseRoot "yPdf-$tagName-win-x64-portable.zip"
    if (Test-Path $releaseRoot) { Remove-Item -Recurse -Force $releaseRoot }
    New-Item -ItemType Directory -Force $stageDir, $vpkOutDir | Out-Null

    Write-Host 'Publishing framework-dependent win-x64...'
    dotnet publish $appProject -c Release -r win-x64 --self-contained false -p:Version=$assemblyVersion -p:ReleaseDate=$releaseDate -o $stageDir --nologo -v q
    if ($LASTEXITCODE -ne 0) { Fail 'dotnet publish failed.' }

    Copy-Item (Join-Path $root 'LICENSE') $stageDir
    Copy-Item (Join-Path $root 'THIRD-PARTY-NOTICES.md') $stageDir

    Write-Host 'Creating Velopack installer...'
    $iconPath = Join-Path $root 'src\YPdf.App\Assets\yPdf.ico'
    & $vpkExe pack `
        --packId yPdf `
        --packVersion $assemblyVersion `
        --packDir $stageDir `
        --mainExe yPdf.exe `
        --runtime win-x64 `
        --packTitle yPdf `
        --packAuthors 'rAiner Gruber' `
        --icon $iconPath `
        --framework 'net10-x64-desktop' `
        --splashProgressColor '#7C74FF' `
        --shortcuts 'Desktop,StartMenuRoot' `
        --outputDir $vpkOutDir
    if ($LASTEXITCODE -ne 0) { Fail 'vpk pack failed.' }

    $setupExe = Join-Path $vpkOutDir "yPdf-$tagName-win-Setup.exe"
    $rawSetupExe = Join-Path $vpkOutDir 'yPdf-win-Setup.exe'
    if (-not (Test-Path $rawSetupExe)) { Fail "Expected installer not found at $rawSetupExe" }
    Move-Item $rawSetupExe $setupExe

    Write-Host "Creating portable zip $zipPath..."
    Compress-Archive -Path (Join-Path $stageDir '*') -DestinationPath $zipPath -CompressionLevel Optimal

    $setupMb = [Math]::Round((Get-Item $setupExe).Length / 1MB, 2)
    $zipMb = [Math]::Round((Get-Item $zipPath).Length / 1MB, 2)
    Write-Host "Installer ready: $setupExe ($setupMb MB)"
    Write-Host "Portable zip ready: $zipPath ($zipMb MB)"

    if ($dryrun) {
        Write-Host 'Dry run complete. Git and GitHub were not modified.'
        exit 0
    }

    Write-Host 'Pushing main...'
    git push origin main
    if ($LASTEXITCODE -ne 0) { Fail 'git push origin main failed.' }

    Write-Host "Creating Draft GitHub Release $tagName..."
    $releaseUrl = & $ghExe release create $tagName $setupExe $zipPath --title "yPdf $tagName" --draft --generate-notes --target main
    if ($LASTEXITCODE -ne 0) { Fail 'gh release create failed.' }

    Write-Host ''
    Write-Host "Draft release created: $releaseUrl"
    Write-Host 'Review it on GitHub and click "Publish release" (or "Delete" to cancel).'

    Remove-Item -Recurse -Force $releaseRoot -ErrorAction SilentlyContinue
} finally {
    Pop-Location
}
