"""Point d'entrée de l'application graphique."""

from __future__ import annotations

import logging
import sys

from PySide6.QtGui import QFont
from PySide6.QtWidgets import QApplication

from movie_downloader import APP_NAME, __version__
from movie_downloader.providers import default_registry
from movie_downloader.ui.main_window import MainWindow
from movie_downloader.ui.theme import STYLESHEET


def create_app(argv: list[str] | None = None) -> QApplication:
    app = QApplication.instance() or QApplication(argv if argv is not None else sys.argv)
    app.setApplicationName(APP_NAME)
    app.setOrganizationName("MovieDownloader")
    app.setApplicationVersion(__version__)
    app.setStyle("Fusion")
    app.setFont(QFont("Segoe UI", 10))
    app.setStyleSheet(STYLESHEET)
    return app


def main() -> int:
    logging.basicConfig(level=logging.INFO, format="%(levelname)s %(name)s: %(message)s")
    if sys.platform == "win32":
        # Icône propre dans la barre des tâches (sinon celle de python.exe).
        import ctypes

        ctypes.windll.shell32.SetCurrentProcessExplicitAppUserModelID("MovieDownloader.App")
    app = create_app()
    window = MainWindow(default_registry())
    window.show()
    return app.exec()
