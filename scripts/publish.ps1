# Produit publish\MovieDownloader.exe : un seul fichier, sans installation de .NET nécessaire.
param([string]$Version = "")
$ErrorActionPreference = "Stop"
Set-Location (Join-Path $PSScriptRoot "..")
$extra = @()
if ($Version) { $extra += "-p:Version=$Version" }
dotnet publish src\MovieDownloader.App -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
    @extra -o publish
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Host "Terminé : publish\MovieDownloader.exe"
Write-Host "Optionnel : placez yt-dlp.exe et ffmpeg.exe dans publish\tools\ pour une version prête à l'emploi."
