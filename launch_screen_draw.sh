#!/usr/bin/env bash
cd "$(dirname "$0")"
echo "Checking Python dependencies for Screen Draw (Linux)..."
python3 -m pip install --user PyQt6 pynput keyboard >/dev/null 2>&1 || pip3 install PyQt6 pynput keyboard >/dev/null 2>&1
QT_QPA_PLATFORM=xcb python3 screen_draw.pyw &
