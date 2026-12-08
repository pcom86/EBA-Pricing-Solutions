@echo off
setlocal EnableExtensions EnableDelayedExpansion
REM ============================================================
REM  Tender Tool launcher  (hardened / self-diagnosing / self-installing)
REM  Dependencies come from requirements.txt via check_deps.py
REM  NOTE: folder path contains "&" - always use "!HERE!" or quoted paths
REM ============================================================
title Tender Tool launcher
cd /d "%~dp0"
set "HERE=%~dp0"
set PYTHONDONTWRITEBYTECODE=1
set PIP_DISABLE_PIP_VERSION_CHECK=1
REM Uncomment if pip can't reach PyPI (pip reads PIP_PROXY natively - URL only):
REM set "PIP_PROXY=http://proxy.host:8080"

echo ============================================================
echo  Tender Tool launcher
echo  Folder: !HERE!
echo ============================================================
echo(

REM ---- Guard 1: are we actually next to main.py? -------------
if not exist "!HERE!main.py" (
    echo [FATAL] main.py was NOT found in this folder.
    echo Extract the tender_tool folder; run.bat must sit next to main.py.
    goto :halt
)

REM ---- Guard 2: launched from inside a zip (Temp folder)? ----
echo "!HERE!" | find /I "\AppData\Local\Temp\" >NUL && (
    echo [FATAL] Running from a Windows Temp folder ^(inside the zip^).
    echo Extract it to a real folder first, then run.bat there.
    goto :halt
)

REM ---- Find a Python interpreter -----------------------------
set "PYEXE="
where py >NUL 2>&1 && set "PYEXE=py"
if not defined PYEXE ( where python >NUL 2>&1 && set "PYEXE=python" )
if not defined PYEXE ( if exist "C:\Program Files\Python310\python.exe" set "PYEXE=C:\Program Files\Python310\python.exe" )
if not defined PYEXE (
    echo [FATAL] Could not find Python.
    echo Install it from https://www.python.org/downloads/
    echo and tick "Add python.exe to PATH", then run this again.
    goto :halt
)
echo Using Python: !PYEXE!
"%PYEXE%" -c "import sys; print('Interpreter:', sys.executable, sys.version.split()[0])"
echo(

REM ---- Make sure pip itself exists ---------------------------
"%PYEXE%" -m pip --version >NUL 2>&1
if errorlevel 1 (
    echo pip not found - bootstrapping with ensurepip...
    "%PYEXE%" -m ensurepip --user --upgrade
    if errorlevel 1 (
        echo [FATAL] Could not install pip. Ask IT to repair the Python install.
        goto :halt
    )
)

REM ---- Dependencies (requirements.txt) -----------------------
if not exist "!HERE!requirements.txt" (
    echo [FATAL] requirements.txt missing next to run.bat.
    echo The app maintainer must run build_requirements.py
    echo on the reference machine and ship requirements.txt with the app.
    goto :halt
)
if not exist "!HERE!check_deps.py" (
    echo [FATAL] check_deps.py missing next to run.bat.
    goto :halt
)
"%PYEXE%" -B "!HERE!check_deps.py"
if errorlevel 1 (
    echo(
    echo [FATAL] Dependency check/install failed - see messages above.
    echo If pip could not reach PyPI, set PIP_PROXY at the top of run.bat.
    goto :halt
)
echo(

REM ---- Run the app, capturing stderr to a log ----------------
REM ---- Launcher error log: LOCAL and per user (was one shared file on J:) ----
set "LOGDIR=%TEMP%\TenderTool\logs"
if defined LOCALAPPDATA set "LOGDIR=%LOCALAPPDATA%\TenderTool\logs"
if defined TENDERTOOL_HOME set "LOGDIR=%TENDERTOOL_HOME%\logs"
if not exist "!LOGDIR!" mkdir "!LOGDIR!" >NUL 2>&1
set "ERRLOG=!LOGDIR!\launcher_error.log"
REM -B: -I ignores PYTHONDONTWRITEBYTECODE, so ask explicitly for no .pyc on J:.
REM %* passes options through (e.g. run.bat --sync-only for testing).
echo Starting the Tender Tool...
echo(
REM Runs from a local cache (%LOCALAPPDATA%\TenderTool\cache), resynced only when
REM manifest.json changes. -I keeps the J: folder out of the import search path.
"%PYEXE%" -I -B "!HERE!sync_and_run.py" %* 2> "!ERRLOG!"
set "RC=!ERRORLEVEL!"
echo(
echo ------------------------------------------------------------
if "!RC!"=="0" (
    echo The app closed normally ^(exit code 0^).
) else (
    echo [ERROR] The app exited with code !RC!.
    echo ------------------------------------------------------------
    type "!ERRLOG!"
    echo ------------------------------------------------------------
    echo ^(also saved to !ERRLOG!^)
)

:halt
echo(
echo Press any key to close this window . . .
pause >NUL
endlocal