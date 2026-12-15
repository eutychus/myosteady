#!/usr/bin/env bash
# Restores, builds, tests, runs the synthetic benchmark smoke, and compile-checks the Store flavor.
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"

if [ -x "$ROOT/.tools/dotnet/dotnet" ]; then
  export DOTNET_ROOT="$ROOT/.tools/dotnet"
  export PATH="$ROOT/.tools/dotnet:$PATH"
elif [ -x "$HOME/.dotnet/dotnet" ]; then
  export DOTNET_ROOT="$HOME/.dotnet"
  export PATH="$HOME/.dotnet:$PATH"
fi

export DOTNET_CLI_TELEMETRY_OPTOUT=1
export DOTNET_NOLOGO=1
mkdir -p artifacts

echo "== restore =="
dotnet restore Myosteady.sln

echo "== build (Release) =="
dotnet build Myosteady.sln -c Release --no-restore -warnaserror

echo "== tests =="
dotnet test tests/Myosteady.Core.Tests/Myosteady.Core.Tests.csproj -c Release --no-build -v minimal

echo "== synthetic benchmark smoke =="
dotnet run --project tools/Myosteady.Sim/Myosteady.Sim.csproj -c Release --no-build -- --out artifacts/benchmark-table.md
cat artifacts/benchmark-table.md

echo "== Store flavor compile check =="
dotnet build src/Myosteady.App/Myosteady.App.csproj -c Release -p:StoreBuild=true -v minimal

echo "All checks passed."
