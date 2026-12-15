# Build, check and zip an AO Launcher release into ..\releases\AOlauncher-vX.Y.zip
#
#   powershell -ExecutionPolicy Bypass -File release.ps1           real release
#   powershell -ExecutionPolicy Bypass -File release.ps1 -DryRun   test run, zip goes to %TEMP%
#
# A real release requires: a clean git tree, HEAD tagged vX.Y (matching <Version> in the
# .csproj), and no existing zip for that version (a shared version is never rebuilt).
# The zip holds only the program, README, LICENSE and CHANGELOG - never any user data.

param([switch]$DryRun)
$ErrorActionPreference = 'Stop'

$app  = $PSScriptRoot
$root = Split-Path $app -Parent

# ---- version ----
[xml]$proj = Get-Content (Join-Path $app 'AoLauncher.csproj')
$ver = @($proj.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ })[0]
if (-not $ver) { throw 'No <Version> in AoLauncher.csproj' }
$short = (($ver -split '\.')[0..1]) -join '.'
$name  = "AOlauncher-v$short"
Write-Host "Version $ver -> $name"

if ($DryRun) { $outDir = Join-Path $env:TEMP 'AOlauncher-dryrun' } else { $outDir = Join-Path $root 'releases' }
$zip = Join-Path $outDir "$name.zip"
if (Test-Path $zip) {
    if ($DryRun) { Remove-Item $zip -Force }
    else { throw "$zip already exists. A shared version is never rebuilt: bump the version." }
}

# ---- git state ----
Push-Location $app
try {
    $dirty = git status --porcelain
    $tags  = @(git tag --points-at HEAD)
    $head  = git rev-parse --short HEAD
} finally { Pop-Location }
$problems = @()
if ($dirty) { $problems += 'git working tree has uncommitted changes' }
if ($tags -notcontains "v$short") { $problems += "HEAD ($head) is not tagged v$short" }
if ($problems.Count -gt 0) {
    if ($DryRun) { $problems | ForEach-Object { Write-Warning "$_ (ignored in -DryRun)" } }
    else { throw ('Not releasing: ' + ($problems -join '; ')) }
}

# ---- fresh build ----
$build = Join-Path $env:TEMP "AOlauncher-build-$short"
if (Test-Path $build) { Remove-Item $build -Recurse -Force }
dotnet build (Join-Path $app 'AoLauncher.csproj') -c Release -o $build --nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
$exe = Join-Path $build 'AoLauncher.exe'

# ---- self-test ----
$report = Join-Path $build 'selftest.txt'
$p = Start-Process $exe -ArgumentList '--self-test', '--out', "`"$report`"" -Wait -PassThru
Get-Content $report | Write-Host
if ($p.ExitCode -ne 0) { throw "Self-test failed (exit $($p.ExitCode))" }

# ---- version stamped in the exe ----
$vi = (Get-Item $exe).VersionInfo
Write-Host "Exe FileVersion $($vi.FileVersion), ProductVersion $($vi.ProductVersion)"
if (-not $vi.FileVersion.StartsWith($ver)) { throw "Exe version $($vi.FileVersion) does not match $ver" }

# ---- stage ----
$stageRoot = Join-Path $env:TEMP 'AOlauncher-stage'
if (Test-Path $stageRoot) { Remove-Item $stageRoot -Recurse -Force }
$stage = Join-Path $stageRoot $name
New-Item -ItemType Directory -Force $stage | Out-Null
foreach ($f in 'AoLauncher.exe', 'AoLauncher.exe.config', 'Newtonsoft.Json.dll') {
    Copy-Item (Join-Path $build $f) $stage
}
# Text files for users: ASCII with CRLF line endings.
function Write-UserText($src, $dst) {
    $lines = Get-Content (Join-Path $app $src)
    [System.IO.File]::WriteAllText((Join-Path $stage $dst), (($lines -join "`r`n") + "`r`n"), [System.Text.Encoding]::ASCII)
}
Write-UserText 'README.txt'   'README.txt'
Write-UserText 'LICENSE.md'   'LICENSE.txt'
Write-UserText 'CHANGELOG.md' 'CHANGELOG.txt'

# Guard: nothing but the expected files may be shipped.
$expected = @('AoLauncher.exe', 'AoLauncher.exe.config', 'Newtonsoft.Json.dll', 'README.txt', 'LICENSE.txt', 'CHANGELOG.txt')
$actual = @(Get-ChildItem $stage -Recurse -File | ForEach-Object { $_.Name })
$extra = @($actual | Where-Object { $expected -notcontains $_ })
if ($extra.Count -gt 0 -or $actual.Count -ne $expected.Count) { throw "Unexpected staged files: $($actual -join ', ')" }

# ---- zip ----
New-Item -ItemType Directory -Force $outDir | Out-Null
Compress-Archive -Path $stage -DestinationPath $zip
Remove-Item $stageRoot -Recurse -Force
$hash = (Get-FileHash $zip -Algorithm SHA256).Hash
Write-Host ''
Write-Host "Release ready: $zip"
Write-Host "SHA256: $hash"
Get-ChildItem $zip | Select-Object Name, Length | Format-Table -AutoSize | Out-String | Write-Host
