"""Parcours complet dans la fenêtre : analyse puis téléchargement (hors écran)."""

import time

import pytest

from movie_downloader.core.ffmpeg import find_ffmpeg
from movie_downloader.ui.widgets import DownloadItem

from .test_downloads_integration import server  # noqa: F401

pytestmark = pytest.mark.skipif(find_ffmpeg() is None, reason="ffmpeg absent")


def wait_until(app, predicate, timeout=30):
    end = time.monotonic() + timeout
    while time.monotonic() < end:
        app.processEvents()
        if predicate():
            return True
        time.sleep(0.02)
    return False


def test_analyze_and_download(server, tmp_path):  # noqa: F811
    from movie_downloader.app import create_app
    from movie_downloader.providers import default_registry
    from movie_downloader.ui.main_window import MainWindow

    app = create_app([])
    win = MainWindow(default_registry())
    win.settings.clear()
    win.folder_input.setText(str(tmp_path))
    win.url_input.setText(server)
    win.analyze()
    ok = wait_until(app, lambda: win.info is not None)
    assert ok, win.placeholder_label.text()
    assert win.title_label.text() == "clip"
    assert win.quality_combo.count() >= 1 and win.format_combo.count() >= 1

    mkv = next(i for i in range(win.format_combo.count()) if win.format_combo.itemData(i).id == "mkv")
    win.format_combo.setCurrentIndex(mkv)
    win.start_download()
    item = win.downloads_layout.itemAt(0).widget()
    assert isinstance(item, DownloadItem)
    assert wait_until(app, lambda: item.result_path is not None)
    assert item.result_path.suffix == ".mkv" and item.result_path.exists()
    win.close()
