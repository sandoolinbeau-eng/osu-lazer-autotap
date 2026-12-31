#!/usr/bin/env bash
# Builds the Windows release zip: dist/osu-lazer-autotap-2026.1223.1.zip
#
# Steps:
#   1. Build src/OsuAutoTap in Release.
#   2. Refresh bundle/hook/{OsuAutoTap.dll,0Harmony.dll} from the build output.
#   3. Stage bundle/ + README.md + LICENSE + THIRD_PARTY_NOTICES.md under a single
#      versioned top-level folder.
#   4. Zip it, verify the archive with unzip -t and write dist/SHA256SUMS.txt.
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT_DIR="$(cd "$SCRIPT_DIR/.." && pwd)"
RELEASE_NAME="osu-lazer-autotap-2026.1223.1"
DIST_DIR="$ROOT_DIR/dist"
STAGE_DIR="$DIST_DIR/stage"
PKG_DIR="$STAGE_DIR/$RELEASE_NAME"
ZIP_PATH="$DIST_DIR/$RELEASE_NAME.zip"

if [ -z "${DOTNET_ROOT:-}" ] && [ -x /data/user/0/ai.antigem/files/usr/lib/dotnet/dotnet ]; then
  export DOTNET_ROOT=/data/user/0/ai.antigem/files/usr/lib/dotnet
fi
if [ -n "${DOTNET_ROOT:-}" ] && [ -x "$DOTNET_ROOT/dotnet" ]; then
  DOTNET_BIN="$DOTNET_ROOT/dotnet"
else
  DOTNET_BIN="$(command -v dotnet)"
fi

echo ">> building hook (Release)"
"$DOTNET_BIN" build "$ROOT_DIR/src/OsuAutoTap/OsuAutoTap.csproj" -c Release --nologo -v quiet

BUILD_DIR="$ROOT_DIR/src/OsuAutoTap/bin/Release/net10.0"
cp "$BUILD_DIR/OsuAutoTap.dll" "$ROOT_DIR/bundle/hook/OsuAutoTap.dll"
cp "$BUILD_DIR/0Harmony.dll" "$ROOT_DIR/bundle/hook/0Harmony.dll"

echo ">> staging $RELEASE_NAME"
rm -rf "$STAGE_DIR"
mkdir -p "$PKG_DIR"
cp -r "$ROOT_DIR/bundle/." "$PKG_DIR/"
cp "$ROOT_DIR/README.md" "$ROOT_DIR/LICENSE" "$ROOT_DIR/THIRD_PARTY_NOTICES.md" "$PKG_DIR/"

# Normalise permissions so the zip does not carry host-specific modes.
find "$PKG_DIR" -type d -exec chmod 755 {} +
find "$PKG_DIR" -type f -exec chmod 644 {} +

# Sanity checks on the staged payload.
for required in \
  "Install.bat" "Uninstall.bat" "Launch osu! with AutoTap.bat" \
  "README.md" "LICENSE" "THIRD_PARTY_NOTICES.md" \
  "scripts/common.ps1" "scripts/install.ps1" "scripts/launch.ps1" "scripts/uninstall.ps1" \
  "hook/OsuAutoTap.dll" "hook/0Harmony.dll" "hook/config.ini"; do
  if [ ! -f "$PKG_DIR/$required" ]; then
    echo "error: staged package is missing $required" >&2
    exit 1
  fi
done
# Only the hook and Harmony belong in hook/ — never osu! reference assemblies.
unexpected="$(find "$PKG_DIR/hook" -maxdepth 1 -type f ! -name 'OsuAutoTap.dll' ! -name '0Harmony.dll' ! -name 'config.ini' -print)"
if [ -n "$unexpected" ]; then
  echo "error: unexpected files in hook/: $unexpected" >&2
  exit 1
fi

echo ">> creating zip"
mkdir -p "$DIST_DIR"
rm -f "$ZIP_PATH"
( cd "$STAGE_DIR" && zip -r -X -q "$ZIP_PATH" "$RELEASE_NAME" )

echo ">> verifying zip"
unzip -t -q "$ZIP_PATH"
unzip -l "$ZIP_PATH"

HASH="$(sha256sum "$ZIP_PATH" | awk '{print $1}')"
printf '%s  %s\n' "$HASH" "$(basename "$ZIP_PATH")" > "$DIST_DIR/SHA256SUMS.txt"
rm -rf "$STAGE_DIR"

echo
echo "Built: $ZIP_PATH"
echo "Size : $(stat -c %s "$ZIP_PATH") bytes"
echo "SHA-256: $HASH"
