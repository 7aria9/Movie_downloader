namespace MovieDownloader.Core.Models;

public sealed record DownloadRequest(VideoInfo Info, QualityOption Quality, OutputFormat Format, string OutputDirectory);
