using System.Globalization;
using System.Text.Json;
using MovieDownloader.Core.Models;
using MovieDownloader.Core.Tools;

namespace MovieDownloader.Core.Providers;

/// <summary>Méthode de récupération basée sur yt-dlp (plus d'un millier de sites).</summary>
public sealed class YtDlpProvider : IVideoProvider
{
    public const string BestId = "best";
    public const string AudioId = "audio";
    private const string ProgressPrefix = "MDPROG|";
    private const string PostProcessPrefix = "MDPP|";
    private const string FilePrefix = "MDFILE|";

    private readonly Func<string?> _ytDlpPath;
    private readonly Func<string?> _ffmpegPath;

    public YtDlpProvider(Func<string?>? ytDlpPath = null, Func<string?>? ffmpegPath = null)
    {
        _ytDlpPath = ytDlpPath ?? (() => ToolLocator.Find(ToolLocator.YtDlp));
        _ffmpegPath = ffmpegPath ?? (() => ToolLocator.Find(ToolLocator.Ffmpeg));
    }

    public string Id => "yt-dlp";
    public string Name => "yt-dlp";
    public string Description => "Moteur générique compatible avec plus d'un millier de sites de streaming.";
    public int Priority => 0;

    public ProviderAvailability CheckAvailability() =>
        _ytDlpPath() is null ? ProviderAvailability.Missing("yt-dlp.exe est introuvable") : ProviderAvailability.Ok;

    public bool Supports(Uri url) => url.Scheme is "http" or "https";

    private string RequireYtDlp() => _ytDlpPath() ?? throw new ProviderException("yt-dlp.exe est introuvable.");

    private List<string> BaseArguments()
    {
        var args = new List<string> { "--no-playlist", "--no-warnings", "--encoding", "utf-8" };
        if (_ffmpegPath() is { } ffmpeg) args.AddRange(["--ffmpeg-location", ffmpeg]);
        return args;
    }

    public async Task<VideoInfo> ExtractAsync(Uri url, CancellationToken cancellationToken = default)
    {
        var args = BaseArguments();
        args.AddRange(["-J", "--", url.AbsoluteUri]);
        var result = await ProcessRunner.RunAsync(RequireYtDlp(), args, cancellationToken: cancellationToken).ConfigureAwait(false);
        if (result.ExitCode != 0)
            throw new ProviderException(CleanError(result.StdErr));

        JsonElement info;
        try
        {
            using var doc = JsonDocument.Parse(result.StdOut);
            info = doc.RootElement.Clone();
        }
        catch (JsonException ex)
        {
            throw new ProviderException("Réponse de yt-dlp illisible.", ex);
        }
        return ToVideoInfo(info, url, Id);
    }

    internal static VideoInfo ToVideoInfo(JsonElement info, Uri url, string providerId)
    {
        if (Str(info, "_type") == "playlist")
        {
            var first = info.TryGetProperty("entries", out var entries) && entries.ValueKind == JsonValueKind.Array
                ? entries.EnumerateArray().FirstOrDefault(e => e.ValueKind == JsonValueKind.Object)
                : default;
            if (first.ValueKind != JsonValueKind.Object)
                throw new ProviderException("Cette page ne contient aucune vidéo.");
            info = first;
        }

        var duration = Num(info, "duration");
        return new VideoInfo
        {
            Url = Uri.TryCreate(Str(info, "webpage_url"), UriKind.Absolute, out var page) ? page : url,
            Title = Str(info, "title") ?? "Sans titre",
            ProviderId = providerId,
            Qualities = BuildQualities(info),
            ThumbnailUrls = BuildThumbnails(info),
            Duration = duration is > 0 ? TimeSpan.FromSeconds(duration.Value) : null,
            Uploader = Str(info, "uploader") ?? Str(info, "channel"),
            Site = Str(info, "extractor_key") ?? url.Host,
            Raw = info,
        };
    }

    private static readonly Dictionary<int, string> HeightNames = new()
    {
        [4320] = "8K", [2160] = "4K", [1440] = "QHD", [1080] = "Full HD", [720] = "HD",
    };

    internal static IReadOnlyList<QualityOption> BuildQualities(JsonElement info)
    {
        var formats = info.TryGetProperty("formats", out var f) && f.ValueKind == JsonValueKind.Array
            ? f.EnumerateArray().ToList()
            : [];

        static bool HasCodec(JsonElement fmt, string key) => Str(fmt, key) is { } c && c != "none";
        static long? Size(JsonElement fmt) => (long?)(Num(fmt, "filesize") ?? Num(fmt, "filesize_approx"));

        var audios = formats.Where(x => HasCodec(x, "acodec") && Str(x, "vcodec") == "none").ToList();
        var bestAudio = audios.Select(Size).Max() ?? 0;

        var byHeight = new SortedDictionary<int, long?>(Comparer<int>.Create((a, b) => b.CompareTo(a)));
        foreach (var fmt in formats.Where(x => HasCodec(x, "vcodec") && Num(x, "height") is > 0))
        {
            var h = (int)Num(fmt, "height")!.Value;
            var size = Size(fmt);
            if (size is > 0 && Str(fmt, "acodec") == "none") size += bestAudio;
            byHeight.TryGetValue(h, out var current);
            byHeight[h] = (current, size) switch
            {
                (null, var s) => s,
                (var c, null) => c,
                var (c, s) => Math.Max(c!.Value, s!.Value),
            };
        }

        var qualities = new List<QualityOption> { new(BestId, "Meilleure qualité disponible") };
        foreach (var (h, size) in byHeight)
            qualities.Add(new QualityOption($"h{h}", HeightNames.TryGetValue(h, out var n) ? $"{h}p ({n})" : $"{h}p", h, FileSize: size));

        // acodec absent = inconnu : on suppose qu'il y a de l'audio.
        var hasAudio = formats.Count == 0 || formats.Any(x => Str(x, "acodec") != "none");
        if (hasAudio)
            qualities.Add(new QualityOption(AudioId, "Audio seulement", AudioOnly: true, FileSize: bestAudio > 0 ? bestAudio : null));
        return qualities;
    }

    internal static IReadOnlyList<Uri> BuildThumbnails(JsonElement info)
    {
        var list = new List<(Uri url, double pref, int friendly, double area)>();
        if (info.TryGetProperty("thumbnails", out var thumbs) && thumbs.ValueKind == JsonValueKind.Array)
        {
            foreach (var t in thumbs.EnumerateArray())
            {
                if (!Uri.TryCreate(Str(t, "url"), UriKind.Absolute, out var u)) continue;
                var path = u.AbsolutePath.ToLowerInvariant();
                // WPF lit nativement JPEG/PNG ; le WebP dépend d'un codec Windows.
                var friendly = path.EndsWith(".jpg") || path.EndsWith(".jpeg") || path.EndsWith(".png") ? 1 : 0;
                list.Add((u, Num(t, "preference") ?? 0, friendly, (Num(t, "width") ?? 0) * (Num(t, "height") ?? 0)));
            }
        }
        var urls = list.OrderByDescending(x => x.friendly).ThenByDescending(x => x.pref).ThenByDescending(x => x.area)
            .Select(x => x.url).ToList();
        if (Uri.TryCreate(Str(info, "thumbnail"), UriKind.Absolute, out var main) && !urls.Contains(main))
            urls.Add(main);
        return urls.Take(5).ToList();
    }

    /// <summary>Chaîne de sélection de formats yt-dlp pour une qualité et un format de sortie.</summary>
    internal static string BuildFormatSelector(QualityOption quality, OutputFormat output, bool hasFfmpeg)
    {
        if (output.AudioOnly || quality.AudioOnly) return "bestaudio/best";
        var h = quality.Height is { } height ? $"[height<={height}]" : "";
        if (!hasFfmpeg) return $"best{h}/best"; // Sans ffmpeg, impossible de fusionner audio + vidéo.
        var preferred = output.Extension switch
        {
            "mp4" => $"bestvideo{h}[ext=mp4]+bestaudio[ext=m4a]/",
            "webm" => $"bestvideo{h}[ext=webm]+bestaudio[ext=webm]/",
            _ => "",
        };
        return $"{preferred}bestvideo{h}+bestaudio/best{h}/best";
    }

    internal static List<string> BuildConversionArguments(QualityOption quality, OutputFormat output, bool hasFfmpeg)
    {
        if (!hasFfmpeg) return [];
        if (output.AudioOnly || quality.AudioOnly)
        {
            var codec = output.AudioOnly ? output.Extension : "m4a";
            return ["-x", "--audio-format", codec, "--audio-quality", "0"];
        }
        return output.Extension == "webm"
            ? ["--merge-output-format", "webm", "--recode-video", "webm"]
            : ["--merge-output-format", output.Extension, "--remux-video", output.Extension];
    }

    public IReadOnlyList<OutputFormat> GetOutputFormats(VideoInfo info) =>
        _ffmpegPath() is not null ? OutputFormat.All : [OutputFormat.Mp4, OutputFormat.M4a];

    public async Task<string> DownloadAsync(DownloadRequest request, IProgress<DownloadProgress> progress, CancellationToken cancellationToken = default)
    {
        var hasFfmpeg = _ffmpegPath() is not null;
        Directory.CreateDirectory(request.OutputDirectory);

        var args = BaseArguments();
        args.AddRange([
            "-f", BuildFormatSelector(request.Quality, request.Format, hasFfmpeg),
            "-o", Path.Combine(request.OutputDirectory, "%(title).150B [%(id)s].%(ext)s"),
            "--windows-filenames",
            "--newline", "--progress", "--no-simulate",
            "--progress-template", "download:" + ProgressPrefix +
                "%(progress.downloaded_bytes)s|%(progress.total_bytes)s|%(progress.total_bytes_estimate)s|%(progress.speed)s|%(progress.eta)s|%(info.vcodec)s",
            "--progress-template", "postprocess:" + PostProcessPrefix + "%(progress.postprocessor)s|%(progress.status)s",
            "--print", "after_move:" + FilePrefix + "%(filepath)s",
        ]);
        args.AddRange(BuildConversionArguments(request.Quality, request.Format, hasFfmpeg));
        args.AddRange(["--", request.Info.Url.AbsoluteUri]);

        string? finalPath = null;
        void OnLine(string line)
        {
            if (ParseProgressLine(line) is { } p) progress.Report(p);
            else if (line.StartsWith(FilePrefix, StringComparison.Ordinal)) finalPath = line[FilePrefix.Length..].Trim();
        }

        var result = await ProcessRunner.RunAsync(RequireYtDlp(), args, OnLine, OnLine, cancellationToken).ConfigureAwait(false);
        if (result.ExitCode != 0)
            throw new ProviderException(CleanError(result.StdErr));
        if (string.IsNullOrEmpty(finalPath) || !File.Exists(finalPath))
            throw new ProviderException("Le téléchargement s'est terminé sans fichier.");
        progress.Report(DownloadProgress.Done());
        return finalPath;
    }

    private static readonly Dictionary<string, string> PostProcessorLabels = new()
    {
        ["Merger"] = "Assemblage audio + vidéo…",
        ["ExtractAudio"] = "Extraction de l'audio…",
        ["VideoConvertor"] = "Conversion…",
        ["VideoRemuxer"] = "Mise au format…",
    };

    internal static DownloadProgress? ParseProgressLine(string line)
    {
        if (line.StartsWith(ProgressPrefix, StringComparison.Ordinal))
        {
            var p = line[ProgressPrefix.Length..].Split('|');
            if (p.Length < 6) return null;
            var downloaded = (long)(ParseNumber(p[0]) ?? 0);
            var total = ParseNumber(p[1]) ?? ParseNumber(p[2]);
            var eta = ParseNumber(p[4]);
            var kind = p[5] is "none" ? "audio" : "vidéo";
            return new DownloadProgress(
                DownloadStage.Downloading, downloaded, total is > 0 ? (long)total : null, ParseNumber(p[3]),
                eta is null ? null : TimeSpan.FromSeconds(eta.Value), $"Téléchargement ({kind})");
        }
        if (line.StartsWith(PostProcessPrefix, StringComparison.Ordinal))
        {
            var p = line[PostProcessPrefix.Length..].Split('|');
            if (p.Length < 2 || p[1] != "started") return null;
            var key = p[0].Replace("FFmpeg", "", StringComparison.Ordinal);
            return PostProcessorLabels.TryGetValue(key, out var label) ? DownloadProgress.Processing(label) : null;
        }
        return null;
    }

    private static double? ParseNumber(string s) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;

    internal static string CleanError(string stderr)
    {
        var errors = stderr.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("ERROR:", StringComparison.Ordinal)).ToList();
        var msg = errors.Count > 0 ? errors[^1]["ERROR:".Length..].Trim() : stderr.Trim();
        if (msg.Contains("Unsupported URL", StringComparison.OrdinalIgnoreCase))
            return "Ce site n'est pas encore pris en charge par yt-dlp.";
        return msg.Length > 0 ? msg : "Erreur inconnue de yt-dlp.";
    }

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static double? Num(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;
}
