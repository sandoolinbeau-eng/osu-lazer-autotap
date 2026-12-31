#!/usr/bin/env bash
# Builds and runs the pure AutoTapEngine / AutoTapConfig unit tests.
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

if [ -z "${DOTNET_ROOT:-}" ] && [ -x /data/user/0/ai.antigem/files/usr/lib/dotnet/dotnet ]; then
  export DOTNET_ROOT=/data/user/0/ai.antigem/files/usr/lib/dotnet
fi

if [ -n "${DOTNET_ROOT:-}" ] && [ -x "$DOTNET_ROOT/dotnet" ]; then
  DOTNET_BIN="$DOTNET_ROOT/dotnet"
else
  DOTNET_BIN="$(command -v dotnet)"
fi

"$DOTNET_BIN" run --project "$SCRIPT_DIR/OsuAutoTap.Tests/OsuAutoTap.Tests.csproj" -c Release
