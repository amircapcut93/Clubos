@echo off
powershell -ExecutionPolicy Bypass -File "%~dp0Build-Installer.ps1"
if %ERRORLEVEL% NEQ 0 (
  echo.
  echo Build failed with error code %ERRORLEVEL%.
  pause
  exit /b %ERRORLEVEL%
)
echo.
echo Build completed successfully!
pause
