@echo off
chcp 65001 >nul
echo ============================================
echo   Pushing ClubOS v3.1 to GitHub...
echo   Repo: https://github.com/amircapcut93/Clubos
echo ============================================
git branch -M main
git remote set-url origin https://github.com/amircapcut93/Clubos.git
git push -u origin main
if errorlevel 1 (
    echo.
    echo If the remote repo already has an initial README, run:
    echo   git pull origin main --allow-unrelated-histories
    echo   git push -u origin main
)
pause
