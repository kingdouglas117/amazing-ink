@echo off
cd /d "%~dp0"
title Build Screen Draw EXE and Installer

echo [1/3] Clean old dist...
if exist "dist" rmdir /s /q "dist"

echo.
echo [2/3] Building Screen Draw.exe with PyInstaller...
:: Added --icon and --add-data
if exist "screen_draw.pyw" (
  python -m PyInstaller --noconsole --onefile --name "Screen Draw" --icon "app_icon.ico" --add-data "app_icon.png;." --add-data "app_icon.ico;." "screen_draw.pyw"
) else if exist "screen_draw.py" (
  python -m PyInstaller --noconsole --onefile --name "Screen Draw" --icon "app_icon.ico" --add-data "app_icon.png;." --add-data "app_icon.ico;." "screen_draw.py"
) else (
  python -m PyInstaller --noconsole --onefile --name "Screen Draw" --icon "app_icon.ico" --add-data "app_icon.png;." --add-data "app_icon.ico;." "screen_draw"
)

echo.
echo [3/3] Building Windows Installer with Inno Setup...
if exist "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" (
  "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" "installer.iss"
) else if exist "%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe" (
  "%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe" "installer.iss"
) else (
  echo Inno Setup CLI not found automatically. Please open installer.iss and press Ctrl+F9.
)

echo.
echo Finished! Check the dist and Installer_Output folders.
pause
