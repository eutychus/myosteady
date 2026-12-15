# Builds an unsigned Velopack per-user installer locally on Windows.
# Requires the .NET 10 SDK. Output goes to artifacts\releases.
param(
    [string]$Channel = 'stable',
    [string]$VelopackVersion = '1.2.161'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'

[xml]$props = Get-Content (Join-Path $root 'Directory.Build.props')
$version = ($props.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ } | Select-Object -First 1)
if (-not $version) { throw 'Version was not found in Directory.Build.props.' }

$publishDir = Join-Path $root 'artifacts\publish'
$releaseDir = Join-Path $root 'artifacts\releases'
if (Test-Path $publishDir) { Remove-Item -Recurse -Force $publishDir }
if (Test-Path $releaseDir) { Remove-Item -Recurse -Force $releaseDir }

& (Join-Path $PSScriptRoot 'build-local.ps1')
if ($LASTEXITCODE -ne 0 -and -not $?) { exit 1 }

$toolDir = Join-Path $root '.tools\vpk'
if (-not (Test-Path (Join-Path $toolDir 'vpk.exe'))) {
    New-Item -ItemType Directory -Force -Path $toolDir | Out-Null
    dotnet tool install vpk --version $VelopackVersion --tool-path $toolDir
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
$vpk = Join-Path $toolDir 'vpk.exe'
$notes = Join-Path $root "docs\releases\v$version.md"
$arguments = @(
    'pack',
    '-u', 'Myosteady',
    '-v', $version,
    '-p', $publishDir,
    '-e', 'Myosteady.exe',
    '-i', (Join-Path $root 'assets\icon.ico'),
    '--packTitle', 'Myosteady',
    '--packAuthors', 'Brad Murray and Myosteady contributors',
    '-c', $Channel,
    '-o', $releaseDir
)
if (Test-Path $notes) { $arguments += @('--releaseNotes', $notes) }

& $vpk @arguments
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Get-ChildItem $releaseDir | Format-Table Name, Length
Write-Host "Unsigned local package created in $releaseDir"
