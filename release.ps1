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

function Parse-HexColor([string]$hex) {
    $h = $hex.TrimStart('#')
    return [System.Drawing.Color]::FromArgb(
        [Convert]::ToInt32($h.Substring(0, 2), 16),
        [Convert]::ToInt32($h.Substring(2, 2), 16),
        [Convert]::ToInt32($h.Substring(4, 2), 16))
}

function New-SplashImage([string]$repoRoot, [string]$outputPath) {
    [xml]$aboutXaml = Get-Content (Join-Path $repoRoot 'src\YPdf.App\Views\AboutWindow.axaml') -Raw
    $description = ($aboutXaml.SelectNodes('//*[local-name()="TextBlock" and @TextWrapping="Wrap"]') | Select-Object -First 1).Text
    if ([string]::IsNullOrWhiteSpace($description)) {
        Fail 'Could not read description text from AboutWindow.axaml.'
    }

    [xml]$tokensXaml = Get-Content (Join-Path $repoRoot 'src\YPdf.App\Styles\Tokens.axaml') -Raw
    $darkColors = @{}
    foreach ($node in $tokensXaml.SelectNodes('//*[local-name()="ResourceDictionary" and @*[local-name()="Key"]="Dark"]/*[local-name()="SolidColorBrush"]')) {
        $key = $node.GetAttribute('Key', 'http://schemas.microsoft.com/winfx/2006/xaml')
        $darkColors[$key] = $node.Color.Trim()
    }

    $icoBytes = [System.IO.File]::ReadAllBytes((Join-Path $repoRoot 'src\YPdf.App\Assets\yPdf.ico'))
    $count = [BitConverter]::ToUInt16($icoBytes, 4)
    $bestOffset = 0; $bestSize = 0
    for ($i = 0; $i -lt $count; $i++) {
        $entry = 6 + ($i * 16)
        $size = [BitConverter]::ToInt32($icoBytes, $entry + 8)
        $offset = [BitConverter]::ToInt32($icoBytes, $entry + 12)
        if ($size -gt $bestSize -and $icoBytes[$offset] -eq 0x89 -and $icoBytes[$offset + 1] -eq 0x50) {
            $bestOffset = $offset; $bestSize = $size
        }
    }

    Add-Type -AssemblyName System.Drawing
    $width = 400; $height = 160
    $bmp = New-Object System.Drawing.Bitmap($width, $height)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::ClearTypeGridFit
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic

    $g.Clear((Parse-HexColor $darkColors['Surface.Card']))
    $pen = New-Object System.Drawing.Pen((Parse-HexColor $darkColors['Surface.CardBorder']), 1)
    $g.DrawRectangle($pen, 0, 0, $width - 1, $height - 1)

    $ms = New-Object System.IO.MemoryStream(, $icoBytes[$bestOffset..($bestOffset + $bestSize - 1)])
    $iconBmp = [System.Drawing.Image]::FromStream($ms)
    $g.DrawImage($iconBmp, 20, [int](($height - 76) / 2), 76, 76)

    $titleFont = New-Object System.Drawing.Font('Segoe UI', 14, [System.Drawing.FontStyle]::Bold)
    $bodyFont = New-Object System.Drawing.Font('Segoe UI', 9.5, [System.Drawing.FontStyle]::Regular)
    $mutedFont = New-Object System.Drawing.Font('Segoe UI', 8.5, [System.Drawing.FontStyle]::Regular)
    $titleBrush = New-Object System.Drawing.SolidBrush((Parse-HexColor $darkColors['Text.Primary']))
    $bodyBrush = New-Object System.Drawing.SolidBrush((Parse-HexColor $darkColors['Text.Secondary']))
    $mutedBrush = New-Object System.Drawing.SolidBrush((Parse-HexColor $darkColors['Text.Muted']))

    $textX = 116; $textW = $width - $textX - 20
    $g.DrawString('yPdf', $titleFont, $titleBrush, $textX, 26)
    $g.DrawString($description, $bodyFont, $bodyBrush, (New-Object System.Drawing.RectangleF($textX, 56, $textW, 52)))
    $g.DrawString(('Installing' + [char]0x2026), $mutedFont, $mutedBrush, $textX, 114)

    $bmp.Save($outputPath, [System.Drawing.Imaging.ImageFormat]::Png)
    $iconBmp.Dispose(); $ms.Dispose(); $pen.Dispose()
    $titleFont.Dispose(); $bodyFont.Dispose(); $mutedFont.Dispose()
    $titleBrush.Dispose(); $bodyBrush.Dispose(); $mutedBrush.Dispose()
    $g.Dispose(); $bmp.Dispose()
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
    $splashPath = Join-Path $releaseRoot 'splash.png'
    New-SplashImage $root $splashPath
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
        --splashImage $splashPath `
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
