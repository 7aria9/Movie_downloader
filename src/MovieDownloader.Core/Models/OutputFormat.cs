namespace MovieDownloader.Core.Models;

/// <summary>Format d'enregistrement proposé à l'utilisateur.</summary>
public sealed record OutputFormat(string Id, string Label, string Extension, bool AudioOnly = false)
{
    public static readonly OutputFormat Mp4 = new("mp4", "MP4 (vidéo, compatible partout)", "mp4");
    public static readonly OutputFormat Mkv = new("mkv", "MKV (vidéo, conteneur souple)", "mkv");
    public static readonly OutputFormat Webm = new("webm", "WebM (vidéo, VP9/AV1)", "webm");
    public static readonly OutputFormat Mp3 = new("mp3", "MP3 (audio seul)", "mp3", AudioOnly: true);
    public static readonly OutputFormat M4a = new("m4a", "M4A (audio seul, AAC)", "m4a", AudioOnly: true);

    public static IReadOnlyList<OutputFormat> Video { get; } = [Mp4, Mkv, Webm];
    public static IReadOnlyList<OutputFormat> Audio { get; } = [Mp3, M4a];
    public static IReadOnlyList<OutputFormat> All { get; } = [Mp4, Mkv, Webm, Mp3, M4a];

    public override string ToString() => Label;
}
