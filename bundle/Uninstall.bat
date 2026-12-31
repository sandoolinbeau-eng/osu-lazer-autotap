@echo off
setlocal
set "PS_SCRIPT=%LOCALAPPDATA%\OsuAutoTap\uninstall.ps1"
if not exist "%PS_SCRIPT%" set "PS_SCRIPT=%~dp0scripts\uninstall.ps1"
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%PS_SCRIPT%" %*
set "RC=%ERRORLEVEL%"
echo.
if not "%RC%"=="0" echo Uninstall failed with exit code %RC%.
pause
exit /b %RC%
