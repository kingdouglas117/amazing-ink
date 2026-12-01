# Amazing Ink v5.0.1

Amazing Ink *(formerly Screen Draw)* is a lightweight, native cross-platform screen overlay application that lets you draw, annotate, and stamp emojis & live animated Klipy GIFs directly on your screen. Built in **C# / .NET 8 + Avalonia UI + Skia** for **Windows, macOS, and Linux** (no Python installation required).

## Features
* **Screen Overlay Drawing:** Freehand Pen, Highlighter, Eraser, Line, Arrow, Box, Circle, and Inline Text directly over any app.
* **Klipy Animated GIFs:** Built-in Klipy GIF search & trending picker with live animated GIF playback right on your screen (click or drag to resize).
* **Emoji & Image Stamps:** 32-emoji quick picker + custom emoji input, image file stamping, and one-click Clipboard image paste.
* **Cross-Platform Native Overlay:** Native click-through support on **Windows**, **macOS**, and **Linux** with customizable global hotkeys.
* **Automatic In-App Updates:** Built-in self-updater for Windows, macOS, and Linux binaries.

## Download
Grab the latest release for Windows, macOS (Apple Silicon & Intel), or Linux from the [Releases page](https://github.com/kingdouglas117/amazing-ink/releases).

## Building from Source (.NET 8)
* **Windows:** Run `ScreenDraw.Native\Scripts\build_windows.bat` (and `installer.iss` with Inno Setup for `Amazing Ink Setup.exe`).
* **macOS:** Run `./ScreenDraw.Native/Scripts/build_macos.sh osx-arm64` (or `osx-x64` for Intel Mac).
* **Linux:** Run `./ScreenDraw.Native/Scripts/build_linux.sh`.
