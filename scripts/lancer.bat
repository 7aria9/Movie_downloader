@echo off
REM Lance l'application depuis les sources (crée l'environnement au premier lancement).
cd /d "%~dp0\.."
if not exist .venv (
    py -3 -m venv .venv || goto :error
    .venv\Scripts\python -m pip install --upgrade pip
    .venv\Scripts\python -m pip install -r requirements.txt || goto :error
)
start "" .venv\Scripts\pythonw -m movie_downloader
exit /b 0
:error
echo Echec de l'installation. Verifiez que Python 3.10+ est installe (https://www.python.org).
pause
