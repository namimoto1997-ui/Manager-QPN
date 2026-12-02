#!/usr/bin/env bash
# Reproducible dev environment bootstrap for QPN Manager (Linux build host).
# Windows is required for the WPF presentation project (Session 04).
set -euo pipefail
DOTNET_DIR="${DOTNET_DIR:-$HOME/.dotnet}"
if [ ! -x "$DOTNET_DIR/dotnet" ]; then
  curl -fsSL https://dot.net/v1/dotnet-install.sh -o /tmp/dotnet-install.sh
  bash /tmp/dotnet-install.sh --channel 10.0 --install-dir "$DOTNET_DIR"
fi
export DOTNET_ROOT="$DOTNET_DIR"
export PATH="$DOTNET_DIR:$PATH"
dotnet --version
dotnet restore QpnManager.Core.slnx
dotnet build QpnManager.Core.slnx -c Release --no-restore
dotnet test QpnManager.Core.slnx -c Release --no-build
