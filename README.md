# Screen Draw

Screen Draw is a lightweight, frameless overlay application that allows you to draw directly on your screen. Built with Python and PyQt6, it provides a seamless sketching and annotation experience on your desktop.

## Features
* **Screen Overlay Drawing:** Draw freely anywhere on your screen with various colors and pen sizes.
* **Floating Dock:** Quickly access colors, pen width, and clear functionality via an intuitive floating tool dock.
* **Hide/Show Toggle:** Instantly hide or show the drawing canvas and dock using a hotkey (default: Page Down).
* **Desktop Integration:** Fully integrates with the Windows taskbar and Alt-Tab menu with a custom application icon.
* **Cross-Platform Support:** Ready to be used on Windows and Linux (scripts included).

## Installation (Windows)
You can download the latest Setup Installer and standalone .exe from the [Releases page](https://github.com/kingdouglas117/screendraw/releases). 

## Running from Source
If you prefer to run the application from source:
1. Ensure you have **Python 3** installed.
2. Install the required dependencies:
   `ash
   pip install PyQt6
   `
3. Run the script:
   `ash
   python screen_draw.pyw
   `

## Building the Executable
This project includes automated scripts to build a standalone Windows executable and installer:
* **Build Screen Draw EXE.bat**: Uses PyInstaller to bundle the application into a single .exe file.
* **installer.iss**: An Inno Setup script to compile the .exe into a standard Windows installer (Screen Draw Setup.exe).
