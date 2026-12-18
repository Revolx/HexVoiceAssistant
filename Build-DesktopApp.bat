@echo off
setlocal
title Build Hex Voice Assistant Desktop App
cd /d "%~dp0"

echo.
echo ==========================================
echo   Hex Voice Assistant - Desktop Builder
echo ==========================================
echo.

where powershell.exe >nul 2>nul
if errorlevel 1 (
    echo ERROR: Windows PowerShell was not found.
    echo On Windows 11 it is normally included with Windows.
    echo Try opening Start and searching for "Windows PowerShell".
    echo If it is missing, install PowerShell from:
    echo https://aka.ms/PowerShell-Release?tag=stable
    echo.
    pause
    exit /b 1
)

where dotnet.exe >nul 2>nul
if errorlevel 1 (
    echo .NET 8 SDK is not installed or is not on PATH.
    echo.
    echo The SDK is required to compile the desktop application.
    echo Opening the official .NET 8 SDK download page...
    start "" "https://dotnet.microsoft.com/download/dotnet/8.0"
    echo.
    echo Install the .NET 8 SDK for Windows x64.
    echo When installation finishes, CLOSE this window,
    echo then double-click Build-DesktopApp.bat again.
    echo.
    pause
    exit /b 1
)

echo Checking .NET SDK...
dotnet --list-sdks
echo.
echo Building the desktop application...
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Build-DesktopApp.ps1"
if errorlevel 1 (
    echo.
    echo BUILD FAILED. Check the error messages above.
    pause
    exit /b 1
)

echo.
echo BUILD SUCCESSFUL.
echo Your app is here:
echo %~dp0DesktopApp\publish\HexVoiceAssistant.exe
echo.
echo Opening the publish folder...
start "" "%~dp0DesktopApp\publish"
pause
