@echo off
cd /d "%~dp0"
where git >nul 2>nul
if errorlevel 1 (
  echo Git is not installed. Download it here: https://git-scm.com/download/win
  pause
  exit /b 1
)
if not exist ".git" git init -b main

set "GN="
for /f "delims=" %%i in ('git config --global user.name 2^>nul') do set "GN=%%i"
if defined GN goto have_name
set /p GN=Your name for commits: 
git config --global user.name "%GN%"
:have_name

set "GE="
for /f "delims=" %%i in ('git config --global user.email 2^>nul') do set "GE=%%i"
if defined GE goto have_email
set /p GE=Your email (the one used on GitHub): 
git config --global user.email "%GE%"
:have_email

git add .
git commit -m "Initial commit"

echo.
echo Paste the URL of the MAIN repository (like https://github.com/name/repo.git)
set /p MAIN=Main URL: 
git remote remove origin >nul 2>nul
git remote add origin %MAIN%

echo.
echo Paste the URL of the BACKUP repository
set /p BACKUP=Backup URL: 
git remote remove backup >nul 2>nul
git remote add backup %BACKUP%

git branch -M main
git push -u origin main
git push backup main

echo.
echo Done. A browser window may ask you to sign in to GitHub - that is normal.
pause
