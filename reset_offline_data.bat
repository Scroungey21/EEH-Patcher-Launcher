@echo off
REM ============================================================================
REM  Elements: Epic Heroes - Offline user-data reset
REM  Wipes ALL locally saved progress (hero levels/XP, coins, crystals, potions,
REM  finished-level, offline_* keys, sound/music settings, storage tables).
REM  Use this to get a clean slate for retesting the offline patch.
REM
REM  PlayerPrefs for this Unity game live in the Windows registry under:
REM    HKCU\Software\Zadzen Games\Elements: Epic Heroes
REM ============================================================================

setlocal
set "REGKEY=HKCU\Software\Zadzen Games\Elements: Epic Heroes"

echo.
echo   This will PERMANENTLY DELETE all saved data for "Elements: Epic Heroes":
echo     - Hero levels / XP
echo     - Coins / Crystals / Teeth
echo     - Potions
echo     - Level / map progression
echo     - Sound / Music / graphics settings
echo.
echo   Registry key: %REGKEY%
echo.
choice /M "Are you sure you want to reset ALL game data"
if errorlevel 2 goto :cancel

reg query "%REGKEY%" >nul 2>&1
if errorlevel 1 (
    echo.
    echo   No saved data found - nothing to reset. The game is already at a clean state.
    goto :done
)

reg delete "%REGKEY%" /f >nul 2>&1
if errorlevel 1 (
    echo.
    echo   ERROR: Failed to delete the registry key. Close the game first, then retry.
    goto :done
)

echo.
echo   Done. All game user-data has been reset.
echo   Next launch will start fresh (sound ON by default, level 1, 0 coins).

:done
echo.
pause
goto :eof

:cancel
echo.
echo   Cancelled. No data was changed.
echo.
pause
