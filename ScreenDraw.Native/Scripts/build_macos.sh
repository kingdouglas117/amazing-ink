#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."

ARCH="${1:-osx-arm64}"
OUT_DIR="publish/${ARCH}"
APP_DIR="publish/Screen Draw.app"

echo "[1/3] Publishing self-contained macOS binary (${ARCH})..."
dotnet publish ScreenDraw.csproj -c Release -r "${ARCH}" --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o "${OUT_DIR}"

echo "[2/3] Packaging macOS .app bundle..."
rm -rf "${APP_DIR}"
mkdir -p "${APP_DIR}/Contents/MacOS" "${APP_DIR}/Contents/Resources"
cp "Scripts/Info.plist" "${APP_DIR}/Contents/Info.plist"
cp "${OUT_DIR}/ScreenDraw" "${APP_DIR}/Contents/MacOS/ScreenDraw"
chmod +x "${APP_DIR}/Contents/MacOS/ScreenDraw"
if [ -f "../app_icon.png" ]; then
  cp "../app_icon.png" "${APP_DIR}/Contents/Resources/app_icon.png"
fi

echo "[3/3] Done! macOS app bundle ready at: ScreenDraw.Native/${APP_DIR}"
echo "Note: For global hotkeys on macOS, grant Screen Draw Accessibility permission in System Settings -> Privacy & Security -> Accessibility."
