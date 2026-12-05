@echo off
REM Elements: Epic Heroes Offline Patch Runner
REM This script backs up your original Assembly-CSharp.dll and applies the offline patches.

set GAME_DIR=%~dp0
set MANAGED_DIR=%GAME_DIR%epic_Data\Managed
set ORIG_DLL=%MANAGED_DIR%\Assembly-CSharp.dll
set BACKUP_DLL=%MANAGED_DIR%\Assembly-CSharp.dll.orig
set PATCHER=%GAME_DIR%IlPatcher.exe

echo ============================================
echo Elements: Epic Heroes Offline Patch Runner
echo ============================================
echo.

REM Check if we're in the right place
if not exist "%ORIG_DLL%" (
    echo ERROR: Assembly-CSharp.dll not found at %ORIG_DLL%
    echo Make sure this script is in the game root folder (where epic.exe is).
    pause
    exit /b 1
)

if not exist "%PATCHER%" (
    echo ERROR: IlPatcher.exe not found at %PATCHER%
    pause
    exit /b 1
)

REM Backup original DLL if backup doesn't exist
if not exist "%BACKUP_DLL%" (
    echo Backing up original Assembly-CSharp.dll to Assembly-CSharp.dll.orig...
    copy "%ORIG_DLL%" "%BACKUP_DLL%" >nul
    if errorlevel 1 (
        echo ERROR: Failed to create backup.
        pause
        exit /b 1
    )
    echo Backup created.
) else (
    echo Backup already exists, skipping backup step.
)

echo.
echo Running patcher...
echo.

"%PATCHER%"

if errorlevel 1 (
    echo.
    echo ERROR: Patcher failed. Check output above.
    pause
    exit /b 1
)

echo.
echo ============================================
echo Patch applied successfully!
echo You can now launch epic.exe to play offline.
echo ============================================
pause