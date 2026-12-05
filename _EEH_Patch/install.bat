@echo off
REM Elements: Epic Heroes - offline patch installer (Windows).
REM Installs the pre-patched managed assemblies (offline play). Safe to re-run.
setlocal
set "HERE=%~dp0"
set "GAME=%~1"
if "%GAME%"=="" for %%I in ("%HERE%..") do set "GAME=%%~fI"
set "MANAGED=%GAME%\epic_Data\Managed"

if not exist "%MANAGED%\Assembly-CSharp.dll" (
    echo ERROR: %MANAGED%\Assembly-CSharp.dll not found.
    echo Place the _EEH_Patch folder in the game root ^(next to epic.exe^),
    echo or pass the game path:  install.bat "C:\path\to\Elements Epic Heroes"
    pause
    exit /b 1
)

echo Game root : %GAME%

if not exist "%MANAGED%\Assembly-CSharp.dll.orig" (
    copy "%MANAGED%\Assembly-CSharp.dll" "%MANAGED%\Assembly-CSharp.dll.orig" >nul
    echo Backed up  : Assembly-CSharp.dll -^> Assembly-CSharp.dll.orig
) else (
    echo Backup     : Assembly-CSharp.dll.orig already exists ^(kept^)
)

copy /y "%HERE%Managed\Assembly-CSharp.dll" "%MANAGED%\Assembly-CSharp.dll" >nul
copy /y "%HERE%Managed\EEHOffline.dll"       "%MANAGED%\EEHOffline.dll" >nul
echo Installed  : patched Assembly-CSharp.dll + EEHOffline.dll
echo.
echo Offline patch installed. Launch epic.exe to play.
echo.
echo Optional - enable AI-upscaled textures:
echo     cd "%GAME%\_TextureUpscale"
echo     powershell -ExecutionPolicy Bypass -File swap-textures.ps1 upscaled
echo.
echo To uninstall: copy Assembly-CSharp.dll.orig back over Assembly-CSharp.dll
echo and delete EEHOffline.dll in %MANAGED%
pause
