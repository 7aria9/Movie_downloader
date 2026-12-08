"""Localisation de ffmpeg (nécessaire pour fusionner audio/vidéo et convertir)."""

from __future__ import annotations

import os
import shutil
import sys
from functools import lru_cache
from pathlib import Path

_EXE = "ffmpeg.exe" if os.name == "nt" else "ffmpeg"


def _search_dirs() -> list[Path]:
    dirs: list[Path] = []
    env = os.environ.get("MOVIE_DOWNLOADER_FFMPEG")
    if env:
        p = Path(env)
        dirs.append(p.parent if p.is_file() else p)
    bundle = getattr(sys, "_MEIPASS", None)  # exécutable PyInstaller
    if bundle:
        dirs += [Path(bundle), Path(bundle) / "ffmpeg"]
    exe_dir = Path(sys.executable).resolve().parent
    project_dir = Path(__file__).resolve().parents[2]
    for base in (exe_dir, project_dir):
        dirs += [base / "ffmpeg", base / "ffmpeg" / "bin", base]
    return dirs


@lru_cache(maxsize=1)
def find_ffmpeg() -> Path | None:
    for d in _search_dirs():
        candidate = d / _EXE
        if candidate.is_file():
            return candidate
    found = shutil.which("ffmpeg")
    return Path(found) if found else None
