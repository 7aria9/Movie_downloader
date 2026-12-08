from movie_downloader.core import QualityOption
from movie_downloader.core.models import M4A, MKV, MP3, MP4, WEBM
from movie_downloader.providers.ytdlp_provider import (
    build_format_selector,
    build_postprocessors,
    build_qualities,
    build_thumbnails,
)

INFO = {
    "formats": [
        {"format_id": "140", "vcodec": "none", "acodec": "mp4a", "filesize": 3_000_000},
        {"format_id": "137", "vcodec": "avc1", "acodec": "none", "height": 1080, "filesize": 50_000_000},
        {"format_id": "136", "vcodec": "avc1", "acodec": "none", "height": 720, "filesize_approx": 20_000_000},
        {"format_id": "18", "vcodec": "avc1", "acodec": "mp4a", "height": 360},
        {"format_id": "sb", "vcodec": "none", "acodec": "none"},
    ],
    "thumbnails": [
        {"url": "https://i/small.jpg", "width": 120, "height": 90},
        {"url": "https://i/big.webp", "width": 1280, "height": 720},
        {"url": "https://i/big.jpg", "width": 1280, "height": 720},
    ],
}


def test_qualities_sorted_with_best_and_audio():
    labels = [q.label for q in build_qualities(INFO)]
    assert labels == ["Meilleure qualité disponible", "1080p (Full HD)", "720p (HD)", "360p", "Audio seulement"]
    q1080 = build_qualities(INFO)[1]
    assert q1080.height == 1080 and q1080.filesize == 53_000_000


def test_thumbnails_prefer_large_jpg():
    assert build_thumbnails(INFO)[0] == "https://i/big.jpg"


def test_format_selector_with_ffmpeg():
    q = QualityOption("h720", "720p", height=720)
    sel = build_format_selector(q, MP4, has_ffmpeg=True)
    assert sel.startswith("bestvideo[height<=720][ext=mp4]+bestaudio[ext=m4a]/")
    assert build_format_selector(q, MKV, True) == "bestvideo[height<=720]+bestaudio/best[height<=720]/best"
    assert "[ext=webm]" in build_format_selector(q, WEBM, True)


def test_format_selector_without_ffmpeg_avoids_merging():
    q = QualityOption("h720", "720p", height=720)
    assert build_format_selector(q, MP4, has_ffmpeg=False) == "best[height<=720]/best"


def test_audio_selection_and_postprocessors():
    audio = QualityOption("audio", "Audio", audio_only=True)
    assert build_format_selector(audio, MP3, True) == "bestaudio/best"
    assert build_postprocessors(MP3, audio)[0]["preferredcodec"] == "mp3"
    assert build_postprocessors(M4A, audio)[0]["preferredcodec"] == "m4a"
    best = QualityOption("best", "Best")
    assert build_postprocessors(MKV, best) == [{"key": "FFmpegVideoRemuxer", "preferedformat": "mkv"}]
