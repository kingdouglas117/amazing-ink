#!/usr/bin/env bash
cd "$(dirname "$0")"
echo "Installing PyInstaller and dependencies for Linux..."
python3 -m pip install --user PyQt6 pynput keyboard pyinstaller
python3 -m PyInstaller --noconsole --onefile --name "screen-draw" screen_draw.pyw
echo "Done! Your standalone Linux binary is in ./dist/screen-draw"
