@echo off
cd /d "%~dp0.."
title Build Native Amazing Ink (Windows x64)

set DOTNET_EXE=dotnet
if exist "%LOCALAPPDATA%\Microsoft\dotnet\dotnet.exe" set DOTNET_EXE=%LOCALAPPDATA%\Microsoft\dotnet\dotnet.exe

echo [1/2] Publishing self-contained single-file Windows EXE...
"%DOTNET_EXE%" publish ScreenDraw.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish\win-x64
if errorlevel 1 (
  echo Build failed!
  pause
  exit /b 1
)

echo.
echo [2/2] Done! Native binary ready at:
echo   ScreenDraw.Native\publish\win-x64\AmazingInk.exe
pause
