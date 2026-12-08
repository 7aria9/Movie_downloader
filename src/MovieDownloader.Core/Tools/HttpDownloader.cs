using System.Diagnostics;
using MovieDownloader.Core.Models;

namespace MovieDownloader.Core.Tools;

public static class HttpDownloader
{
    public const string UserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36";

    /// <summary>Télécharge <paramref name="url"/> dans <paramref name="target"/> via un fichier .part.</summary>
    public static async Task DownloadToFileAsync(
        HttpClient http, Uri url, string target, IProgress<DownloadProgress>? progress, CancellationToken cancellationToken)
    {
        var part = target + ".part";
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.UserAgent.ParseAdd(UserAgent);
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength;

            await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
            await using (var file = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true))
            {
                var buffer = new byte[1 << 18];
                long done = 0;
                var clock = Stopwatch.StartNew();
                var lastReport = TimeSpan.Zero;
                int read;
                while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    await file.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    done += read;
                    if (progress is not null && (clock.Elapsed - lastReport).TotalMilliseconds >= 150)
                    {
                        lastReport = clock.Elapsed;
                        var speed = done / Math.Max(clock.Elapsed.TotalSeconds, 0.001);
                        TimeSpan? eta = total is > 0 && speed > 0 ? TimeSpan.FromSeconds((total.Value - done) / speed) : null;
                        progress.Report(new DownloadProgress(DownloadStage.Downloading, done, total, speed, eta, "Téléchargement"));
                    }
                }
                progress?.Report(new DownloadProgress(DownloadStage.Downloading, done, total ?? done, null, TimeSpan.Zero, "Téléchargement"));
            }
            File.Move(part, target, overwrite: true);
        }
        catch (OperationCanceledException)
        {
            TryDelete(part);
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            TryDelete(part);
            throw new ProviderException($"Échec du téléchargement : {ex.Message}", ex);
        }
    }

    internal static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
