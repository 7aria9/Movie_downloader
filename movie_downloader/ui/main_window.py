"""Fenêtre principale."""

from __future__ import annotations

from pathlib import Path

from PySide6.QtCore import QSettings, QStandardPaths, Qt
from PySide6.QtGui import QDragEnterEvent, QDropEvent, QGuiApplication, QImage, QKeySequence, QShortcut
from PySide6.QtWidgets import (
    QComboBox,
    QFileDialog,
    QFrame,
    QGridLayout,
    QHBoxLayout,
    QLabel,
    QLineEdit,
    QMainWindow,
    QProgressBar,
    QPushButton,
    QScrollArea,
    QSizePolicy,
    QStackedLayout,
    QVBoxLayout,
    QWidget,
)

from movie_downloader import APP_NAME
from movie_downloader.core import (
    CancelToken,
    DownloadRequest,
    OutputFormat,
    ProviderRegistry,
    QualityOption,
    VideoInfo,
)
from movie_downloader.core.ffmpeg import find_ffmpeg
from movie_downloader.core.models import human_duration

from .widgets import DownloadItem, Thumbnail
from .workers import Task, fetch_bytes

AUTO = ""


def _card() -> QFrame:
    card = QFrame()
    card.setObjectName("Card")
    return card


def _field(text: str) -> QLabel:
    label = QLabel(text)
    label.setObjectName("FieldLabel")
    return label


class MainWindow(QMainWindow):
    def __init__(self, registry: ProviderRegistry) -> None:
        super().__init__()
        self.registry = registry
        self.settings = QSettings()
        self.info: VideoInfo | None = None
        self._thumb_image = QImage()
        self._analysis_id = 0
        self._active: dict[DownloadItem, CancelToken] = {}

        self.setWindowTitle(APP_NAME)
        self.setMinimumSize(860, 640)
        self.resize(980, 760)
        self.setAcceptDrops(True)

        root = QWidget()
        root.setObjectName("Root")
        self.setCentralWidget(root)
        layout = QVBoxLayout(root)
        layout.setContentsMargins(28, 24, 28, 16)
        layout.setSpacing(16)

        layout.addLayout(self._build_header())
        layout.addWidget(self._build_url_bar())
        layout.addWidget(self._build_preview())
        layout.addLayout(self._build_downloads(), 1)
        self._build_status_bar()

        QShortcut(QKeySequence("Ctrl+L"), self, activated=lambda: (self.url_input.setFocus(), self.url_input.selectAll()))
        self._restore_settings()

    # ------------------------------------------------------------------ construction
    def _build_header(self) -> QVBoxLayout:
        box = QVBoxLayout()
        box.setSpacing(2)
        title = QLabel(APP_NAME)
        title.setObjectName("AppTitle")
        subtitle = QLabel("Collez le lien d'une page vidéo, choisissez la qualité et le format, puis téléchargez.")
        subtitle.setObjectName("Subtitle")
        box.addWidget(title)
        box.addWidget(subtitle)
        return box

    def _build_url_bar(self) -> QFrame:
        card = _card()
        row = QHBoxLayout(card)
        row.setContentsMargins(14, 14, 14, 14)
        row.setSpacing(8)

        self.url_input = QLineEdit()
        self.url_input.setObjectName("UrlInput")
        self.url_input.setPlaceholderText("https://…  lien de la page de streaming")
        self.url_input.setClearButtonEnabled(True)
        self.url_input.returnPressed.connect(self.analyze)

        paste = QPushButton("Coller")
        paste.setToolTip("Coller le lien du presse-papiers et analyser")
        paste.clicked.connect(self._paste_and_analyze)

        self.method_combo = QComboBox()
        self.method_combo.setToolTip("Méthode de récupération")
        self.method_combo.addItem("Méthode : Auto", AUTO)
        for provider in self.registry.all():
            ok, why = provider.is_available()
            self.method_combo.addItem(f"Méthode : {provider.name}", provider.id)
            idx = self.method_combo.count() - 1
            self.method_combo.setItemData(idx, provider.description if ok else f"Indisponible : {why}", Qt.ItemDataRole.ToolTipRole)
            if not ok:
                self.method_combo.model().item(idx).setEnabled(False)

        self.analyze_btn = QPushButton("Analyser")
        self.analyze_btn.setObjectName("Primary")
        self.analyze_btn.clicked.connect(self.analyze)

        row.addWidget(self.url_input, 1)
        row.addWidget(paste)
        row.addWidget(self.method_combo)
        row.addWidget(self.analyze_btn)
        return card

    def _build_preview(self) -> QFrame:
        card = _card()
        self.preview_stack = QStackedLayout(card)

        # État vide / chargement / erreur
        placeholder = QWidget()
        ph = QVBoxLayout(placeholder)
        ph.setContentsMargins(24, 36, 24, 36)
        self.placeholder_label = QLabel()
        self.placeholder_label.setAlignment(Qt.AlignmentFlag.AlignCenter)
        self.placeholder_label.setWordWrap(True)
        self.placeholder_label.setTextInteractionFlags(Qt.TextInteractionFlag.TextSelectableByMouse)
        self.placeholder_busy = QProgressBar()
        self.placeholder_busy.setRange(0, 0)
        self.placeholder_busy.setFixedWidth(220)
        self.placeholder_busy.hide()
        ph.addStretch(1)
        ph.addWidget(self.placeholder_label)
        ph.addWidget(self.placeholder_busy, 0, Qt.AlignmentFlag.AlignHCenter)
        ph.addStretch(1)
        self.preview_stack.addWidget(placeholder)

        # Fiche de la vidéo
        details = QWidget()
        row = QHBoxLayout(details)
        row.setContentsMargins(16, 16, 16, 16)
        row.setSpacing(20)

        self.thumbnail = Thumbnail(320)
        row.addWidget(self.thumbnail, 0, Qt.AlignmentFlag.AlignTop)

        col = QVBoxLayout()
        col.setSpacing(6)
        self.title_label = QLabel()
        self.title_label.setObjectName("VideoTitle")
        self.title_label.setWordWrap(True)
        self.title_label.setTextInteractionFlags(Qt.TextInteractionFlag.TextSelectableByMouse)
        self.title_label.setSizePolicy(QSizePolicy.Policy.Ignored, QSizePolicy.Policy.Preferred)
        self.meta_label = QLabel()
        self.meta_label.setObjectName("Muted")
        self.method_pill = QLabel()
        self.method_pill.setObjectName("Pill")
        col.addWidget(self.title_label)
        col.addWidget(self.meta_label)
        col.addWidget(self.method_pill, 0, Qt.AlignmentFlag.AlignLeft)
        col.addSpacing(8)

        grid = QGridLayout()
        grid.setHorizontalSpacing(10)
        grid.setVerticalSpacing(4)
        self.quality_combo = QComboBox()
        self.quality_combo.currentIndexChanged.connect(self._on_quality_changed)
        self.format_combo = QComboBox()
        self.format_combo.currentIndexChanged.connect(self._on_format_changed)
        grid.addWidget(_field("Qualité"), 0, 0)
        grid.addWidget(_field("Format d'enregistrement"), 0, 1)
        grid.addWidget(self.quality_combo, 1, 0)
        grid.addWidget(self.format_combo, 1, 1)

        self.folder_input = QLineEdit()
        self.folder_input.setReadOnly(True)
        browse = QPushButton("Parcourir…")
        browse.clicked.connect(self._choose_folder)
        folder_row = QHBoxLayout()
        folder_row.setSpacing(8)
        folder_row.addWidget(self.folder_input, 1)
        folder_row.addWidget(browse)
        grid.addWidget(_field("Dossier de destination"), 2, 0, 1, 2)
        grid.addLayout(folder_row, 3, 0, 1, 2)
        grid.setColumnStretch(0, 1)
        grid.setColumnStretch(1, 1)
        col.addLayout(grid)
        col.addStretch(1)

        actions = QHBoxLayout()
        self.download_hint = QLabel()
        self.download_hint.setObjectName("Muted")
        self.download_btn = QPushButton("Télécharger")
        self.download_btn.setObjectName("Primary")
        self.download_btn.clicked.connect(self.start_download)
        actions.addWidget(self.download_hint, 1)
        actions.addWidget(self.download_btn)
        col.addLayout(actions)

        row.addLayout(col, 1)
        self.preview_stack.addWidget(details)
        self._show_placeholder("Aucune vidéo pour l'instant. Collez un lien ci-dessus ou glissez-le dans la fenêtre.")
        return card

    def _build_downloads(self) -> QVBoxLayout:
        box = QVBoxLayout()
        box.setSpacing(8)
        head = QHBoxLayout()
        title = QLabel("Téléchargements")
        title.setObjectName("SectionTitle")
        self.clear_btn = QPushButton("Effacer les terminés")
        self.clear_btn.setObjectName("Ghost")
        self.clear_btn.clicked.connect(self._clear_finished)
        head.addWidget(title, 1)
        head.addWidget(self.clear_btn)
        box.addLayout(head)

        self.downloads_container = QWidget()
        self.downloads_layout = QVBoxLayout(self.downloads_container)
        self.downloads_layout.setContentsMargins(0, 0, 4, 0)
        self.downloads_layout.setSpacing(8)
        self.empty_downloads = QLabel("Les vidéos téléchargées apparaîtront ici.")
        self.empty_downloads.setObjectName("Muted")
        self.downloads_layout.addWidget(self.empty_downloads)
        self.downloads_layout.addStretch(1)

        scroll = QScrollArea()
        scroll.setWidgetResizable(True)
        scroll.setHorizontalScrollBarPolicy(Qt.ScrollBarPolicy.ScrollBarAlwaysOff)
        scroll.setWidget(self.downloads_container)
        box.addWidget(scroll, 1)
        return box

    def _build_status_bar(self) -> None:
        ffmpeg = find_ffmpeg()
        text = (
            "ffmpeg détecté : fusion audio/vidéo et conversion disponibles"
            if ffmpeg
            else "ffmpeg introuvable : formats limités (installez ffmpeg ou placez-le dans le dossier « ffmpeg »)"
        )
        label = QLabel(text)
        label.setToolTip(str(ffmpeg) if ffmpeg else "")
        self.statusBar().addWidget(label)
        self.statusBar().setSizeGripEnabled(False)

    # ------------------------------------------------------------------ réglages
    def _default_folder(self) -> str:
        movies = QStandardPaths.writableLocation(QStandardPaths.StandardLocation.MoviesLocation)
        return movies or str(Path.home() / "Videos")

    def _restore_settings(self) -> None:
        self.folder_input.setText(str(self.settings.value("output_dir", self._default_folder())))
        method = self.settings.value("method", AUTO)
        idx = self.method_combo.findData(method)
        self.method_combo.setCurrentIndex(max(idx, 0))

    def closeEvent(self, event) -> None:  # noqa: N802
        self.settings.setValue("output_dir", self.folder_input.text())
        self.settings.setValue("method", self.method_combo.currentData())
        for token in self._active.values():
            token.cancel()
        super().closeEvent(event)

    def _choose_folder(self) -> None:
        folder = QFileDialog.getExistingDirectory(self, "Dossier de destination", self.folder_input.text())
        if folder:
            self.folder_input.setText(folder)
            self.settings.setValue("output_dir", folder)

    # ------------------------------------------------------------------ analyse
    def _paste_and_analyze(self) -> None:
        text = QGuiApplication.clipboard().text().strip()
        if text:
            self.url_input.setText(text)
            self.analyze()

    def _show_placeholder(self, text: str, busy: bool = False, error: bool = False) -> None:
        self.placeholder_label.setObjectName("Error" if error else "Muted")
        self.placeholder_label.style().unpolish(self.placeholder_label)
        self.placeholder_label.style().polish(self.placeholder_label)
        self.placeholder_label.setText(text)
        self.placeholder_busy.setVisible(busy)
        self.preview_stack.setCurrentIndex(0)

    def analyze(self) -> None:
        url = self.url_input.text().strip()
        if not url:
            self.url_input.setFocus()
            return
        self._analysis_id += 1
        analysis_id = self._analysis_id
        self.info = None
        self.analyze_btn.setEnabled(False)
        self._show_placeholder("Analyse de la page…", busy=True)

        task = Task(self.registry.extract, url, self.method_combo.currentData() or None)
        task.signals.succeeded.connect(lambda info: self._on_analyzed(analysis_id, info))
        task.signals.failed.connect(lambda msg: self._on_analyze_failed(analysis_id, msg))
        task.start()

    def _on_analyze_failed(self, analysis_id: int, message: str) -> None:
        if analysis_id != self._analysis_id:
            return
        self.analyze_btn.setEnabled(True)
        self._show_placeholder(message, error=True)

    def _on_analyzed(self, analysis_id: int, info: VideoInfo) -> None:
        if analysis_id != self._analysis_id:
            return
        self.analyze_btn.setEnabled(True)
        self.info = info
        provider = self.registry.get(info.provider_id)

        self.title_label.setText(info.title)
        meta = [m for m in (info.uploader, info.site, human_duration(info.duration)) if m]
        self.meta_label.setText("  ·  ".join(meta))
        self.method_pill.setText(f"Récupéré via {provider.name}")

        self.quality_combo.blockSignals(True)
        self.quality_combo.clear()
        for q in info.qualities:
            self.quality_combo.addItem(q.display, q)
        self.quality_combo.blockSignals(False)

        self.format_combo.blockSignals(True)
        self.format_combo.clear()
        for f in provider.output_formats(info):
            self.format_combo.addItem(f.label, f)
        saved = self.settings.value("format", "mp4")
        for i in range(self.format_combo.count()):
            if self.format_combo.itemData(i).id == saved:
                self.format_combo.setCurrentIndex(i)
        self.format_combo.blockSignals(False)
        self._on_format_changed()

        self.thumbnail.set_duration(info.duration)
        self._thumb_image = QImage()
        if info.thumbnail_urls:
            self.thumbnail.clear_image("Chargement…")
            task = Task(fetch_bytes, info.thumbnail_urls)
            task.signals.succeeded.connect(lambda data: self._on_thumbnail(analysis_id, data))
            task.signals.failed.connect(lambda _msg: self._on_thumbnail(analysis_id, b""))
            task.start()
        else:
            self.thumbnail.clear_image("Pas d'aperçu")
        self.preview_stack.setCurrentIndex(1)

    def _on_thumbnail(self, analysis_id: int, data: bytes) -> None:
        if analysis_id != self._analysis_id:
            return
        if data and self.thumbnail.set_image_data(data):
            self._thumb_image = QImage.fromData(data)
        else:
            self.thumbnail.clear_image("Aperçu indisponible")

    # ------------------------------------------------------------------ choix qualité/format
    def _current_quality(self) -> QualityOption | None:
        return self.quality_combo.currentData()

    def _current_format(self) -> OutputFormat | None:
        return self.format_combo.currentData()

    def _on_quality_changed(self, *_args) -> None:
        q, f = self._current_quality(), self._current_format()
        if q and f and q.audio_only and not f.audio_only:
            for i in range(self.format_combo.count()):
                if self.format_combo.itemData(i).audio_only:
                    self.format_combo.setCurrentIndex(i)
                    break
        self._update_hint()

    def _on_format_changed(self, *_args) -> None:
        f = self._current_format()
        if f is None:
            return
        self.settings.setValue("format", f.id)
        audio_idx = next(
            (i for i in range(self.quality_combo.count()) if self.quality_combo.itemData(i).audio_only), -1
        )
        if f.audio_only:
            if audio_idx >= 0:
                self.quality_combo.setCurrentIndex(audio_idx)
            self.quality_combo.setEnabled(False)
        else:
            self.quality_combo.setEnabled(True)
            q = self._current_quality()
            if q and q.audio_only and self.quality_combo.count() > 1:
                self.quality_combo.setCurrentIndex(0)
        self._update_hint()

    def _update_hint(self) -> None:
        f = self._current_format()
        self.download_hint.setText("Seule la piste audio sera enregistrée." if f and f.audio_only else "")

    # ------------------------------------------------------------------ téléchargement
    def start_download(self) -> None:
        info, quality, fmt = self.info, self._current_quality(), self._current_format()
        if not (info and quality and fmt):
            return
        provider = self.registry.get(info.provider_id)
        request = DownloadRequest(info, quality, fmt, Path(self.folder_input.text()))
        token = CancelToken()

        item = DownloadItem(info.title, f"{quality.label} · {fmt.extension.upper()}")
        item.set_thumbnail(self._thumb_image)
        self.empty_downloads.hide()
        self.downloads_layout.insertWidget(0, item)
        self._active[item] = token
        item.cancel_requested.connect(token.cancel)

        task = Task(lambda progress: provider.download(request, progress, token), with_progress=True)
        task.signals.progress.connect(item.update_progress)
        task.signals.succeeded.connect(lambda path: self._finish(item, lambda: item.mark_done(path)))
        task.signals.failed.connect(lambda msg: self._finish(item, lambda: item.mark_failed(msg)))
        task.signals.cancelled.connect(lambda: self._finish(item, item.mark_cancelled))
        task.start()
        self.statusBar().showMessage(f"Téléchargement lancé : {info.title}", 4000)

    def _finish(self, item: DownloadItem, update) -> None:
        self._active.pop(item, None)
        update()

    def _clear_finished(self) -> None:
        for i in reversed(range(self.downloads_layout.count())):
            widget = self.downloads_layout.itemAt(i).widget()
            if isinstance(widget, DownloadItem) and widget not in self._active:
                widget.setParent(None)
                widget.deleteLater()
        if not self._active and not any(
            isinstance(self.downloads_layout.itemAt(i).widget(), DownloadItem)
            for i in range(self.downloads_layout.count())
        ):
            self.empty_downloads.show()

    # ------------------------------------------------------------------ glisser-déposer
    def dragEnterEvent(self, event: QDragEnterEvent) -> None:  # noqa: N802
        if event.mimeData().hasUrls() or event.mimeData().hasText():
            event.acceptProposedAction()

    def dropEvent(self, event: QDropEvent) -> None:  # noqa: N802
        mime = event.mimeData()
        text = mime.urls()[0].toString() if mime.hasUrls() else mime.text()
        if text.strip():
            self.url_input.setText(text.strip())
            self.analyze()
