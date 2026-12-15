# Installs the .NET 10 SDK for the current user if no suitable dotnet is on PATH.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
if ($dotnet) {
    $sdks = & dotnet --list-sdks 2>$null
    if ($sdks -match '^10\.') {
        Write-Host "Using system dotnet: $($dotnet.Source)"
        exit 0
    }
}

$installDir = Join-Path $root '.tools\dotnet'
$localDotnet = Join-Path $installDir 'dotnet.exe'
if (Test-Path $localDotnet) {
    $sdks = & $localDotnet --list-sdks 2>$null
    if ($sdks -match '^10\.') {
        Write-Host "Using local dotnet: $localDotnet"
        exit 0
    }
}

Write-Host "Installing .NET 10 SDK into $installDir ..."
New-Item -ItemType Directory -Force -Path $installDir | Out-Null
$script = Join-Path ([IO.Path]::GetTempPath()) 'dotnet-install.ps1'
Invoke-WebRequest -UseBasicParsing 'https://dot.net/v1/dotnet-install.ps1' -OutFile $script
& $script -Channel 10.0 -InstallDir $installDir -NoPath
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Host "Installed $(& $localDotnet --version)"
