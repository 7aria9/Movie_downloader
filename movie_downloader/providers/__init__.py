"""Méthodes de récupération fournies avec l'application.

Pour en ajouter une : créer un module ici avec une sous-classe de
``movie_downloader.core.Provider`` puis l'ajouter dans ``default_registry``.
"""

from __future__ import annotations

from movie_downloader.core import ProviderRegistry

from .direct_http import DirectHttpProvider
from .ytdlp_provider import YtDlpProvider


def default_registry() -> ProviderRegistry:
    registry = ProviderRegistry()
    registry.register(DirectHttpProvider())
    registry.register(YtDlpProvider())
    return registry


__all__ = ["DirectHttpProvider", "YtDlpProvider", "default_registry"]
