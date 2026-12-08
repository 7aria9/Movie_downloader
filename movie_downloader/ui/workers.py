"""Exécution des tâches longues hors du thread de l'interface."""

from __future__ import annotations

import traceback
import urllib.request
from collections.abc import Callable
from typing import Any

from PySide6.QtCore import QObject, QRunnable, QThreadPool, Signal

from movie_downloader.core import DownloadCancelled, ProviderError


class TaskSignals(QObject):
    succeeded = Signal(object)
    failed = Signal(str)
    cancelled = Signal()
    progress = Signal(object)
    done = Signal()


# Garde les tâches en vie jusqu'à la livraison de leurs signaux : sans cela,
# l'objet des signaux peut être détruit avant que l'interface ne les reçoive.
_RUNNING: set["Task"] = set()


class Task(QRunnable):
    """Lance ``fn(*args, progress=<callable>)`` dans le pool de threads de Qt.

    ``progress`` n'est passé que si ``with_progress`` est vrai.
    """

    def __init__(self, fn: Callable[..., Any], *args: Any, with_progress: bool = False) -> None:
        super().__init__()
        self.signals = TaskSignals()
        self._fn, self._args, self._with_progress = fn, args, with_progress
        self.setAutoDelete(False)
        self.signals.done.connect(lambda: _RUNNING.discard(self))

    def run(self) -> None:
        try:
            if self._with_progress:
                result = self._fn(*self._args, self.signals.progress.emit)
            else:
                result = self._fn(*self._args)
        except DownloadCancelled:
            self.signals.cancelled.emit()
        except ProviderError as exc:
            self.signals.failed.emit(str(exc))
        except Exception as exc:  # noqa: BLE001
            traceback.print_exc()
            self.signals.failed.emit(f"Erreur inattendue : {exc}")
        else:
            self.signals.succeeded.emit(result)
        finally:
            self.signals.done.emit()

    def start(self) -> "Task":
        _RUNNING.add(self)
        QThreadPool.globalInstance().start(self)
        return self


def fetch_bytes(urls: list[str]) -> bytes:
    """Télécharge la première image disponible parmi ``urls``."""
    last: Exception | None = None
    for url in urls:
        try:
            req = urllib.request.Request(url, headers={"User-Agent": "Mozilla/5.0"})
            with urllib.request.urlopen(req, timeout=15) as resp:
                return resp.read(10 * 1024 * 1024)
        except Exception as exc:  # noqa: BLE001
            last = exc
    raise ProviderError(f"Miniature indisponible ({last})" if last else "Pas de miniature")
