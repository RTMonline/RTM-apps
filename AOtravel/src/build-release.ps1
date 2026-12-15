# Builds a Travel release package. Run from the app folder:
#   powershell -ExecutionPolicy Bypass -File build-release.ps1
#
# 1. Builds TravelPlugin and ConfigTest from scratch (Release).
# 2. Runs the self-test (ConfigTest.exe must print PASS and exit 0).
# 3. Checks that the built DLL carries the version from <Version> in TravelPlugin.csproj.
# 4. Writes ..\releases\Travel-<version>\ and ..\releases\Travel-<version>.zip:
#      Travel\TravelPlugin.dll, Travel\UI\TravelWindow.xml, README-FIRST.txt
#    The zip is what you give to friends.
#
# A released version is never overwritten: bump <Version> (and CHANGELOG.md) first,
# or pass -Overwrite to rebuild a package that has NOT been shared yet.
# -ReleasesDir lets a test run write somewhere else.
# Keep this file ASCII-only (Windows PowerShell 5.1 misreads UTF-8 without a BOM).

param([switch]$Overwrite, [string]$ReleasesDir)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

[xml]$proj = Get-Content 'TravelPlugin\TravelPlugin.csproj'
$full = ($proj.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version
$parts = $full.Split('.')
$version = if ($parts.Count -ge 3 -and $parts[2] -ne '0') { $full } else { "$($parts[0]).$($parts[1])" }

if (-not $ReleasesDir) { $ReleasesDir = Join-Path (Split-Path $PSScriptRoot -Parent) 'releases' }
$name = "Travel-$version"
$stage = Join-Path $ReleasesDir $name
$zip = Join-Path $ReleasesDir "$name.zip"

if (((Test-Path $zip) -or (Test-Path $stage)) -and -not $Overwrite) {
    Write-Host "Release $name already exists in $ReleasesDir" -ForegroundColor Yellow
    Write-Host "Bump <Version> in TravelPlugin\TravelPlugin.csproj (and add it to CHANGELOG.md), or run with -Overwrite." -ForegroundColor Yellow
    exit 1
}

# 1. Clean build of the plugin and the self-test (ConfigTest builds TravelPlugin through its project reference).
foreach ($d in 'TravelPlugin\bin', 'TravelPlugin\obj', 'ConfigTest\bin', 'ConfigTest\obj') {
    if (Test-Path $d) { Remove-Item $d -Recurse -Force }
}
dotnet build 'ConfigTest\ConfigTest.csproj' -c Release
if ($LASTEXITCODE -ne 0) { throw "dotnet build failed" }

# 2. Self-test.
& 'ConfigTest\bin\Release\net48\ConfigTest.exe' | Select-Object -Last 1
if ($LASTEXITCODE -ne 0) { throw "Self-test (ConfigTest) failed" }

# 3. Version in the built DLL.
$dll = Join-Path $PSScriptRoot 'TravelPlugin\bin\Release\TravelPlugin.dll'
$xml = Join-Path $PSScriptRoot 'TravelPlugin\bin\Release\UI\TravelWindow.xml'
$fileVersion = (Get-Item $dll).VersionInfo.FileVersion
if (-not $fileVersion.StartsWith("$version.") -and $fileVersion -ne $version) {
    throw "DLL file version $fileVersion does not match csproj version $version"
}
if (-not (Test-Path $xml)) { throw "UI\TravelWindow.xml missing from the build output" }

# 4. Package.
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Force (Join-Path $stage 'Travel\UI') | Out-Null
Copy-Item $dll (Join-Path $stage 'Travel')
Copy-Item $xml (Join-Path $stage 'Travel\UI')
(Get-Content 'release-readme.txt' -Raw).Replace('{VERSION}', $version) | Set-Content (Join-Path $stage 'README-FIRST.txt') -Encoding ASCII

if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip

Write-Host ""
Write-Host "Done. Travel $version (DLL file version $fileVersion), self-test PASS" -ForegroundColor Green
Write-Host "  Folder:             $stage"
Write-Host "  Share with friends: $zip"
