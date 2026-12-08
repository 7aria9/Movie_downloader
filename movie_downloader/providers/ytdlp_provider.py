"""Méthode de récupération basée sur yt-dlp (plus d'un millier de sites)."""

from __future__ import annotations

from pathlib import Path
from typing import Any
from urllib.parse import urlparse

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
from movie_downloader.core.models import AUDIO_FORMATS, OUTPUT_FORMATS, VIDEO_FORMATS
from movie_downloader.core.provider import ProgressCallback

BEST_ID = "best"
AUDIO_ID = "audio"

_HEIGHT_NAMES = {4320: "8K", 2160: "4K", 1440: "QHD", 1080: "Full HD", 720: "HD"}


def _quality_label(height: int) -> str:
    name = _HEIGHT_NAMES.get(height)
    return f"{height}p ({name})" if name else f"{height}p"


def _fmt_size(f: dict[str, Any]) -> int | None:
    return f.get("filesize") or f.get("filesize_approx")


def build_qualities(info: dict[str, Any]) -> list[QualityOption]:
    """Construit la liste des qualités à partir des formats renvoyés par yt-dlp."""
    formats = info.get("formats") or []
    videos = [f for f in formats if f.get("vcodec") not in (None, "none") and f.get("height")]
    audios = [f for f in formats if f.get("acodec") not in (None, "none") and f.get("vcodec") in (None, "none")]
    best_audio_size = max((_fmt_size(a) or 0 for a in audios), default=0)

    by_height: dict[int, int | None] = {}
    for f in videos:
        h = int(f["height"])
        size = _fmt_size(f)
        if size and f.get("acodec") in (None, "none"):
            size += best_audio_size
        current = by_height.get(h)
        by_height[h] = max(filter(None, (current, size)), default=None)

    qualities = [QualityOption(BEST_ID, "Meilleure qualité disponible")]
    for h in sorted(by_height, reverse=True):
        qualities.append(QualityOption(f"h{h}", _quality_label(h), height=h, filesize=by_height[h]))

    # acodec absent = inconnu : on suppose qu'il y a de l'audio.
    has_audio = not formats or any(f.get("acodec") != "none" for f in formats)
    if has_audio:
        qualities.append(
            QualityOption(AUDIO_ID, "Audio seulement", audio_only=True, filesize=best_audio_size or None)
        )
    return qualities


def build_thumbnails(info: dict[str, Any]) -> list[str]:
    thumbs = [t for t in (info.get("thumbnails") or []) if t.get("url")]

    def score(t: dict[str, Any]) -> tuple[int, int, int]:
        url = t["url"].split("?")[0].lower()
        friendly = 1 if url.endswith((".jpg", ".jpeg", ".png")) else 0
        area = (t.get("width") or 0) * (t.get("height") or 0)
        return (t.get("preference") or 0, friendly, area)

    urls = [t["url"] for t in sorted(thumbs, key=score, reverse=True)]
    if info.get("thumbnail") and info["thumbnail"] not in urls:
        urls.insert(0, info["thumbnail"])
    return urls[:5]


def build_format_selector(quality: QualityOption, output: OutputFormat, has_ffmpeg: bool) -> str:
    """Chaîne de sélection de formats yt-dlp pour une qualité et un format de sortie."""
    if output.audio_only or quality.audio_only:
        return "bestaudio/best"

    h = f"[height<={quality.height}]" if quality.height else ""
    if not has_ffmpeg:
        # Sans ffmpeg, impossible de fusionner : on prend un fichier déjà complet.
        return f"best{h}/best"

    preferred = {
        "mp4": f"bestvideo{h}[ext=mp4]+bestaudio[ext=m4a]/",
        "webm": f"bestvideo{h}[ext=webm]+bestaudio[ext=webm]/",
    }.get(output.extension, "")
    return f"{preferred}bestvideo{h}+bestaudio/best{h}/best"


def build_postprocessors(output: OutputFormat, quality: QualityOption) -> list[dict[str, Any]]:
    if output.audio_only or quality.audio_only:
        codec = output.extension if output.audio_only else "m4a"
        return [{"key": "FFmpegExtractAudio", "preferredcodec": codec, "preferredquality": "0"}]
    if output.extension == "webm":
        return [{"key": "FFmpegVideoConvertor", "preferedformat": "webm"}]
    return [{"key": "FFmpegVideoRemuxer", "preferedformat": output.extension}]


class _QuietLogger:
    def debug(self, msg: str) -> None:
        pass

    info = debug
    warning = debug

    def error(self, msg: str) -> None:
        pass


class YtDlpProvider(Provider):
    id = "yt-dlp"
    name = "yt-dlp"
    description = "Moteur générique compatible avec plus d'un millier de sites de streaming."
    priority = 0

    def is_available(self) -> tuple[bool, str]:
        try:
            import yt_dlp  # noqa: F401
        except ImportError:
            return False, "le module yt-dlp n'est pas installé"
        return True, ""

    def supports(self, url: str) -> bool:
        return url.lower().startswith(("http://", "https://"))

    def _base_opts(self) -> dict[str, Any]:
        opts: dict[str, Any] = {
            "quiet": True,
            "no_warnings": True,
            "noplaylist": True,
            "noprogress": True,
            "logger": _QuietLogger(),
        }
        ffmpeg = find_ffmpeg()
        if ffmpeg:
            opts["ffmpeg_location"] = str(ffmpeg)
        return opts

    def extract(self, url: str) -> VideoInfo:
        import yt_dlp

        try:
            with yt_dlp.YoutubeDL({**self._base_opts(), "skip_download": True}) as ydl:
                info = ydl.extract_info(url, download=False)
        except yt_dlp.utils.DownloadError as exc:
            raise ProviderError(_clean_error(exc)) from exc

        if info is None:
            raise ProviderError("Aucune vidéo trouvée sur cette page.")
        if info.get("_type") == "playlist":
            entries = [e for e in (info.get("entries") or []) if e]
            if not entries:
                raise ProviderError("Cette page ne contient aucune vidéo.")
            info = entries[0]

        return VideoInfo(
            url=info.get("webpage_url") or url,
            title=info.get("title") or "Sans titre",
            provider_id=self.id,
            qualities=build_qualities(info),
            thumbnail_urls=build_thumbnails(info),
            duration=info.get("duration"),
            uploader=info.get("uploader") or info.get("channel"),
            site=info.get("extractor_key") or urlparse(url).hostname,
            raw=info,
        )

    def output_formats(self, info: VideoInfo) -> list[OutputFormat]:
        if find_ffmpeg():
            return list(OUTPUT_FORMATS)
        # Sans ffmpeg : pas de conversion, on garde le conteneur d'origine.
        return [VIDEO_FORMATS[0], AUDIO_FORMATS[1]]

    def download(self, request: DownloadRequest, on_progress: ProgressCallback, cancel: CancelToken) -> Path:
        import yt_dlp

        has_ffmpeg = find_ffmpeg() is not None
        output = request.output_format
        request.output_dir.mkdir(parents=True, exist_ok=True)

        parts = {"index": 0}

        def progress_hook(d: dict[str, Any]) -> None:
            if cancel.cancelled:
                raise yt_dlp.utils.DownloadCancelled()
            status = d.get("status")
            fmt = d.get("info_dict") or {}
            kind = "audio" if fmt.get("vcodec") in (None, "none") and fmt.get("acodec") not in (None, "none") else "vidéo"
            if status == "downloading":
                on_progress(
                    DownloadProgress(
                        status="downloading",
                        downloaded_bytes=d.get("downloaded_bytes") or 0,
                        total_bytes=d.get("total_bytes") or d.get("total_bytes_estimate"),
                        speed=d.get("speed"),
                        eta=d.get("eta"),
                        message=f"Téléchargement ({kind})",
                    )
                )
            elif status == "finished":
                parts["index"] += 1
                on_progress(DownloadProgress(status="processing", message="Finalisation…"))

        def pp_hook(d: dict[str, Any]) -> None:
            if cancel.cancelled:
                raise yt_dlp.utils.DownloadCancelled()
            if d.get("status") == "started":
                labels = {
                    "Merger": "Assemblage audio + vidéo…",
                    "FFmpegExtractAudio": "Extraction de l'audio…",
                    "FFmpegVideoConvertor": "Conversion…",
                    "FFmpegVideoRemuxer": "Mise au format…",
                }
                on_progress(DownloadProgress(status="processing", message=labels.get(d.get("postprocessor", ""), "Traitement…")))

        opts = {
            **self._base_opts(),
            "format": build_format_selector(request.quality, output, has_ffmpeg),
            "outtmpl": str(request.output_dir / "%(title).150B [%(id)s].%(ext)s"),
            "windowsfilenames": True,
            "progress_hooks": [progress_hook],
            "postprocessor_hooks": [pp_hook],
            "continuedl": True,
        }
        if has_ffmpeg:
            opts["postprocessors"] = build_postprocessors(output, request.quality)
            if not (output.audio_only or request.quality.audio_only):
                opts["merge_output_format"] = output.extension

        try:
            with yt_dlp.YoutubeDL(opts) as ydl:
                info = ydl.extract_info(request.info.url, download=True)
        except yt_dlp.utils.DownloadCancelled as exc:
            raise DownloadCancelled() from exc
        except yt_dlp.utils.DownloadError as exc:
            if cancel.cancelled:
                raise DownloadCancelled() from exc
            raise ProviderError(_clean_error(exc)) from exc

        if info and info.get("_type") == "playlist":
            info = next((e for e in info.get("entries") or [] if e), info)
        downloads = (info or {}).get("requested_downloads") or []
        path = downloads[0].get("filepath") if downloads else None
        if not path:
            raise ProviderError("Le téléchargement s'est terminé sans fichier.")
        on_progress(DownloadProgress(status="finished", message="Terminé"))
        return Path(path)


def _clean_error(exc: Exception) -> str:
    msg = str(exc)
    for prefix in ("ERROR: ", "[generic] "):
        msg = msg.replace(prefix, "")
    if "Unsupported URL" in msg:
        return "Ce site n'est pas encore pris en charge par yt-dlp."
    return msg.strip() or "Erreur inconnue."
