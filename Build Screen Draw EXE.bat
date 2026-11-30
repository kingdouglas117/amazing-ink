@echo off
title Building Screen Draw.exe
echo Building standalone Screen Draw.exe onto your Desktop...
set "PY=%LOCALAPPDATA%\Programs\Python\Python312\python.exe"
if not exist "%PY%" set "PY=C:\Program Files\Python312\python.exe"
"%PY%" -m pip install PyQt6 keyboard pyinstaller
"%PY%" -m PyInstaller --noconfirm --onefile --windowed --name "Screen Draw" "%~dp0screen_draw.pyw"
copy /Y "%~dp0dist\Screen Draw.exe" "%USERPROFILE%\Desktop\Screen Draw.exe"
rmdir /S /Q "%~dp0build" "%~dp0dist" 2>nul
del /Q "%~dp0Screen Draw.spec" 2>nul
echo.
echo ========================================================
echo DONE! "Screen Draw.exe" is now on your Desktop!
echo ========================================================
pause
