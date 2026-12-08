namespace MovieDownloader.Core.Models;

public enum DownloadStage
{
    Downloading,
    Processing,
    Finished,
}

public sealed record DownloadProgress(
    DownloadStage Stage,
    long DownloadedBytes = 0,
    long? TotalBytes = null,
    double? Speed = null,
    TimeSpan? Eta = null,
    string Message = "")
{
    public double? Fraction => TotalBytes is > 0 ? Math.Clamp((double)DownloadedBytes / TotalBytes.Value, 0, 1) : null;

    public static DownloadProgress Processing(string message) => new(DownloadStage.Processing, Message: message);
    public static DownloadProgress Done() => new(DownloadStage.Finished, Message: "Terminé");
}
