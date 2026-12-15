#!/usr/bin/env bash
# Installs the .NET 10 SDK into .tools/dotnet if no suitable dotnet is available.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
LOCAL_DOTNET="$ROOT/.tools/dotnet"

if command -v dotnet >/dev/null 2>&1 && dotnet --list-sdks 2>/dev/null | grep -q '^10\.'; then
  echo "Using system dotnet: $(command -v dotnet)"
  exit 0
fi

if [ -x "$LOCAL_DOTNET/dotnet" ] && "$LOCAL_DOTNET/dotnet" --list-sdks | grep -q '^10\.'; then
  echo "Using local dotnet: $LOCAL_DOTNET/dotnet"
  exit 0
fi

echo "Installing .NET 10 SDK into $LOCAL_DOTNET ..."
mkdir -p "$LOCAL_DOTNET"
INSTALL_SCRIPT="$(mktemp)"
trap 'rm -f "$INSTALL_SCRIPT"' EXIT
curl -sSL https://dot.net/v1/dotnet-install.sh -o "$INSTALL_SCRIPT"
bash "$INSTALL_SCRIPT" --channel 10.0 --install-dir "$LOCAL_DOTNET" --no-path
echo "Installed $("$LOCAL_DOTNET/dotnet" --version)"
