@echo off
REM ============================================================================
REM  Elements: Epic Heroes - SKIP the Home (village) tutorial
REM
REM  Creates a marker file that the offline patch checks on home arrival. When the
REM  marker is present, the game's own HomeTutorialScript.Skip() runs before the
REM  tutorial spawns, so the Jahi scroll-buy / inventory-equip / teleport steps are
REM  all skipped and you land directly in the playable village.
REM
REM  Reversible: run enable_tutorial.bat (or delete the marker file) to play the
REM  tutorial normally again. Takes effect on the NEXT launch.
REM ============================================================================
setlocal
set "FLAG=%~dp0skip_tutorial.flag"
> "%FLAG%" echo skip
echo.
echo   Tutorial SKIP is now ENABLED.
echo   Marker created: %FLAG%
echo.
echo   Launch the game normally - you'll arrive in the village with the whole
echo   Home tutorial skipped and the level teleport ready to use.
echo.
echo   To play the tutorial again later: run enable_tutorial.bat
echo.
pause
