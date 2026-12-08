"""Téléchargements réels depuis un serveur HTTP local (nécessite ffmpeg)."""

import functools
import http.server
import subprocess
import threading

import pytest

from movie_downloader.core import CancelToken, DownloadCancelled, DownloadRequest
from movie_downloader.core.ffmpeg import find_ffmpeg
from movie_downloader.core.models import MKV, MP3, MP4
from movie_downloader.providers import DirectHttpProvider, YtDlpProvider

pytestmark = pytest.mark.skipif(find_ffmpeg() is None, reason="ffmpeg absent")


@pytest.fixture(scope="module")
def server(tmp_path_factory):
    root = tmp_path_factory.mktemp("srv")
    subprocess.run(
        [str(find_ffmpeg()), "-loglevel", "error", "-f", "lavfi", "-i", "testsrc=duration=2:size=320x240:rate=25",
         "-f", "lavfi", "-i", "sine=duration=2", "-c:v", "libx264", "-c:a", "aac", "-shortest",
         str(root / "clip.mp4")],
        check=True,
    )
    handler = functools.partial(http.server.SimpleHTTPRequestHandler, directory=str(root))
    httpd = http.server.ThreadingHTTPServer(("127.0.0.1", 0), handler)
    threading.Thread(target=httpd.serve_forever, daemon=True).start()
    yield f"http://127.0.0.1:{httpd.server_address[1]}/clip.mp4"
    httpd.shutdown()


@pytest.mark.parametrize("provider_cls", [DirectHttpProvider, YtDlpProvider])
@pytest.mark.parametrize("fmt", [MP4, MKV, MP3])
def test_download_and_convert(server, tmp_path, provider_cls, fmt):
    provider = provider_cls()
    info = provider.extract(server)
    assert info.title
    quality = next(q for q in info.qualities if q.audio_only) if fmt.audio_only else info.qualities[0]
    events = []
    path = provider.download(DownloadRequest(info, quality, fmt, tmp_path), events.append, CancelToken())
    assert path.exists() and path.suffix == f".{fmt.extension}" and path.stat().st_size > 0
    assert events[-1].status == "finished"


def test_cancel(server, tmp_path):
    token = CancelToken()
    token.cancel()
    provider = DirectHttpProvider()
    info = provider.extract(server)
    with pytest.raises(DownloadCancelled):
        provider.download(DownloadRequest(info, info.qualities[0], MP4, tmp_path), lambda p: None, token)
    assert not list(tmp_path.iterdir())
