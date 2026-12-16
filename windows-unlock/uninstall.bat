@echo off
net session >nul 2>&1
if %errorlevel% neq 0 (
    echo ERROR: Please right-click uninstall.bat and choose "Run as administrator".
    pause
    exit /b 1
)

if exist "C:\Program Files\FingerUnlock\FingerUnlockAgent.exe" (
    "C:\Program Files\FingerUnlock\FingerUnlockAgent.exe" --uninstall
)
echo Uninstalled FingerUnlock service and Credential Provider.
pause
