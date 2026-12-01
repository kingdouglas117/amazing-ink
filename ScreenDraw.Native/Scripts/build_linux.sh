#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."

echo "[1/1] Publishing self-contained single-file Linux x64 binary..."
dotnet publish ScreenDraw.csproj -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish/linux-x64
chmod +x publish/linux-x64/AmazingInk
echo "Done! Linux binary ready at: ScreenDraw.Native/publish/linux-x64/AmazingInk"
