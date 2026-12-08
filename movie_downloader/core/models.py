"""Modèles de données partagés entre l'interface et les méthodes de récupération."""

from __future__ import annotations

import threading
from dataclasses import dataclass, field
from pathlib import Path
from typing import Any


@dataclass(frozen=True)
class OutputFormat:
    """Format d'enregistrement proposé à l'utilisateur."""

    id: str
    label: str
    extension: str
    audio_only: bool = False


MP4 = OutputFormat("mp4", "MP4 (vidéo, compatible partout)", "mp4")
MKV = OutputFormat("mkv", "MKV (vidéo, conteneur souple)", "mkv")
WEBM = OutputFormat("webm", "WebM (vidéo, VP9/AV1)", "webm")
MP3 = OutputFormat("mp3", "MP3 (audio seul)", "mp3", audio_only=True)
M4A = OutputFormat("m4a", "M4A (audio seul, AAC)", "m4a", audio_only=True)

VIDEO_FORMATS: tuple[OutputFormat, ...] = (MP4, MKV, WEBM)
AUDIO_FORMATS: tuple[OutputFormat, ...] = (MP3, M4A)
OUTPUT_FORMATS: tuple[OutputFormat, ...] = VIDEO_FORMATS + AUDIO_FORMATS


@dataclass(frozen=True)
class QualityOption:
    """Une qualité récupérable pour une vidéo donnée.

    ``id`` est opaque pour l'interface : seule la méthode de récupération qui l'a
    produite sait l'interpréter.
    """

    id: str
    label: str
    height: int | None = None
    audio_only: bool = False
    filesize: int | None = None

    @property
    def display(self) -> str:
        if self.filesize:
            return f"{self.label}  ·  ~{human_size(self.filesize)}"
        return self.label


@dataclass
class VideoInfo:
    """Résultat de l'analyse d'une page."""

    url: str
    title: str
    provider_id: str
    qualities: list[QualityOption]
    thumbnail_urls: list[str] = field(default_factory=list)
    duration: float | None = None
    uploader: str | None = None
    site: str | None = None
    # Données privées de la méthode de récupération (ex. dictionnaire yt-dlp).
    raw: Any = field(default=None, repr=False, compare=False)


@dataclass
class DownloadRequest:
    info: VideoInfo
    quality: QualityOption
    output_format: OutputFormat
    output_dir: Path


@dataclass
class DownloadProgress:
    status: str  # "downloading" | "processing" | "finished"
    downloaded_bytes: int = 0
    total_bytes: int | None = None
    speed: float | None = None  # octets / seconde
    eta: float | None = None  # secondes
    message: str = ""

    @property
    def fraction(self) -> float | None:
        if self.total_bytes and self.total_bytes > 0:
            return max(0.0, min(1.0, self.downloaded_bytes / self.total_bytes))
        return None


class DownloadCancelled(Exception):
    """Levée quand l'utilisateur annule un téléchargement."""


class CancelToken:
    """Jeton d'annulation partagé entre l'interface et le thread de travail."""

    def __init__(self) -> None:
        self._event = threading.Event()

    def cancel(self) -> None:
        self._event.set()

    @property
    def cancelled(self) -> bool:
        return self._event.is_set()

    def raise_if_cancelled(self) -> None:
        if self.cancelled:
            raise DownloadCancelled()


def human_size(num: float | None) -> str:
    if num is None:
        return "?"
    for unit in ("o", "Ko", "Mo", "Go"):
        if abs(num) < 1024 or unit == "Go":
            return f"{num:.0f} {unit}" if unit == "o" else f"{num:.1f} {unit}"
        num /= 1024
    return f"{num:.1f} Go"


def human_duration(seconds: float | None) -> str:
    if seconds is None:
        return ""
    seconds = int(round(seconds))
    h, rem = divmod(seconds, 3600)
    m, s = divmod(rem, 60)
    return f"{h}:{m:02d}:{s:02d}" if h else f"{m}:{s:02d}"
