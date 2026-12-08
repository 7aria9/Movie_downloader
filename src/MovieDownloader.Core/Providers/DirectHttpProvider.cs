using MovieDownloader.Core.Models;
using MovieDownloader.Core.Tools;

namespace MovieDownloader.Core.Providers;

/// <summary>Méthode de récupération pour les liens directs vers un fichier vidéo ou audio.</summary>
public sealed class DirectHttpProvider : IVideoProvider
{
    private static readonly string[] AudioExtensions = [".mp3", ".m4a", ".ogg", ".wav", ".opus"];
    private static readonly string[] MediaExtensions = [".mp4", ".mkv", ".webm", ".mov", ".m4v", ".avi", .. AudioExtensions];

    private readonly HttpClient _http;
    private readonly Func<string?> _ffmpegPath;

    public DirectHttpProvider(HttpClient? http = null, Func<string?>? ffmpegPath = null)
    {
        _http = http ?? new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        _ffmpegPath = ffmpegPath ?? (() => ToolLocator.Find(ToolLocator.Ffmpeg));
    }

    public string Id => "direct";
    public string Name => "Lien direct (HTTP)";
    public string Description => "Télécharge directement un fichier .mp4, .mkv, .webm… sans analyser de page.";
    public int Priority => 10;

    public ProviderAvailability CheckAvailability() => ProviderAvailability.Ok;

    public bool Supports(Uri url) =>
        MediaExtensions.Contains(Path.GetExtension(url.AbsolutePath), StringComparer.OrdinalIgnoreCase);

    private static string SourceExtension(Uri url) => Path.GetExtension(url.AbsolutePath).TrimStart('.').ToLowerInvariant();

    public async Task<VideoInfo> ExtractAsync(Uri url, CancellationToken cancellationToken = default)
    {
        long? size;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Head, url);
            request.Headers.UserAgent.ParseAdd(HttpDownloader.UserAgent);
            using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            size = response.Content.Headers.ContentLength;
        }
        catch (HttpRequestException ex)
        {
            throw new ProviderException($"Fichier inaccessible : {ex.Message}", ex);
        }

        var ext = SourceExtension(url);
        var isAudio = AudioExtensions.Contains("." + ext);
        var qualities = new List<QualityOption> { new("original", $"Originale ({ext.ToUpperInvariant()})", AudioOnly: isAudio, FileSize: size) };
        if (!isAudio && _ffmpegPath() is not null)
            qualities.Add(new QualityOption("audio", "Audio seulement (extrait)", AudioOnly: true));

        var name = Uri.UnescapeDataString(Path.GetFileNameWithoutExtension(url.AbsolutePath));
        return new VideoInfo
        {
            Url = url,
            Title = string.IsNullOrWhiteSpace(name) ? "video" : name,
            ProviderId = Id,
            Qualities = qualities,
            Site = url.Host,
        };
    }

    public IReadOnlyList<OutputFormat> GetOutputFormats(VideoInfo info)
    {
        if (_ffmpegPath() is not null) return OutputFormat.All;
        var ext = SourceExtension(info.Url);
        var same = OutputFormat.All.Where(f => f.Extension == ext).ToList();
        return same.Count > 0 ? same : [new OutputFormat(ext, $"{ext.ToUpperInvariant()} (d'origine)", ext, AudioExtensions.Contains("." + ext))];
    }

    public async Task<string> DownloadAsync(DownloadRequest request, IProgress<DownloadProgress> progress, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(request.OutputDirectory);
        var srcExt = SourceExtension(request.Info.Url);
        var outExt = request.Format.Extension;
        var baseName = SafeFileName(request.Info.Title);
        var final = Path.Combine(request.OutputDirectory, $"{baseName}.{outExt}");
        var source = srcExt == outExt ? final : Path.Combine(request.OutputDirectory, $"{baseName}.source.{srcExt}");

        await HttpDownloader.DownloadToFileAsync(_http, request.Info.Url, source, progress, cancellationToken).ConfigureAwait(false);

        if (source != final)
        {
            progress.Report(DownloadProgress.Processing("Conversion…"));
            try
            {
                await ConvertAsync(source, final, request.Format, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                HttpDownloader.TryDelete(source);
            }
        }
        progress.Report(DownloadProgress.Done());
        return final;
    }

    private async Task ConvertAsync(string source, string target, OutputFormat output, CancellationToken cancellationToken)
    {
        var ffmpeg = _ffmpegPath() ?? throw new ProviderException("ffmpeg est nécessaire pour changer de format.");
        string[] codec = output switch
        {
            { AudioOnly: true, Extension: "mp3" } => ["-vn", "-c:a", "libmp3lame", "-q:a", "2"],
            { AudioOnly: true } => ["-vn", "-c:a", "aac", "-b:a", "192k"],
            { Extension: "webm" } => ["-c:v", "libvpx-vp9", "-c:a", "libopus"],
            _ => ["-c", "copy"],
        };
        try
        {
            var result = await ProcessRunner.RunAsync(
                ffmpeg, ["-y", "-loglevel", "error", "-i", source, .. codec, target], cancellationToken: cancellationToken).ConfigureAwait(false);
            if (result.ExitCode != 0)
                throw new ProviderException($"Conversion impossible : {Tail(result.StdErr)}");
        }
        catch (OperationCanceledException)
        {
            HttpDownloader.TryDelete(target);
            throw;
        }
    }

    private static string Tail(string text) => text.Length <= 300 ? text.Trim() : text[^300..].Trim();

    internal static string SafeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars().Concat(['<', '>', ':', '"', '/', '\\', '|', '?', '*']).ToHashSet();
        var cleaned = new string(name.Select(c => invalid.Contains(c) || char.IsControl(c) ? '_' : c).ToArray()).Trim(' ', '.');
        if (cleaned.Length > 150) cleaned = cleaned[..150];
        return cleaned.Length > 0 ? cleaned : "video";
    }
}
