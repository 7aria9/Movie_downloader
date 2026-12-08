using MovieDownloader.Core;
using MovieDownloader.Core.Models;

namespace MovieDownloader.Core.Tests;

public class ProviderRegistryTests
{
    private sealed class FakeProvider(string id, int priority = 0, bool fail = false, bool available = true) : IVideoProvider
    {
        public string Id => id;
        public string Name => id;
        public string Description => "";
        public int Priority => priority;
        public ProviderAvailability CheckAvailability() => available ? ProviderAvailability.Ok : ProviderAvailability.Missing("absent");
        public bool Supports(Uri url) => url.Host == "example.com";
        public Task<VideoInfo> ExtractAsync(Uri url, CancellationToken ct = default) =>
            fail ? throw new ProviderException("boom")
                 : Task.FromResult(new VideoInfo { Url = url, Title = "t", ProviderId = id, Qualities = [new("q", "Q")] });
        public IReadOnlyList<OutputFormat> GetOutputFormats(VideoInfo info) => OutputFormat.All;
        public Task<string> DownloadAsync(DownloadRequest r, IProgress<DownloadProgress> p, CancellationToken ct = default) => Task.FromResult("x");
    }

    [Fact]
    public async Task AutoModeFallsBackToNextCandidate()
    {
        var reg = new ProviderRegistry();
        reg.Register(new FakeProvider("first", priority: 10, fail: true));
        reg.Register(new FakeProvider("second"));
        Assert.Equal("second", (await reg.ExtractAsync("https://example.com/v")).ProviderId);
    }

    [Fact]
    public async Task ExplicitProviderIsUsed()
    {
        var reg = new ProviderRegistry();
        reg.Register(new FakeProvider("a", priority: 10));
        reg.Register(new FakeProvider("b"));
        Assert.Equal("b", (await reg.ExtractAsync("https://example.com/v", "b")).ProviderId);
    }

    [Fact]
    public async Task UnavailableProvidersAreSkipped()
    {
        var reg = new ProviderRegistry();
        reg.Register(new FakeProvider("off", priority: 10, available: false));
        reg.Register(new FakeProvider("on"));
        Assert.Equal("on", (await reg.ExtractAsync("https://example.com/v")).ProviderId);
    }

    [Fact]
    public async Task ErrorsAreAggregated()
    {
        var reg = new ProviderRegistry();
        reg.Register(new FakeProvider("a", fail: true));
        reg.Register(new FakeProvider("b", fail: true));
        var ex = await Assert.ThrowsAsync<ProviderException>(() => reg.ExtractAsync("https://example.com/v"));
        Assert.Contains("a : boom", ex.Message);
        Assert.Contains("b : boom", ex.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("ftp://x/y")]
    [InlineData("pas un lien")]
    public async Task InvalidUrlsAreRejected(string url) =>
        await Assert.ThrowsAsync<ProviderException>(() => new ProviderRegistry().ExtractAsync(url));

    [Fact]
    public void DuplicateRegistrationIsRejected()
    {
        var reg = new ProviderRegistry();
        reg.Register(new FakeProvider("a"));
        Assert.Throws<InvalidOperationException>(() => reg.Register(new FakeProvider("a")));
    }

    [Fact]
    public void DefaultRegistryRoutesDirectLinksFirst()
    {
        var reg = ProviderRegistry.CreateDefault();
        var direct = reg.All.Where(p => p.Supports(new Uri("https://cdn.example.com/film.mp4"))).Select(p => p.Id);
        Assert.Equal(["direct", "yt-dlp"], direct);
        Assert.Equal(["yt-dlp"], reg.All.Where(p => p.Supports(new Uri("https://www.youtube.com/watch?v=abc"))).Select(p => p.Id));
    }
}

public class UrlTextTests
{
    [Fact]
    public void ExtractsSeveralLinks()
    {
        var text = "https://a.example/v1\r\n  https://b.example/watch?v=2,\nvoir aussi (https://c.example/x). https://a.example/v1";
        Assert.Equal(["https://a.example/v1", "https://b.example/watch?v=2", "https://c.example/x"], UrlText.Extract(text));
    }

    [Fact]
    public void NoLinks() => Assert.Empty(UrlText.Extract("pas de lien ici"));
}
