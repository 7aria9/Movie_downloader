"""Thème sombre sobre inspiré de Windows 11 (Fluent)."""

from pathlib import Path

ASSETS = Path(__file__).resolve().parent / "assets"
CHEVRON = (ASSETS / "chevron-down.svg").as_posix()

ACCENT = "#4c8dff"
ACCENT_HOVER = "#6aa1ff"
ACCENT_PRESSED = "#3a74d9"
BG = "#1b1c1f"
SURFACE = "#24262b"
SURFACE_ALT = "#2c2f35"
BORDER = "#363a42"
TEXT = "#eceef2"
TEXT_MUTED = "#9aa1ad"
DANGER = "#ff6b6b"
SUCCESS = "#4cc38a"

STYLESHEET = f"""
* {{
    font-family: "Segoe UI Variable Text", "Segoe UI", "Inter", sans-serif;
    font-size: 10pt;
    color: {TEXT};
}}
QMainWindow, QWidget#Root {{ background: {BG}; }}
QLabel {{ background: transparent; }}
QLabel#AppTitle {{ font-size: 18pt; font-weight: 600; }}
QLabel#Subtitle, QLabel#Muted {{ color: {TEXT_MUTED}; }}
QLabel#SectionTitle {{ font-size: 11pt; font-weight: 600; }}
QLabel#VideoTitle {{ font-size: 14pt; font-weight: 600; }}
QLabel#FieldLabel {{ color: {TEXT_MUTED}; font-size: 9pt; }}
QLabel#Error {{ color: {DANGER}; }}
QLabel#Success {{ color: {SUCCESS}; }}
QLabel#Thumbnail {{
    background: {SURFACE_ALT};
    border-radius: 8px;
    color: {TEXT_MUTED};
}}
QLabel#Badge {{
    background: rgba(0, 0, 0, 170);
    border-radius: 4px;
    padding: 2px 6px;
    font-size: 9pt;
}}
QLabel#Pill {{
    background: {SURFACE_ALT};
    border: 1px solid {BORDER};
    border-radius: 10px;
    padding: 2px 10px;
    color: {TEXT_MUTED};
    font-size: 9pt;
}}

QFrame#Card {{
    background: {SURFACE};
    border: 1px solid {BORDER};
    border-radius: 10px;
}}
QFrame#DownloadItem {{
    background: {SURFACE};
    border: 1px solid {BORDER};
    border-radius: 8px;
}}

QLineEdit, QComboBox {{
    background: {SURFACE_ALT};
    border: 1px solid {BORDER};
    border-radius: 6px;
    padding: 7px 10px;
    selection-background-color: {ACCENT};
}}
QLineEdit:focus, QComboBox:focus {{ border: 1px solid {ACCENT}; }}
QLineEdit#UrlInput {{ font-size: 11pt; padding: 9px 12px; }}
QLineEdit:read-only {{ color: {TEXT_MUTED}; }}
QComboBox::drop-down {{ border: none; width: 28px; }}
QComboBox::down-arrow {{ image: url("{CHEVRON}"); width: 12px; height: 12px; }}
QComboBox QAbstractItemView {{
    background: {SURFACE_ALT};
    border: 1px solid {BORDER};
    selection-background-color: {ACCENT};
    outline: none;
    padding: 4px;
}}
QComboBox:disabled, QLineEdit:disabled {{ color: {TEXT_MUTED}; }}

QPushButton {{
    background: {SURFACE_ALT};
    border: 1px solid {BORDER};
    border-radius: 6px;
    padding: 7px 14px;
}}
QPushButton:hover {{ background: #343840; }}
QPushButton:pressed {{ background: #2a2d33; }}
QPushButton:disabled {{ color: #5d636e; border-color: #2e3137; }}
QPushButton#Primary {{
    background: {ACCENT};
    border: 1px solid {ACCENT};
    color: white;
    font-weight: 600;
    padding: 8px 18px;
}}
QPushButton#Primary:hover {{ background: {ACCENT_HOVER}; border-color: {ACCENT_HOVER}; }}
QPushButton#Primary:pressed {{ background: {ACCENT_PRESSED}; }}
QPushButton#Primary:disabled {{ background: #34405a; border-color: #34405a; color: #8d97ab; }}
QPushButton#Ghost {{ background: transparent; border: none; color: {TEXT_MUTED}; padding: 4px 8px; }}
QPushButton#Ghost:hover {{ color: {TEXT}; background: {SURFACE_ALT}; }}

QProgressBar {{
    background: {SURFACE_ALT};
    border: none;
    border-radius: 3px;
    max-height: 6px;
    min-height: 6px;
    text-align: center;
}}
QProgressBar::chunk {{ background: {ACCENT}; border-radius: 3px; }}
QProgressBar[state="done"]::chunk {{ background: {SUCCESS}; }}
QProgressBar[state="error"]::chunk {{ background: {DANGER}; }}

QScrollArea {{ background: transparent; border: none; }}
QScrollArea > QWidget > QWidget {{ background: transparent; }}
QScrollBar:vertical {{ background: transparent; width: 10px; margin: 0; }}
QScrollBar::handle:vertical {{ background: #3a3e46; border-radius: 4px; min-height: 30px; margin: 2px; }}
QScrollBar::add-line, QScrollBar::sub-line {{ height: 0; }}
QStatusBar {{ background: {BG}; color: {TEXT_MUTED}; border-top: 1px solid {BORDER}; padding-left: 20px; }}
QStatusBar QLabel {{ color: {TEXT_MUTED}; }}
QToolTip {{ background: {SURFACE_ALT}; color: {TEXT}; border: 1px solid {BORDER}; padding: 4px; }}
"""
