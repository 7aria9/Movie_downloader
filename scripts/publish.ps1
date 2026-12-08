# Produit publish\MovieDownloader.exe : un seul fichier, sans installation de .NET nécessaire.
$ErrorActionPreference = "Stop"
Set-Location (Join-Path $PSScriptRoot "..")
dotnet publish src\MovieDownloader.App -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
    -o publish
Write-Host "Terminé : publish\MovieDownloader.exe"
Write-Host "Optionnel : placez yt-dlp.exe et ffmpeg.exe dans publish\tools\ pour une version prête à l'emploi."
