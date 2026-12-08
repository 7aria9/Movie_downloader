using System.IO.Compression;
using MovieDownloader.Core.Models;

namespace MovieDownloader.Core.Tools;

/// <summary>Installe ou met à jour yt-dlp dans le dossier utilisateur.</summary>
public static class ToolInstaller
{
    public static readonly Uri YtDlpWindowsUrl = new("https://github.com/yt-dlp/yt-dlp/releases/latest/download/yt-dlp.exe");

    public static async Task<string> InstallYtDlpAsync(HttpClient http, IProgress<DownloadProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(ToolLocator.UserToolsDirectory);
        var target = Path.Combine(ToolLocator.UserToolsDirectory, OperatingSystem.IsWindows() ? "yt-dlp.exe" : "yt-dlp");
        await HttpDownloader.DownloadToFileAsync(http, YtDlpWindowsUrl, target, progress, cancellationToken).ConfigureAwait(false);
        return target;
    }

    public static readonly Uri FfmpegWindowsUrl =
        new("https://github.com/yt-dlp/FFmpeg-Builds/releases/download/latest/ffmpeg-master-latest-win64-gpl.zip");

    /// <summary>Télécharge ffmpeg/ffprobe (build recommandé par yt-dlp) dans le dossier utilisateur.</summary>
    public static async Task<string> InstallFfmpegAsync(HttpClient http, IProgress<DownloadProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        var binDir = Path.Combine(ToolLocator.UserToolsDirectory, "ffmpeg", "bin");
        Directory.CreateDirectory(binDir);
        var zip = Path.Combine(ToolLocator.UserToolsDirectory, "ffmpeg.zip");
        await HttpDownloader.DownloadToFileAsync(http, FfmpegWindowsUrl, zip, progress, cancellationToken).ConfigureAwait(false);
        progress?.Report(DownloadProgress.Processing("Extraction de ffmpeg…"));
        try
        {
            using var archive = ZipFile.OpenRead(zip);
            foreach (var entry in archive.Entries)
            {
                if (entry.FullName.Contains("/bin/", StringComparison.OrdinalIgnoreCase) && entry.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    entry.ExtractToFile(Path.Combine(binDir, entry.Name), overwrite: true);
            }
        }
        catch (InvalidDataException ex)
        {
            throw new ProviderException("Archive ffmpeg invalide.", ex);
        }
        finally
        {
            HttpDownloader.TryDelete(zip);
        }
        return Path.Combine(binDir, "ffmpeg.exe");
    }

    /// <summary>Met yt-dlp à jour (les sites changent souvent, une version récente est essentielle).</summary>
    public static async Task<string> UpdateYtDlpAsync(string ytDlpPath, CancellationToken cancellationToken = default)
    {
        var result = await ProcessRunner.RunAsync(ytDlpPath, ["-U"], cancellationToken: cancellationToken).ConfigureAwait(false);
        var output = (result.StdOut + result.StdErr).Trim();
        if (result.ExitCode != 0)
            throw new ProviderException(output.Length > 0 ? output : "La mise à jour de yt-dlp a échoué.");
        return output.Split('\n').LastOrDefault()?.Trim() ?? "yt-dlp est à jour.";
    }
}
