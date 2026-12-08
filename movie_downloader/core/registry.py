"""Registre des méthodes de récupération et sélection automatique."""

from __future__ import annotations

import logging

from .models import VideoInfo
from .provider import Provider, ProviderError

log = logging.getLogger(__name__)


class ProviderRegistry:
    def __init__(self) -> None:
        self._providers: dict[str, Provider] = {}

    def register(self, provider: Provider) -> Provider:
        if not provider.id:
            raise ValueError("Une méthode de récupération doit avoir un identifiant.")
        if provider.id in self._providers:
            raise ValueError(f"Méthode déjà enregistrée : {provider.id}")
        self._providers[provider.id] = provider
        return provider

    def get(self, provider_id: str) -> Provider:
        try:
            return self._providers[provider_id]
        except KeyError:
            raise ProviderError(f"Méthode de récupération inconnue : {provider_id}") from None

    def all(self) -> list[Provider]:
        return sorted(self._providers.values(), key=lambda p: -p.priority)

    def available(self) -> list[Provider]:
        return [p for p in self.all() if p.is_available()[0]]

    def candidates(self, url: str) -> list[Provider]:
        """Méthodes disponibles capables de traiter l'URL, par priorité décroissante."""
        return [p for p in self.available() if p.supports(url)]

    def extract(self, url: str, provider_id: str | None = None) -> VideoInfo:
        """Analyse l'URL.

        Avec ``provider_id``, seule cette méthode est utilisée. Sinon (mode Auto),
        chaque méthode candidate est essayée jusqu'à ce que l'une réussisse.
        """
        url = url.strip()
        if not url:
            raise ProviderError("Collez d'abord le lien d'une page vidéo.")
        if not url.lower().startswith(("http://", "https://")):
            raise ProviderError("Le lien doit commencer par http:// ou https://")

        if provider_id:
            provider = self.get(provider_id)
            ok, why = provider.is_available()
            if not ok:
                raise ProviderError(f"{provider.name} n'est pas disponible : {why}")
            return provider.extract(url)

        candidates = self.candidates(url)
        if not candidates:
            raise ProviderError("Aucune méthode de récupération ne prend en charge ce lien.")

        errors: list[str] = []
        for provider in candidates:
            try:
                return provider.extract(url)
            except ProviderError as exc:
                log.info("%s a échoué sur %s : %s", provider.id, url, exc)
                errors.append(f"{provider.name} : {exc}")
        raise ProviderError("Aucune méthode n'a pu analyser ce lien.\n" + "\n".join(errors))
