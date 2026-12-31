#!/usr/bin/env bash
# Real startup-hook integration test for OsuAutoTap.
#
# Builds the hook and a net10.0 integration host, then launches the host with
#   DOTNET_STARTUP_HOOKS=<stage>/hook/OsuAutoTap.dll
#   OSU_AUTOTAP_OSU_DIR=<official osu!lazer 2026.1223.1 app directory>
# so the hook runs for real before Main. The host then verifies:
#   * the hook logs a successful Harmony patch of OsuRuleset.CreateDrawableRulesetWith,
#   * Harmony reports that method as patched by 'osuautotap.local' with one postfix,
#   * CreateDrawableRulesetWith attaches AutoTapComponent to Overlays for standard play,
#   * CreateDrawableRulesetWith skips it when Relax / Autoplay / Autopilot is selected.
#
# Usage: run-integration-test.sh [osu_app_dir]
#   osu_app_dir defaults to $OSU_AUTOTAP_OSU_DIR, then the extracted release folder used
#   while developing on-device.
#
# Platform note: Harmony 2.4.x detours through MonoMod.Core, which has no Android/bionic
# backend. On Android this script delegates to run-integration-test-android-proot.sh, which
# runs the same check inside a glibc userland (proot-distro Ubuntu + linux-arm64 .NET).
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT_DIR="$(cd "$SCRIPT_DIR/.." && pwd)"
OSU_DIR="${1:-${OSU_AUTOTAP_OSU_DIR:-/data/user/0/ai.antigem/files/usr/tmp/osu-work/pkg/lib/app}}"

if [ "$(uname -o 2>/dev/null || true)" = "Android" ]; then
  if command -v proot-distro >/dev/null 2>&1; then
    exec bash "$SCRIPT_DIR/run-integration-test-android-proot.sh" "$OSU_DIR"
  fi
  echo "error: Harmony/MonoMod native detours are not supported on Android/bionic." >&2
  echo "       Run this check on a glibc Linux or Windows machine (MonoMod supports those)." >&2
  exit 2
fi

if [ ! -d "$OSU_DIR" ]; then
  echo "error: osu! app dir not found: $OSU_DIR" >&2
  exit 2
fi
for required in osu.Game.dll osu.Game.Rulesets.Osu.dll osu.Framework.dll osuTK.dll; do
  if [ ! -f "$OSU_DIR/$required" ]; then
    echo "error: $required not found in $OSU_DIR" >&2
    exit 2
  fi
done

if [ -z "${DOTNET_ROOT:-}" ] && [ -x /data/user/0/ai.antigem/files/usr/lib/dotnet/dotnet ]; then
  export DOTNET_ROOT=/data/user/0/ai.antigem/files/usr/lib/dotnet
fi

if [ -n "${AUTOTAP_DOTNET:-}" ]; then
  DOTNET_BIN="$AUTOTAP_DOTNET"
elif [ -n "${DOTNET_ROOT:-}" ] && [ -x "$DOTNET_ROOT/dotnet" ]; then
  DOTNET_BIN="$DOTNET_ROOT/dotnet"
else
  DOTNET_BIN="$(command -v dotnet)"
fi

STAGE="$(mktemp -d "${TMPDIR:-/tmp}/osuautotap-integration.XXXXXX")"
trap 'rm -rf "$STAGE"' EXIT

echo ">> building hook + integration host (Release)"
"$DOTNET_BIN" build "$ROOT_DIR/src/OsuAutoTap/OsuAutoTap.csproj" -c Release --nologo -v quiet
"$DOTNET_BIN" build "$ROOT_DIR/src/OsuAutoTap.IntegrationHost/OsuAutoTap.IntegrationHost.csproj" -c Release --nologo -v quiet

mkdir -p "$STAGE/hook" "$STAGE/host"
# Copy the hook and every dependency it ships (Harmony + its support assemblies).
cp "$ROOT_DIR/src/OsuAutoTap/bin/Release/net10.0/"*.dll "$STAGE/hook/"
cp "$ROOT_DIR/src/OsuAutoTap.IntegrationHost/bin/Release/net10.0/OsuAutoTap.IntegrationHost.dll" "$STAGE/host/"
cp "$ROOT_DIR/src/OsuAutoTap.IntegrationHost/bin/Release/net10.0/OsuAutoTap.IntegrationHost.deps.json" "$STAGE/host/"
cp "$ROOT_DIR/src/OsuAutoTap.IntegrationHost/bin/Release/net10.0/OsuAutoTap.IntegrationHost.runtimeconfig.json" "$STAGE/host/"

echo ">> launching integration host with DOTNET_STARTUP_HOOKS=$STAGE/hook/OsuAutoTap.dll"
cd "$STAGE/host"
DOTNET_STARTUP_HOOKS="$STAGE/hook/OsuAutoTap.dll" \
OSU_AUTOTAP_OSU_DIR="$OSU_DIR" \
"$DOTNET_BIN" OsuAutoTap.IntegrationHost.dll "$STAGE/hook" "$OSU_DIR"
