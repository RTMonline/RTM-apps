# Builds RTMsharp. Run from the app folder:
#   powershell -ExecutionPolicy Bypass -File build-release.ps1
#
# 1. app\publish                        - YOUR test copy (keeps your config.json and logs).
# 2. ..\releases\RTMsharp-<version>\    - a CLEAN copy to share (no config, no logs), built from scratch,
#    ..\releases\RTMsharp-<version>.zip   plus README.txt and THIRD-PARTY-NOTICES.txt. This is what is shared.
#
# The version comes from <Version> in RTMsharp.csproj. A released version is never overwritten:
# bump <Version> (and CHANGELOG.md) first, or pass -Overwrite to rebuild an unshared package.
# Keep this file ASCII-only (Windows PowerShell 5.1 misreads UTF-8 without a BOM).

param([switch]$Overwrite)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

[xml]$proj = Get-Content RTMsharp.csproj
$full = ($proj.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version
$parts = $full.Split('.')
$version = if ($parts.Count -ge 3 -and $parts[2] -ne '0') { $full } else { "$($parts[0]).$($parts[1])" }

$releases = Join-Path (Split-Path $PSScriptRoot -Parent) 'releases'
$name = "RTMsharp-$version"
$stage = Join-Path $releases $name
$zip = Join-Path $releases "$name.zip"

if ((Test-Path $zip) -and -not $Overwrite) {
    Write-Host "Release $name already exists: $zip" -ForegroundColor Yellow
    Write-Host "Bump <Version> in RTMsharp.csproj (and add it to CHANGELOG.md), or run with -Overwrite." -ForegroundColor Yellow
    exit 1
}

# 1. Your own test copy.
dotnet publish RTMsharp.csproj -c Release -o publish
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }

# 2. The clean package, published into an empty folder so nothing stale or personal gets in.
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Force $releases | Out-Null
dotnet publish RTMsharp.csproj -c Release -o $stage
if ($LASTEXITCODE -ne 0) { throw "dotnet publish (package) failed" }

foreach ($personal in 'config.json', 'logs', 'selftest-scratch', 'shadow') {
    $p = Join-Path $stage $personal
    if (Test-Path $p) { Remove-Item $p -Recurse -Force }
}
(Get-Content release-readme.txt -Raw).Replace('{VERSION}', $version) | Set-Content (Join-Path $stage 'README.txt') -Encoding ASCII
Copy-Item THIRD-PARTY-NOTICES.txt (Join-Path $stage 'THIRD-PARTY-NOTICES.txt')

if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip

Write-Host ""
Write-Host "Done. Version $version" -ForegroundColor Green
Write-Host "  Your test copy:     $(Join-Path $PSScriptRoot 'publish')"
Write-Host "  Share with friends: $zip"
