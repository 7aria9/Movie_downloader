# Construit dist\MovieDownloader\MovieDownloader.exe avec PyInstaller.
# Si un dossier .\ffmpeg contenant ffmpeg.exe existe à la racine du dépôt, il est embarqué.
$ErrorActionPreference = "Stop"
Set-Location (Join-Path $PSScriptRoot "..")

if (-not (Test-Path .venv)) { py -3 -m venv .venv }
& .venv\Scripts\python -m pip install --upgrade pip
& .venv\Scripts\python -m pip install -r requirements.txt pyinstaller

& .venv\Scripts\pyinstaller --noconfirm --clean --windowed `
    --name MovieDownloader `
    --add-data "movie_downloader\ui\assets;movie_downloader\ui\assets" `
    --collect-submodules yt_dlp `
    movie_downloader\__main__.py

if (Test-Path ffmpeg\ffmpeg.exe) {
    Copy-Item -Recurse -Force ffmpeg dist\MovieDownloader\ffmpeg
    Write-Host "ffmpeg embarqué."
} elseif (Test-Path ffmpeg\bin\ffmpeg.exe) {
    New-Item -ItemType Directory -Force dist\MovieDownloader\ffmpeg | Out-Null
    Copy-Item -Force ffmpeg\bin\ffmpeg.exe, ffmpeg\bin\ffprobe.exe dist\MovieDownloader\ffmpeg\
    Write-Host "ffmpeg embarqué."
} else {
    Write-Warning "ffmpeg non embarqué : l'application utilisera celui du PATH s'il existe."
}
Write-Host "Terminé : dist\MovieDownloader\MovieDownloader.exe"
