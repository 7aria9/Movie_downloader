namespace MovieDownloader.Core.Models;

/// <summary>Résultat de l'analyse d'une page.</summary>
public sealed class VideoInfo
{
    public required Uri Url { get; init; }
    public required string Title { get; init; }
    public required string ProviderId { get; init; }
    public required IReadOnlyList<QualityOption> Qualities { get; init; }
    public IReadOnlyList<Uri> ThumbnailUrls { get; init; } = [];
    public TimeSpan? Duration { get; init; }
    public string? Uploader { get; init; }
    public string? Site { get; init; }

    /// <summary>Données privées de la méthode de récupération (ex. JSON yt-dlp).</summary>
    public object? Raw { get; init; }
}
