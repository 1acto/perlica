<#
.SYNOPSIS
    Builds a Perlica release. With -Publish, pushes the tag so GitHub Actions builds and releases it.

.DESCRIPTION
    Reads the version from Directory.Build.props and checks that everything agrees with it:
    the CHANGELOG starts with that version, the working tree is clean, and the tag vX.Y.Z is on HEAD.
    Then it runs the tests, publishes a self-contained win-x64 build, zips it, and writes release notes
    (the CHANGELOG section plus the zip's SHA-256) into artifacts\.

    Without -Publish nothing leaves this machine: use it to try the build before releasing.
    With -Publish it then pushes the branch and the tag. Pushing a v* tag starts
    .github/workflows/release.yml, which runs this same script on GitHub and creates the release
    from that build, so every published zip is built by GitHub, not on someone's PC.

    See docs\VERSIONING.md for when to bump which number.

.EXAMPLE
    .\scripts\release.ps1 -Tag
    Tag HEAD if needed, build and check. Look at artifacts\ before publishing.

.EXAMPLE
    .\scripts\release.ps1 -Publish
#>
[CmdletBinding()]
param(
    # After a successful build, push the branch and tag. GitHub Actions does the rest.
    [switch]$Publish,
    # Create the vX.Y.Z tag on HEAD if it doesn't exist yet.
    [switch]$Tag,
    # Skip dotnet test.
    [switch]$SkipTests
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

function Fail($message) { Write-Host "x $message" -ForegroundColor Red; exit 1 }
function Step($message) { Write-Host "> $message" -ForegroundColor Cyan }
function Run {
    param([string]$Exe, [string[]]$Arguments)
    & $Exe @Arguments
    if ($LASTEXITCODE -ne 0) { Fail "$Exe $($Arguments -join ' ') failed with exit code $LASTEXITCODE" }
}

# ---- 1. What version is this? ----
[xml]$props = Get-Content (Join-Path $root 'Directory.Build.props')
$version = "$($props.Project.PropertyGroup.Version)".Trim()
if ($version -notmatch '^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$') { Fail "Version '$version' in Directory.Build.props isn't MAJOR.MINOR.PATCH" }
$tagName = "v$version"
$isPrerelease = $version.StartsWith('0.') -or $version.Contains('-')
Step "Releasing Perlica $version ($tagName)"

# ---- 2. Does the changelog start with it? ----
$changelogPath = Join-Path $root 'src\Perlica.App\CHANGELOG.md'
$lines = Get-Content $changelogPath -Encoding UTF8
$first = $lines | Where-Object { $_ -match '^# ' } | Select-Object -First 1
if ($first -ne "# Perlica $version") { Fail "CHANGELOG.md must start with '# Perlica $version' (found '$first')" }

# the section: from the first '# ' heading up to the next one (## subheadings stay in)
$start = [array]::IndexOf($lines, $first)
$end = $lines.Count
for ($i = $start + 1; $i -lt $lines.Count; $i++) { if ($lines[$i] -match '^# ') { $end = $i; break } }
$section = $lines[($start + 1)..($end - 1)]

# ---- 3. Is the tree clean and tagged? ----
$dirty = git status --porcelain
if ($dirty) { Fail "Working tree has uncommitted changes. Commit them first:`n$dirty" }

$head = (git rev-parse HEAD).Trim()
$tagged = git rev-parse -q --verify "refs/tags/$tagName^{commit}" 2>$null
if (-not $tagged) {
    if (-not $Tag) { Fail "Tag $tagName doesn't exist. Run again with -Tag to create it on HEAD." }
    Run git @('tag', '-a', $tagName, '-m', "Perlica $version")
    Write-Host "  created tag $tagName on $($head.Substring(0, 7))"
}
elseif ($tagged.Trim() -ne $head) {
    Fail "Tag $tagName points at $($tagged.Trim().Substring(0, 7)), not HEAD ($($head.Substring(0, 7)))."
}

# ---- 4. Tests ----
if (-not $SkipTests) {
    Step 'Running tests'
    Run dotnet @('test', '--project', 'tests\Perlica.Core.Tests', '-c', 'Release')
}

# ---- 5. Build ----
$artifacts = Join-Path $root 'artifacts'
$name = "Perlica-$version-win-x64"
$outDir = Join-Path $artifacts $name
$zip = Join-Path $artifacts "$name.zip"
$notesPath = Join-Path $artifacts "$name-notes.md"
foreach ($p in @($outDir, $zip, $notesPath)) { if (Test-Path $p) { Remove-Item $p -Recurse -Force } }

Step 'Publishing self-contained build'
Run dotnet @('publish', 'src\Perlica.App\Perlica.App.csproj', '--nologo', '-c', 'Release', '-r', 'win-x64',
    '--self-contained', 'true', '-p:DebugType=None', '-p:DebugSymbols=false', '-o', $outDir)

$exe = Join-Path $outDir 'Perlica.exe'
foreach ($required in @('Perlica.exe', 'Perlica.pri', 'CHANGELOG.md')) {
    if (-not (Test-Path (Join-Path $outDir $required))) { Fail "$required is missing from $outDir" }
}
$built = (Get-Item $exe).VersionInfo.ProductVersion
if (-not "$built".StartsWith($version)) { Fail "Perlica.exe says version '$built', expected $version" }

Step 'Zipping'
Compress-Archive -Path (Join-Path $outDir '*') -DestinationPath $zip -CompressionLevel Optimal
$hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant()
$sizeMb = [math]::Round((Get-Item $zip).Length / 1MB, 1)

# ---- 6. Notes ----
$notes = @()
$notes += $section
$notes += ''
$notes += '## Download'
$notes += ''
$notes += "Unzip ``$name.zip`` anywhere and run ``Perlica.exe``. Nothing else needs to be installed."
$notes += ''
$notes += 'The app isn''t signed yet, so Windows SmartScreen may warn the first time. Choose **More info**, then **Run anyway**.'
$notes += ''
$notes += "SHA-256: ``$hash``"
$notes += ''
$notes += 'Perlica is an unofficial tool and is not affiliated with the OptiScaler project.'
# trim blank lines at the start
while ($notes.Count -gt 0 -and [string]::IsNullOrWhiteSpace($notes[0])) { $notes = $notes[1..($notes.Count - 1)] }
[IO.File]::WriteAllLines($notesPath, [string[]]$notes, (New-Object Text.UTF8Encoding $false))

Write-Host ''
Write-Host "Built $name" -ForegroundColor Green
Write-Host "  zip    $zip ($sizeMb MB)"
Write-Host "  sha256 $hash"
Write-Host "  notes  $notesPath"

# on GitHub Actions, hand the paths to the release step
if ($env:GITHUB_OUTPUT) {
    Add-Content -Path $env:GITHUB_OUTPUT -Encoding utf8 -Value @(
        "version=$version", "tag=$tagName", "zip=$zip", "notes=$notesPath",
        "prerelease=$($isPrerelease.ToString().ToLowerInvariant())")
    exit 0
}

if (-not $Publish) {
    Write-Host ''
    Write-Host "Nothing was pushed. Try $exe, then run again with -Publish." -ForegroundColor Yellow
    exit 0
}

# ---- 7. Push; GitHub Actions builds and releases from the tag ----
$branch = (git rev-parse --abbrev-ref HEAD).Trim()
if ($branch -eq 'HEAD') { Fail 'HEAD is detached. Check out the branch you are releasing from.' }

Step "Pushing $branch and $tagName"
Run git @('push', 'origin', $branch)
Run git @('push', 'origin', $tagName)

$url = (git remote get-url origin).Trim() -replace '\.git$', ''
Write-Host ''
Write-Host "Pushed $tagName. GitHub Actions is building the release now:" -ForegroundColor Green
Write-Host "  $url/actions"
Write-Host "  It appears under $url/releases when the build finishes."
