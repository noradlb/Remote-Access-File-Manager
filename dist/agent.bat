@echo off
setlocal
cd /d "%~dp0"
if not exist "FileManagerAgent.exe" (
  echo FileManagerAgent.exe was not found next to this script.
  pause
  exit /b 1
)
start "" "%~dp0FileManagerAgent.exe" %*
endlocal
