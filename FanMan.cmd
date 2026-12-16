@echo off
cd /d "%~dp0"
where py >nul 2>&1
if errorlevel 1 (
    python -I -c "import sys; assert sys.version_info >= (3,10)" 2>nul
    if errorlevel 1 (
        echo Install Python 3.10 or newer from python.org and add it to PATH.
        pause
        exit /b 1
    )
    python fanman.py %*
) else (
    py -3 fanman.py %*
)
if errorlevel 1 pause
