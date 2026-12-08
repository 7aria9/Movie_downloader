using System.Text.Json;
using MovieDownloader.Core.Models;
using MovieDownloader.Core.Providers;

namespace MovieDownloader.Core.Tests;

public class YtDlpProviderTests
{
    private static JsonElement Info() => JsonDocument.Parse("""
    {
      "title": "Ma vidéo", "duration": 125, "uploader": "Auteur", "extractor_key": "Youtube",
      "webpage_url": "https://www.youtube.com/watch?v=abc",
      "formats": [
        {"format_id": "140", "vcodec": "none", "acodec": "mp4a", "filesize": 3000000},
        {"format_id": "137", "vcodec": "avc1", "acodec": "none", "height": 1080, "filesize": 50000000},
        {"format_id": "136", "vcodec": "avc1", "acodec": "none", "height": 720, "filesize_approx": 20000000},
        {"format_id": "18", "vcodec": "avc1", "acodec": "mp4a", "height": 360},
        {"format_id": "sb", "vcodec": "none", "acodec": "none"}
      ],
      "thumbnails": [
        {"url": "https://i/small.jpg", "width": 120, "height": 90},
        {"url": "https://i/big.webp", "width": 1280, "height": 720},
        {"url": "https://i/big.jpg", "width": 1280, "height": 720}
      ]
    }
    """).RootElement;

    [Fact]
    public void QualitiesAreSortedWithBestAndAudio()
    {
        var q = YtDlpProvider.BuildQualities(Info());
        Assert.Equal(["Meilleure qualité disponible", "1080p (Full HD)", "720p (HD)", "360p", "Audio seulement"], q.Select(x => x.Label));
        Assert.Equal(53_000_000, q[1].FileSize);
        Assert.True(q[^1].AudioOnly);
    }

    [Fact]
    public void VideoInfoIsFilled()
    {
        var info = YtDlpProvider.ToVideoInfo(Info(), new Uri("https://youtu.be/abc"), "yt-dlp");
        Assert.Equal("Ma vidéo", info.Title);
        Assert.Equal(TimeSpan.FromSeconds(125), info.Duration);
        Assert.Equal("https://i/big.jpg", info.ThumbnailUrls[0].AbsoluteUri);
        Assert.Equal("www.youtube.com", info.Url.Host);
    }

    [Fact]
    public void PlaylistUsesFirstEntry()
    {
        var doc = JsonDocument.Parse("""{"_type":"playlist","entries":[{"title":"Premier","formats":[]}]}""").RootElement;
        Assert.Equal("Premier", YtDlpProvider.ToVideoInfo(doc, new Uri("https://x.y/p"), "yt-dlp").Title);
    }

    [Fact]
    public void FormatSelectorPrefersNativeContainers()
    {
        var q720 = new QualityOption("h720", "720p", 720);
        Assert.StartsWith("bestvideo[height<=720][ext=mp4]+bestaudio[ext=m4a]/", YtDlpProvider.BuildFormatSelector(q720, OutputFormat.Mp4, true));
        Assert.Equal("bestvideo[height<=720]+bestaudio/best[height<=720]/best", YtDlpProvider.BuildFormatSelector(q720, OutputFormat.Mkv, true));
        Assert.Contains("[ext=webm]", YtDlpProvider.BuildFormatSelector(q720, OutputFormat.Webm, true));
        Assert.Equal("best[height<=720]/best", YtDlpProvider.BuildFormatSelector(q720, OutputFormat.Mp4, false));
    }

    [Fact]
    public void AudioConversionArguments()
    {
        var audio = new QualityOption("audio", "Audio", AudioOnly: true);
        Assert.Equal("bestaudio/best", YtDlpProvider.BuildFormatSelector(audio, OutputFormat.Mp3, true));
        Assert.Equal(["-x", "--audio-format", "mp3", "--audio-quality", "0"], YtDlpProvider.BuildConversionArguments(audio, OutputFormat.Mp3, true));
        Assert.Equal(["--merge-output-format", "mkv", "--remux-video", "mkv"],
            YtDlpProvider.BuildConversionArguments(new QualityOption("best", "B"), OutputFormat.Mkv, true));
        Assert.Empty(YtDlpProvider.BuildConversionArguments(audio, OutputFormat.Mp3, false));
    }

    [Fact]
    public void ProgressLinesAreParsed()
    {
        var p = YtDlpProvider.ParseProgressLine("MDPROG|1048576|NA|4194304|524288.5|6|avc1");
        Assert.NotNull(p);
        Assert.Equal(0.25, p!.Fraction);
        Assert.Equal(TimeSpan.FromSeconds(6), p.Eta);
        Assert.Equal("Téléchargement (vidéo)", p.Message);

        var pp = YtDlpProvider.ParseProgressLine("MDPP|Merger|started");
        Assert.Equal(DownloadStage.Processing, pp!.Stage);
        Assert.Null(YtDlpProvider.ParseProgressLine("[download] 10%"));
    }

    [Fact]
    public void ErrorsAreCleaned()
    {
        Assert.Equal("Ce site n'est pas encore pris en charge par yt-dlp.", YtDlpProvider.CleanError("WARNING: x\nERROR: Unsupported URL: https://x"));
        Assert.Equal("Video unavailable", YtDlpProvider.CleanError("ERROR: Video unavailable\n"));
    }
}
