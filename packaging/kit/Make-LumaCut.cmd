@echo off
setlocal
"%~dp0tools\Assemble.exe"
set "result=%errorlevel%"
if not "%result%"=="0" pause
exit /b %result%
