@echo off
REM Transitional compatibility shim for documented root-level launcher usage.
call "%~dp0pyside6\run.bat" %*
exit /b %ERRORLEVEL%
