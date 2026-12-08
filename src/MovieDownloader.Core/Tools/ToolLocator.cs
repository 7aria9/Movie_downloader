namespace MovieDownloader.Core.Tools;

/// <summary>
/// Localise les outils externes (yt-dlp, ffmpeg). Ordre de recherche :
/// variable MOVIE_DOWNLOADER_TOOLS, dossier « tools » à côté de l'exécutable,
/// dossier de l'exécutable, %LOCALAPPDATA%\MovieDownloader\tools, puis le PATH.
/// </summary>
public static class ToolLocator
{
    public const string YtDlp = "yt-dlp";
    public const string Ffmpeg = "ffmpeg";

    /// <summary>Dossier où l'application installe elle-même les outils.</summary>
    public static string UserToolsDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MovieDownloader", "tools");

    private static string ExeName(string tool) => OperatingSystem.IsWindows() ? tool + ".exe" : tool;

    public static IEnumerable<string> SearchDirectories()
    {
        var env = Environment.GetEnvironmentVariable("MOVIE_DOWNLOADER_TOOLS");
        if (!string.IsNullOrWhiteSpace(env)) yield return env;
        var baseDir = AppContext.BaseDirectory;
        yield return Path.Combine(baseDir, "tools");
        yield return Path.Combine(baseDir, "tools", "ffmpeg", "bin");
        yield return baseDir;
        yield return UserToolsDirectory;
        yield return Path.Combine(UserToolsDirectory, "ffmpeg", "bin");
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
            if (!string.IsNullOrWhiteSpace(dir)) yield return dir.Trim('"');
    }

    public static string? Find(string tool)
    {
        var exe = ExeName(tool);
        foreach (var dir in SearchDirectories())
        {
            try
            {
                var candidate = Path.Combine(dir, exe);
                if (File.Exists(candidate)) return candidate;
            }
            catch (ArgumentException)
            {
                // Entrée du PATH invalide : on l'ignore.
            }
        }
        return null;
    }
}
