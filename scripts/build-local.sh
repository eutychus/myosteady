#!/usr/bin/env bash
# Publishes an unsigned self-contained win-x64 build into artifacts/publish.
# Packaging the installer (Setup.exe) requires Windows and scripts/package-local.ps1.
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

dotnet publish src/Myosteady.App/Myosteady.App.csproj -c Release -r win-x64 --self-contained true -o artifacts/publish
echo "Published to $ROOT/artifacts/publish. This local build is unsigned."
