# Publishes an unsigned self-contained win-x64 build into artifacts\publish.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'

dotnet publish src/Myosteady.App/Myosteady.App.csproj -c Release -r win-x64 --self-contained true -o artifacts/publish
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Host "Published to $root\artifacts\publish. This local build is unsigned."
