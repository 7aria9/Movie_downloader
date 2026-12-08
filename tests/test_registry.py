from pathlib import Path

import pytest

from movie_downloader.core import Provider, ProviderError, ProviderRegistry, QualityOption, VideoInfo
from movie_downloader.providers import default_registry


class FakeProvider(Provider):
    def __init__(self, pid, priority=0, fail=False, domain="example.com"):
        self.id, self.name, self.priority, self.fail, self.domain = pid, pid, priority, fail, domain

    def supports(self, url):
        return self.domain in url

    def extract(self, url):
        if self.fail:
            raise ProviderError("boom")
        return VideoInfo(url, "t", self.id, [QualityOption("q", "Q")])

    def download(self, request, on_progress, cancel):
        return Path("x")


def test_auto_mode_falls_back_to_next_candidate():
    reg = ProviderRegistry()
    reg.register(FakeProvider("first", priority=10, fail=True))
    reg.register(FakeProvider("second", priority=0))
    assert reg.extract("https://example.com/v").provider_id == "second"


def test_explicit_provider_is_used():
    reg = ProviderRegistry()
    reg.register(FakeProvider("a", priority=10))
    reg.register(FakeProvider("b"))
    assert reg.extract("https://example.com/v", "b").provider_id == "b"


def test_errors_are_aggregated():
    reg = ProviderRegistry()
    reg.register(FakeProvider("a", fail=True))
    with pytest.raises(ProviderError, match="a : boom"):
        reg.extract("https://example.com/v")


@pytest.mark.parametrize("url", ["", "ftp://x", "notaurl"])
def test_invalid_urls(url):
    with pytest.raises(ProviderError):
        ProviderRegistry().extract(url)


def test_duplicate_registration_rejected():
    reg = ProviderRegistry()
    reg.register(FakeProvider("a"))
    with pytest.raises(ValueError):
        reg.register(FakeProvider("a"))


def test_default_registry_routes_direct_links_first():
    reg = default_registry()
    assert [p.id for p in reg.candidates("https://cdn.example.com/film.mp4")] == ["direct", "yt-dlp"]
    assert [p.id for p in reg.candidates("https://www.youtube.com/watch?v=abc")] == ["yt-dlp"]
