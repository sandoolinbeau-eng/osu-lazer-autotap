#!/usr/bin/env bash
# On-device (Android/Termux) launcher for the real startup-hook integration test.
#
# Harmony 2.4.x detours via MonoMod.Core, whose OS detection classifies this device as
# Android (because /system/build.prop exists) and whose Android backend is not implemented.
# This script therefore runs the same integration host inside the proot-distro "ubuntu"
# container using the glibc linux-arm64 .NET runtime, and bind-mounts an empty directory over
# /system so MonoMod detects Linux and uses its working Linux/arm64 detour backend.
#
# Requirements on this device:
#   * proot-distro with the "ubuntu" container installed (aarch64, glibc)
#   * network access the first time (downloads the ~34 MB linux-arm64 .NET 10 runtime into
#     the container at /opt/dotnet)
#
# Usage: run-integration-test-android-proot.sh [osu_app_dir]
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT_DIR="$(cd "$SCRIPT_DIR/.." && pwd)"
OSU_DIR="${1:-${OSU_AUTOTAP_OSU_DIR:-/data/user/0/ai.antigem/files/usr/tmp/osu-work/pkg/lib/app}}"
WORK_ROOT="${AUTOTAP_WORK_DIR:-/data/user/0/ai.antigem/files/usr/tmp/osu-autotap-integration}"
RUNTIME_URL="https://builds.dotnet.microsoft.com/dotnet/Runtime/10.0.16/dotnet-runtime-10.0.16-linux-arm64.tar.gz"

if ! command -v proot-distro >/dev/null 2>&1; then
  echo "error: proot-distro not found; cannot run the glibc-hosted integration test on this device." >&2
  exit 2
fi
if [ ! -d "$OSU_DIR" ]; then
  echo "error: osu! app dir not found: $OSU_DIR" >&2
  exit 2
fi
if [ ! -f "$OSU_DIR/osu.Game.Rulesets.Osu.dll" ]; then
  echo "error: osu.Game.Rulesets.Osu.dll not found in $OSU_DIR" >&2
  exit 2
fi

if [ -z "${DOTNET_ROOT:-}" ] && [ -x /data/user/0/ai.antigem/files/usr/lib/dotnet/dotnet ]; then
  export DOTNET_ROOT=/data/user/0/ai.antigem/files/usr/lib/dotnet
fi
if [ -n "${DOTNET_ROOT:-}" ] && [ -x "$DOTNET_ROOT/dotnet" ]; then
  DOTNET_BIN="$DOTNET_ROOT/dotnet"
else
  DOTNET_BIN="$(command -v dotnet)"
fi

to_guest() {
  local p="$1"
  case "$p" in
    /data/user/0/*) printf '/data/data/%s\n' "${p#/data/user/0/}" ;;
    *) printf '%s\n' "$p" ;;
  esac
}

case "$WORK_ROOT" in
  /data/user/0/*) ;;
  *)
    echo "error: AUTOTAP_WORK_DIR must live under /data/user/0 so the container can see it: $WORK_ROOT" >&2
    exit 2
    ;;
esac

echo ">> building hook + integration host (Release)"
"$DOTNET_BIN" build "$ROOT_DIR/src/OsuAutoTap/OsuAutoTap.csproj" -c Release --nologo -v quiet
"$DOTNET_BIN" build "$ROOT_DIR/src/OsuAutoTap.IntegrationHost/OsuAutoTap.IntegrationHost.csproj" -c Release --nologo -v quiet

rm -rf "$WORK_ROOT"
mkdir -p "$WORK_ROOT/hook" "$WORK_ROOT/host" "$WORK_ROOT/emptysys"
cp "$ROOT_DIR/src/OsuAutoTap/bin/Release/net10.0/"*.dll "$WORK_ROOT/hook/"
cp "$ROOT_DIR/src/OsuAutoTap.IntegrationHost/bin/Release/net10.0/OsuAutoTap.IntegrationHost.dll" "$WORK_ROOT/host/"
cp "$ROOT_DIR/src/OsuAutoTap.IntegrationHost/bin/Release/net10.0/OsuAutoTap.IntegrationHost.deps.json" "$WORK_ROOT/host/"
cp "$ROOT_DIR/src/OsuAutoTap.IntegrationHost/bin/Release/net10.0/OsuAutoTap.IntegrationHost.runtimeconfig.json" "$WORK_ROOT/host/"

echo ">> preparing Ubuntu container (linux-arm64 .NET runtime + glibc)"
proot-distro login ubuntu -- /bin/sh -c "
set -e
if [ ! -x /opt/dotnet/dotnet ]; then
  echo '>> downloading linux-arm64 .NET 10 runtime into container /opt/dotnet'
  mkdir -p /opt/dotnet
  curl -fsSL --retry 3 -o /tmp/dotnet-runtime-linux-arm64.tar.gz '$RUNTIME_URL'
  tar -xzf /tmp/dotnet-runtime-linux-arm64.tar.gz -C /opt/dotnet
  rm -f /tmp/dotnet-runtime-linux-arm64.tar.gz
fi
/opt/dotnet/dotnet --list-runtimes | grep -q 'Microsoft.NETCore.App 10\.' || { echo 'error: .NET 10 runtime missing in container' >&2; exit 2; }
"

GUEST_STAGE="$(to_guest "$WORK_ROOT")"
GUEST_OSU="$(to_guest "$OSU_DIR")"

echo ">> launching integration host inside Ubuntu container (Linux/glibc arm64, /system hidden)"
echo "   DOTNET_STARTUP_HOOKS=$GUEST_STAGE/hook/OsuAutoTap.dll"
echo "   OSU_AUTOTAP_OSU_DIR=$GUEST_OSU"
proot-distro login ubuntu -b "$WORK_ROOT/emptysys:/system" -- /bin/sh -c "
cd '$GUEST_STAGE/host' || exit 2
DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 \
DOTNET_STARTUP_HOOKS='$GUEST_STAGE/hook/OsuAutoTap.dll' \
OSU_AUTOTAP_OSU_DIR='$GUEST_OSU' \
/opt/dotnet/dotnet OsuAutoTap.IntegrationHost.dll '$GUEST_STAGE/hook' '$GUEST_OSU'
"
