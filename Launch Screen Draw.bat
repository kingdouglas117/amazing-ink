@echo off
set "PYW=%LOCALAPPDATA%\Programs\Python\Python312\pythonw.exe"
if not exist "%PYW%" set "PYW=C:\Program Files\Python312\pythonw.exe"
if exist "%PYW%" (
    start "" "%PYW%" "%~dp0screen_draw.pyw"
) else (
    start "" pyw "%~dp0screen_draw.pyw"
)
