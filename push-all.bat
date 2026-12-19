@echo off
cd /d "%~dp0"
set /p MSG=Commit message (what changed): 
git add .
git commit -m "%MSG%"
git push origin main
git push backup main
pause
