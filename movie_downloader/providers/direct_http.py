"""Méthode de récupération pour les liens directs vers un fichier vidéo/audio."""

from __future__ import annotations

import subprocess
import time
import urllib.request
from pathlib import Path
from urllib.parse import unquote, urlparse

from movie_downloader.core import (
    CancelToken,
    DownloadCancelled,
    DownloadProgress,
    DownloadRequest,
    OutputFormat,
    Provider,
    ProviderError,
    QualityOption,
    VideoInfo,
)
from movie_downloader.core.ffmpeg import find_ffmpeg
from movie_downloader.core.models import OUTPUT_FORMATS
from movie_downloader.core.provider import ProgressCallback

MEDIA_EXTENSIONS = (".mp4", ".mkv", ".webm", ".mov", ".m4v", ".avi", ".mp3", ".m4a", ".ogg", ".wav")
USER_AGENT = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36"
CHUNK = 256 * 1024


def _filename(url: str) -> str:
    return unquote(Path(urlparse(url).path).name) or "video"


def _safe(name: str) -> str:
    bad = '<>:"/\\|?*'
    cleaned = "".join("_" if c in bad or ord(c) < 32 else c for c in name).strip(" .")
    return cleaned[:150] or "video"


class DirectHttpProvider(Provider):
    id = "direct"
    name = "Lien direct (HTTP)"
    description = "Télécharge directement un fichier .mp4, .mkv, .webm… sans analyser de page."
    priority = 10

    def supports(self, url: str) -> bool:
        return urlparse(url).path.lower().endswith(MEDIA_EXTENSIONS)

    def _open(self, url: str, method: str = "GET"):
        req = urllib.request.Request(url, method=method, headers={"User-Agent": USER_AGENT})
        return urllib.request.urlopen(req, timeout=30)

    def extract(self, url: str) -> VideoInfo:
        size = None
        try:
            with self._open(url, "HEAD") as resp:
                length = resp.headers.get("Content-Length")
                size = int(length) if length and length.isdigit() else None
        except Exception as exc:  # noqa: BLE001
            raise ProviderError(f"Fichier inaccessible : {exc}") from exc

        name = _filename(url)
        stem, _, ext = name.rpartition(".")
        audio = f".{ext.lower()}" in (".mp3", ".m4a", ".ogg", ".wav")
        qualities = [QualityOption("original", f"Originale ({ext.upper()})", audio_only=audio, filesize=size)]
        if not audio and find_ffmpeg():
            qualities.append(QualityOption("audio", "Audio seulement (extrait)", audio_only=True))
        return VideoInfo(
            url=url,
            title=stem or name,
            provider_id=self.id,
            qualities=qualities,
            site=urlparse(url).hostname,
        )

    def output_formats(self, info: VideoInfo) -> list[OutputFormat]:
        ext = _filename(info.url).rpartition(".")[2].lower()
        if find_ffmpeg():
            return list(OUTPUT_FORMATS)
        return [f for f in OUTPUT_FORMATS if f.extension == ext] or [
            OutputFormat(ext, f"{ext.upper()} (d'origine)", ext)
        ]

    def download(self, request: DownloadRequest, on_progress: ProgressCallback, cancel: CancelToken) -> Path:
        src_name = _filename(request.info.url)
        src_ext = src_name.rpartition(".")[2].lower()
        out_ext = request.output_format.extension
        request.output_dir.mkdir(parents=True, exist_ok=True)
        base = _safe(request.info.title)
        final = request.output_dir / f"{base}.{out_ext}"
        tmp = request.output_dir / f"{base}.{src_ext}.part"

        try:
            with self._open(request.info.url) as resp, open(tmp, "wb") as fh:
                length = resp.headers.get("Content-Length")
                total = int(length) if length and length.isdigit() else None
                done, started = 0, time.monotonic()
                while True:
                    cancel.raise_if_cancelled()
                    chunk = resp.read(CHUNK)
                    if not chunk:
                        break
                    fh.write(chunk)
                    done += len(chunk)
                    elapsed = max(time.monotonic() - started, 1e-6)
                    speed = done / elapsed
                    eta = (total - done) / speed if total and speed else None
                    on_progress(DownloadProgress("downloading", done, total, speed, eta, "Téléchargement"))
        except DownloadCancelled:
            tmp.unlink(missing_ok=True)
            raise
        except OSError as exc:
            tmp.unlink(missing_ok=True)
            raise ProviderError(f"Échec du téléchargement : {exc}") from exc

        if src_ext == out_ext:
            tmp.replace(final)
        else:
            on_progress(DownloadProgress("processing", message="Conversion…"))
            self._convert(tmp, final, request.output_format)
            tmp.unlink(missing_ok=True)
        on_progress(DownloadProgress("finished", message="Terminé"))
        return final

    def _convert(self, src: Path, dst: Path, output: OutputFormat) -> None:
        ffmpeg = find_ffmpeg()
        if not ffmpeg:
            raise ProviderError("ffmpeg est nécessaire pour changer de format.")
        if output.audio_only:
            codec = ["-vn", "-c:a", "libmp3lame" if output.extension == "mp3" else "aac", "-q:a", "2"]
        elif output.extension == "webm":
            codec = ["-c:v", "libvpx-vp9", "-c:a", "libopus"]
        else:
            codec = ["-c", "copy"]
        cmd = [str(ffmpeg), "-y", "-loglevel", "error", "-i", str(src), *codec, str(dst)]
        flags = getattr(subprocess, "CREATE_NO_WINDOW", 0)
        result = subprocess.run(cmd, capture_output=True, text=True, creationflags=flags)
        if result.returncode != 0:
            raise ProviderError(f"Conversion impossible : {result.stderr.strip()[-300:]}")
