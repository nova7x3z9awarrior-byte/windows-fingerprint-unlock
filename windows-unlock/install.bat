@echo off
echo ===================================================
echo FingerUnlock Windows Installer
echo ===================================================
net session >nul 2>&1
if %errorlevel% neq 0 (
    echo ERROR: Please right-click install.bat and choose "Run as administrator".
    pause
    exit /b 1
)

set TARGET_DIR=C:\Program Files\FingerUnlock
mkdir "%TARGET_DIR%" 2>nul
copy /Y "%~dp0FingerUnlockAgent.exe" "%TARGET_DIR%\FingerUnlockAgent.exe"
copy /Y "%~dp0FingerUnlockProvider.dll" "%TARGET_DIR%\FingerUnlockProvider.dll"

"%TARGET_DIR%\FingerUnlockAgent.exe" --install
echo.
echo Installed! Launching FingerUnlockAgent setup window...
start "" "%TARGET_DIR%\FingerUnlockAgent.exe"
pause
