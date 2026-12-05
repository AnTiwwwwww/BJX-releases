@echo off
setlocal DisableDelayedExpansion
start "" "%~dp0tools\bjx-run.exe" -NoLogo -NoProfile -NonInteractive -File "%~dp0tools\character-records.ps1" -Page settings
