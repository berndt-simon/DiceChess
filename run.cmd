@echo off
rem Thin launcher; the work is in tools\run.ps1. -Command rather than -File: arguments after
rem -File are split at their first colon, which cuts Windows paths down to the drive letter.
pwsh -NoLogo -NoProfile -ExecutionPolicy Bypass -Command "& '%~dp0tools\run.ps1' %*"
exit /b %ERRORLEVEL%
