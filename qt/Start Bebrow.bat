@echo off
rem Double-click this file to start BeBrow on Windows.
cd /d "%~dp0"

rem Try each Python for real: Windows has a "python" that only opens the Store.
set "PY=py -3"
%PY% -c "import sys" >nul 2>nul
if not errorlevel 1 goto run
set "PY=python"
%PY% -c "import sys" >nul 2>nul
if not errorlevel 1 goto run

echo BeBrow needs Python 3.10 or newer: https://www.python.org/downloads/
echo During the installation, tick "Add python.exe to PATH". Then start BeBrow again.
pause
exit /b 1

:run
%PY% run.py %*
if errorlevel 1 pause
