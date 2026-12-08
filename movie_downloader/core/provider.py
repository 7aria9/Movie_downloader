"""Interface commune à toutes les méthodes de récupération.

Une *méthode de récupération* (``Provider``) sait, pour certaines URL :

1. analyser la page (``extract``) et renvoyer titre, miniature et qualités ;
2. télécharger la qualité choisie dans le format demandé (``download``).

Pour ajouter un site ou une nouvelle technique (HLS, API spécifique, navigateur
piloté, etc.), il suffit de créer une sous-classe et de l'enregistrer dans
``movie_downloader.providers.default_registry``.
"""

from __future__ import annotations

from abc import ABC, abstractmethod
from collections.abc import Callable
from pathlib import Path

from .models import OUTPUT_FORMATS, CancelToken, DownloadProgress, DownloadRequest, OutputFormat, VideoInfo

ProgressCallback = Callable[[DownloadProgress], None]


class ProviderError(Exception):
    """Erreur lisible par l'utilisateur, levée par une méthode de récupération."""


class Provider(ABC):
    #: Identifiant stable (utilisé dans les réglages).
    id: str = ""
    #: Nom affiché dans l'interface.
    name: str = ""
    #: Description courte affichée en infobulle.
    description: str = ""
    #: Plus la valeur est haute, plus la méthode est essayée tôt en mode « Auto ».
    priority: int = 0

    def is_available(self) -> tuple[bool, str]:
        """Indique si la méthode est utilisable (dépendances présentes…)."""
        return True, ""

    @abstractmethod
    def supports(self, url: str) -> bool:
        """Vrai si cette méthode peut tenter de traiter l'URL."""

    @abstractmethod
    def extract(self, url: str) -> VideoInfo:
        """Analyse la page et renvoie les informations de la vidéo."""

    @abstractmethod
    def download(
        self,
        request: DownloadRequest,
        on_progress: ProgressCallback,
        cancel: CancelToken,
    ) -> Path:
        """Télécharge la vidéo et renvoie le chemin du fichier final."""

    def output_formats(self, info: VideoInfo) -> list[OutputFormat]:
        """Formats d'enregistrement proposés pour cette vidéo."""
        return list(OUTPUT_FORMATS)
