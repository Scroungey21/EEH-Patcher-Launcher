@echo off
REM ============================================================================
REM  Elements: Epic Heroes - stop auto-skipping the Home tutorial
REM  Removes the marker created by skip_tutorial.bat, so future launches will NOT
REM  auto-skip the tutorial.
REM
REM  NOTE: skipping uses the game's own HomeTutorialScript.Skip(), which marks the
REM  tutorial COMPLETED and saves that. So if you already skipped it on your
REM  current save, removing the marker will NOT make it replay - it is already
REM  done. To play the tutorial again from scratch, run reset_offline_data.bat
REM  (that wipes ALL saved progress) and leave this marker removed.
REM ============================================================================
setlocal
set "FLAG=%~dp0skip_tutorial.flag"
if exist "%FLAG%" (
    del /f /q "%FLAG%"
    echo.
    echo   Auto-skip DISABLED. Future launches won't auto-skip the tutorial.
    echo   ^(An already-skipped save stays completed - see note above.^)
) else (
    echo.
    echo   Auto-skip was not enabled ^(no marker found^). Nothing to do.
)
echo.
pause
