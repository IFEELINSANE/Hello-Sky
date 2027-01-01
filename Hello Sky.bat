@echo off
setlocal
cd /d "%~dp0" || exit /b 1
if not exist "app\HelloSky.exe" (
  echo Build Hello Sky first. See README.md for the Windows setup.
  pause
  exit /b 1
)
start "" /d "%CD%\app" "%CD%\app\HelloSky.exe"
