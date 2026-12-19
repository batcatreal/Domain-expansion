@echo off
setlocal EnableExtensions
title Domain Expansion - Build and Install

REM Always run from this file's own folder.
cd /d "%~dp0"
set "GAME=C:\Program Files (x86)\Steam\steamapps\common\Gorilla Tag"
set "PROJECT=%~dp0DomainExpansion\DomainExpansion.csproj"
set "LOG=%~dp0BuildLog.txt"

echo ============================================================
echo              DOMAIN EXPANSION - BUILD / INSTALL
echo ============================================================
echo.
echo Project folder: %~dp0
echo Game folder:    %GAME%
echo Log file:       %LOG%
echo.

echo [1/5] Checking project files...
if not exist "%PROJECT%" (
    echo ERROR: Project file was not found:
    echo "%PROJECT%"
    goto :failed
)
if not exist "%~dp0DomainExpansion\Plugin.cs" (
    echo ERROR: Plugin.cs was not found.
    goto :failed
)
echo OK - project files found.
echo.

echo [2/5] Checking .NET SDK...
where dotnet >nul 2>&1
if errorlevel 1 (
    echo ERROR: dotnet was not found. Install the .NET SDK, not just the runtime.
    echo Download: https://dotnet.microsoft.com/download
    goto :failed
)
dotnet --list-sdks
if errorlevel 1 (
    echo ERROR: .NET SDK check failed.
    goto :failed
)
echo.

echo [3/5] Checking Gorilla Tag and BepInEx...
if not exist "%GAME%\Gorilla Tag.exe" (
    echo WARNING: Gorilla Tag.exe was not found at the default location.
    echo If your game is installed elsewhere, edit the GAME variable in this BAT file.
)
if not exist "%GAME%\BepInEx\core\BepInEx.dll" (
    echo ERROR: BepInEx.dll was not found:
    echo "%GAME%\BepInEx\core\BepInEx.dll"
    goto :failed
)
if not exist "%GAME%\Gorilla Tag_Data\Managed\UnityEngine.CoreModule.dll" (
    echo ERROR: UnityEngine.CoreModule.dll was not found.
    goto :failed
)
echo OK - required game references found.
echo.

echo [4/5] Building Release version...
echo Build started: %date% %time% > "%LOG%"
echo Project: "%PROJECT%" >> "%LOG%"
echo Game: "%GAME%" >> "%LOG%"
echo. >> "%LOG%"

dotnet build "%PROJECT%" --configuration Release "-p:GamePath=%GAME%" --verbosity minimal >> "%LOG%" 2>&1
set "BUILD_RESULT=%ERRORLEVEL%"

type "%LOG%"
if not "%BUILD_RESULT%"=="0" (
    echo.
    echo ERROR: Build failed. The full details are in BuildLog.txt.
    goto :failed
)

echo.
echo [5/5] Installing plugin...
set "DLL=%~dp0DomainExpansion\bin\Release\net472\DomainExpansion.dll"
if not exist "%DLL%" (
    echo ERROR: Build reported success, but the DLL was not found:
    echo "%DLL%"
    goto :failed
)

if not exist "%GAME%\BepInEx\plugins" mkdir "%GAME%\BepInEx\plugins"
copy /Y "%DLL%" "%GAME%\BepInEx\plugins\DomainExpansion.dll"
if errorlevel 1 (
    echo ERROR: Could not copy the DLL into the BepInEx plugins folder.
    goto :failed
)

echo.
echo ============================================================
echo SUCCESS - Domain Expansion 1.1.5 installed.
echo Hold RIGHT B + GRIP, wait for the charge, then release.
echo Config: BepInEx\config\batcat.domainexpansion.cfg
echo ============================================================
echo.
echo This window will stay open. Press any key to close it.
pause >nul
exit /b 0

:failed
echo.
echo ============================================================
echo BUILD / INSTALL FAILED
echo Check the messages above and the BuildLog.txt file.
echo ============================================================
echo.
echo This window will stay open. Press any key to close it.
pause >nul
exit /b 1
