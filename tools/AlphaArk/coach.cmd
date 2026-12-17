@echo off
setlocal
where wsl.exe >nul 2>&1 || (echo WSL 2 required. See README.md & exit /b 1)
if /I "%~1"=="serve" (
  wsl.exe --cd "%~dp0." --exec bash ./coach.sh serve "%~2" "%LOCALAPPDATA%\QuinCoach\alpha"
) else (
  wsl.exe --cd "%~dp0." --exec bash ./coach.sh %*
)
exit /b %errorlevel%
