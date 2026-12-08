"""Cœur indépendant de l'interface : modèles, interface des méthodes de récupération, registre."""

from .models import (
    AUDIO_FORMATS,
    OUTPUT_FORMATS,
    VIDEO_FORMATS,
    CancelToken,
    DownloadCancelled,
    DownloadProgress,
    DownloadRequest,
    OutputFormat,
    QualityOption,
    VideoInfo,
)
from .provider import Provider, ProviderError
from .registry import ProviderRegistry

__all__ = [
    "AUDIO_FORMATS",
    "OUTPUT_FORMATS",
    "VIDEO_FORMATS",
    "CancelToken",
    "DownloadCancelled",
    "DownloadProgress",
    "DownloadRequest",
    "OutputFormat",
    "Provider",
    "ProviderError",
    "ProviderRegistry",
    "QualityOption",
    "VideoInfo",
]
