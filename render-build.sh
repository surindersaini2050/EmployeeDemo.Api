#!/usr/bin/env bash
set -euo pipefail

DOTNET_INSTALL_DIR="/tmp/dotnet"
mkdir -p "${DOTNET_INSTALL_DIR}"

if [ ! -x "${DOTNET_INSTALL_DIR}/dotnet" ]; then
  curl -sSL https://dot.net/v1/dotnet-install.sh -o "${DOTNET_INSTALL_DIR}/dotnet-install.sh"
  chmod +x "${DOTNET_INSTALL_DIR}/dotnet-install.sh"
  "${DOTNET_INSTALL_DIR}/dotnet-install.sh" --channel 10.0 --install-dir "${DOTNET_INSTALL_DIR}" --no-path
fi

export DOTNET_ROOT="${DOTNET_INSTALL_DIR}"
export PATH="${DOTNET_INSTALL_DIR}:${PATH}"
export DOTNET_CLI_TELEMETRY_OPTOUT=1
export DOTNET_NOLOGO=1

dotnet --version
dotnet publish EmployeeDemo.Api.csproj -c Release -r linux-x64 --self-contained true -o ./publish
chmod +x ./publish/EmployeeDemo.Api
