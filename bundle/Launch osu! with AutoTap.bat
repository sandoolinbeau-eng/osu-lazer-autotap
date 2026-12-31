@echo off
setlocal
set "PS_SCRIPT=%LOCALAPPDATA%\OsuAutoTap\launch.ps1"
if not exist "%PS_SCRIPT%" (
  echo osu! AutoTap is not installed.
  echo Run Install.bat from the extracted zip first.
  echo.
  pause
  exit /b 1
)
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%PS_SCRIPT%" %*
if errorlevel 1 (
  echo.
  echo Failed to launch osu! with AutoTap.
  pause
  exit /b 1
)
