"""Widgets réutilisables de l'interface."""

from __future__ import annotations

import os
import subprocess
import sys
from pathlib import Path

from PySide6.QtCore import QRectF, QSize, Qt, QUrl, Signal
from PySide6.QtGui import QDesktopServices, QImage, QPainter, QPainterPath, QPixmap
from PySide6.QtWidgets import (
    QFrame,
    QHBoxLayout,
    QLabel,
    QProgressBar,
    QPushButton,
    QSizePolicy,
    QVBoxLayout,
    QWidget,
)

from movie_downloader.core.models import DownloadProgress, human_duration, human_size


def rounded_pixmap(image: QImage, size: QSize, radius: float = 8) -> QPixmap:
    """Recadre l'image en 'cover' dans ``size`` avec des coins arrondis."""
    dpr = 2.0
    target = QPixmap(int(size.width() * dpr), int(size.height() * dpr))
    target.setDevicePixelRatio(dpr)
    target.fill(Qt.GlobalColor.transparent)
    scaled = image.scaled(
        target.size(), Qt.AspectRatioMode.KeepAspectRatioByExpanding, Qt.TransformationMode.SmoothTransformation
    )
    scaled.setDevicePixelRatio(dpr)
    painter = QPainter(target)
    painter.setRenderHint(QPainter.RenderHint.Antialiasing)
    path = QPainterPath()
    path.addRoundedRect(QRectF(0, 0, size.width(), size.height()), radius, radius)
    painter.setClipPath(path)
    x = (size.width() - scaled.width() / dpr) / 2
    y = (size.height() - scaled.height() / dpr) / 2
    painter.drawImage(int(x), int(y), scaled)
    painter.end()
    return target


class Thumbnail(QLabel):
    """Miniature 16:9 avec badge de durée."""

    def __init__(self, width: int = 320, parent: QWidget | None = None) -> None:
        super().__init__(parent)
        self.setObjectName("Thumbnail")
        self._size = QSize(width, width * 9 // 16)
        self.setFixedSize(self._size)
        self.setAlignment(Qt.AlignmentFlag.AlignCenter)
        self._badge = QLabel(self)
        self._badge.setObjectName("Badge")
        self._badge.hide()
        self.clear_image("Aperçu")

    def clear_image(self, text: str = "") -> None:
        self.setPixmap(QPixmap())
        self.setText(text)

    def set_image_data(self, data: bytes) -> bool:
        image = QImage.fromData(data)
        if image.isNull():
            self.clear_image("Aperçu indisponible")
            return False
        self.setText("")
        self.setPixmap(rounded_pixmap(image, self._size))
        return True

    def set_duration(self, seconds: float | None) -> None:
        text = human_duration(seconds)
        self._badge.setVisible(bool(text))
        self._badge.setText(text)
        self._badge.adjustSize()
        self._badge.move(self.width() - self._badge.width() - 8, self.height() - self._badge.height() - 8)


def open_in_explorer(path: Path) -> None:
    """Ouvre l'explorateur en sélectionnant le fichier (Windows) ou le dossier."""
    if sys.platform == "win32" and path.exists() and path.is_file():
        subprocess.Popen(["explorer", "/select,", os.path.normpath(path)])
        return
    folder = path if path.is_dir() else path.parent
    QDesktopServices.openUrl(QUrl.fromLocalFile(str(folder)))


class DownloadItem(QFrame):
    """Ligne de la liste des téléchargements."""

    cancel_requested = Signal()

    def __init__(self, title: str, subtitle: str, parent: QWidget | None = None) -> None:
        super().__init__(parent)
        self.setObjectName("DownloadItem")
        self.result_path: Path | None = None

        self.thumb = QLabel()
        self.thumb.setObjectName("Thumbnail")
        self.thumb.setFixedSize(96, 54)

        self.title = QLabel(title)
        self.title.setObjectName("SectionTitle")
        self.title.setSizePolicy(QSizePolicy.Policy.Ignored, QSizePolicy.Policy.Preferred)
        self.title.setToolTip(title)
        self.subtitle = QLabel(subtitle)
        self.subtitle.setObjectName("Muted")
        self.status = QLabel("En attente…")
        self.status.setObjectName("Muted")

        self.bar = QProgressBar()
        self.bar.setTextVisible(False)
        self.bar.setRange(0, 1000)
        self.bar.setValue(0)

        self.cancel_btn = QPushButton("Annuler")
        self.cancel_btn.setObjectName("Ghost")
        self.cancel_btn.clicked.connect(self.cancel_requested)
        self.open_btn = QPushButton("Afficher")
        self.open_btn.setObjectName("Ghost")
        self.open_btn.hide()
        self.open_btn.clicked.connect(lambda: self.result_path and open_in_explorer(self.result_path))

        text = QVBoxLayout()
        text.setSpacing(4)
        head = QHBoxLayout()
        head.addWidget(self.title, 1)
        head.addWidget(self.subtitle)
        text.addLayout(head)
        text.addWidget(self.bar)
        foot = QHBoxLayout()
        foot.addWidget(self.status, 1)
        foot.addWidget(self.open_btn)
        foot.addWidget(self.cancel_btn)
        text.addLayout(foot)

        row = QHBoxLayout(self)
        row.setContentsMargins(12, 10, 12, 10)
        row.setSpacing(12)
        row.addWidget(self.thumb)
        row.addLayout(text, 1)

    def set_thumbnail(self, image: QImage) -> None:
        if not image.isNull():
            self.thumb.setPixmap(rounded_pixmap(image, self.thumb.size(), 6))

    def _set_state(self, state: str) -> None:
        self.bar.setProperty("state", state)
        self.bar.style().unpolish(self.bar)
        self.bar.style().polish(self.bar)

    def update_progress(self, p: DownloadProgress) -> None:
        if p.status == "downloading":
            frac = p.fraction
            if frac is None:
                self.bar.setRange(0, 0)
            else:
                self.bar.setRange(0, 1000)
                self.bar.setValue(int(frac * 1000))
            bits = [p.message or "Téléchargement"]
            if frac is not None:
                bits.append(f"{frac * 100:.0f} %")
            if p.total_bytes:
                bits.append(f"{human_size(p.downloaded_bytes)} / {human_size(p.total_bytes)}")
            if p.speed:
                bits.append(f"{human_size(p.speed)}/s")
            if p.eta:
                bits.append(f"reste {human_duration(p.eta)}")
            self.status.setText("  ·  ".join(bits))
        elif p.status == "processing":
            self.bar.setRange(0, 0)
            self.status.setText(p.message or "Traitement…")

    def mark_done(self, path: Path) -> None:
        self.result_path = path
        self.bar.setRange(0, 1)
        self.bar.setValue(1)
        self._set_state("done")
        self.status.setText(f"Terminé  ·  {path.name}")
        self.status.setToolTip(str(path))
        self.cancel_btn.hide()
        self.open_btn.show()

    def mark_failed(self, message: str) -> None:
        self.bar.setRange(0, 1)
        self.bar.setValue(1)
        self._set_state("error")
        first = message.splitlines()[0] if message else "Échec"
        self.status.setText(f"Échec  ·  {first}")
        self.status.setToolTip(message)
        self.cancel_btn.hide()

    def mark_cancelled(self) -> None:
        self.bar.setRange(0, 1)
        self.bar.setValue(0)
        self.status.setText("Annulé")
        self.cancel_btn.hide()
