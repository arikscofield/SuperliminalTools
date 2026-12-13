@echo off
setlocal

REM Always operate from this script's directory
cd /d "%~dp0"

REM Kill any running Superliminal processes (ignore errors)
for %%P in (
    Superliminal.exe
    SuperliminalSteam.exe
    SuperliminalGOG.exe
) do (
    taskkill /f /im %%P >nul 2>&1
)

REM Restore winhttp.dll if it was disabled
if exist "winhttp.dll" (
    echo Renaming winhttp.dll
    ren "winhttp.dll" "winhttp.dll.disabled"
)

REM Verify winhttp.dll now exists
if exist "winhttp.dll" (
    echo ERROR: winhttp.dll still exists, maybe in use by another process!
    echo Aborting launch.
    pause
    goto :eof
)

REM Start the correct executable (priority order)
if exist "Superliminal.exe" (
    echo Starting Superliminal.exe
    start "" "Superliminal.exe"
    goto :eof
)

if exist "SuperliminalSteam.exe" (
    echo Starting SuperliminalSteam.exe
    start "" "SuperliminalSteam.exe"
    goto :eof
)

if exist "SuperliminalGOG.exe" (
    echo Starting SuperliminalGOG.exe
    start "" "SuperliminalGOG.exe"
    goto :eof
)

echo ERROR: No Superliminal executable found!
pause
