# Restores, builds, tests, runs the synthetic benchmark smoke, and compile-checks the Store flavor.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

if (Test-Path (Join-Path $root '.tools\dotnet\dotnet.exe')) {
    $env:DOTNET_ROOT = Join-Path $root '.tools\dotnet'
    $env:PATH = "$env:DOTNET_ROOT;$env:PATH"
}

$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
New-Item -ItemType Directory -Force -Path (Join-Path $root 'artifacts') | Out-Null

function Invoke-Checked([string]$Label, [scriptblock]$Action) {
    Write-Host "== $Label =="
    & $Action
    if ($LASTEXITCODE -ne 0) {
        throw "$Label failed with exit code $LASTEXITCODE"
    }
}

Invoke-Checked 'restore' { dotnet restore Myosteady.sln }
Invoke-Checked 'build (Release)' { dotnet build Myosteady.sln -c Release --no-restore -warnaserror }
Invoke-Checked 'tests' { dotnet test tests/Myosteady.Core.Tests/Myosteady.Core.Tests.csproj -c Release --no-build -v minimal }
Invoke-Checked 'synthetic benchmark smoke' { dotnet run --project tools/Myosteady.Sim/Myosteady.Sim.csproj -c Release --no-build -- --out artifacts/benchmark-table.md }
Get-Content artifacts/benchmark-table.md | ForEach-Object { Write-Host $_ }
Invoke-Checked 'Store flavor compile check' { dotnet build src/Myosteady.App/Myosteady.App.csproj -c Release -p:StoreBuild=true -v minimal }

Write-Host 'All checks passed.'
