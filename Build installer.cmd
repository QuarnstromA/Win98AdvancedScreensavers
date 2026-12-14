@echo off
rem Double-click to build the installer. The work is done by build.ps1.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0build.ps1" %*
set result=%errorlevel%
echo.
if %result%==0 (echo Done. The installer is in the "installer" folder.) else (echo The build failed, see above.)
if not defined NOPAUSE pause
exit /b %result%
