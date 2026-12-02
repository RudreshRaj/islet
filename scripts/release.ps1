# Publishes a release: sets the version, tests, builds the self-contained app, zips it, tags and uploads to GitHub.
# Installed copies pick it up through the in-app updater. Usage: scripts\release.ps1 -Version 0.3.0 -Notes "What changed"
param(
    [Parameter(Mandatory)][string]$Version,
    [string]$Notes = ''
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$repo = 'RudreshRaj/islet'
$tag = "v$Version"
Set-Location $root

if (git status --porcelain) { throw 'Commit or stash your changes first.' }
if (git tag --list $tag) { throw "$tag already exists." }

$props = Join-Path $root 'Directory.Build.props'
(Get-Content $props -Raw) -replace '<Version>[^<]+</Version>', "<Version>$Version</Version>" | Set-Content $props -NoNewline

dotnet test (Join-Path $root 'Islet.slnx') -c Release
if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }

$out = Join-Path $root "artifacts\release\$tag"
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
dotnet publish (Join-Path $root 'src\Islet.App') -c Release -r win-x64 --self-contained `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o $out
if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }

$zip = Join-Path $root 'artifacts\release\Islet-win-x64.zip'
if (Test-Path $zip) { Remove-Item $zip }
Compress-Archive -Path (Join-Path $out '*') -DestinationPath $zip

git add $props
git commit -m "Release $tag"
git tag $tag
git push origin HEAD $tag

if (-not $Notes) { $Notes = "Islet $Version" }
gh release create $tag $zip --repo $repo --title "Islet $Version" --notes $Notes
"Released $tag"
