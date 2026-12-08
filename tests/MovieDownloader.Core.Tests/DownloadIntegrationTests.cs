using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using MovieDownloader.Core.Models;
using MovieDownloader.Core.Providers;
using MovieDownloader.Core.Tools;

namespace MovieDownloader.Core.Tests;

/// <summary>Sert une petite vidéo générée par ffmpeg sur un serveur HTTP local.</summary>
public sealed class LocalVideoServer : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly string _dir = Directory.CreateTempSubdirectory("md-srv").FullName;
    public Uri? ClipUrl { get; }

    public LocalVideoServer()
    {
        var ffmpeg = ToolLocator.Find(ToolLocator.Ffmpeg);
        if (ffmpeg is null) return;
        var clip = Path.Combine(_dir, "clip.mp4");
        using (var p = Process.Start(ffmpeg, ["-loglevel", "error", "-f", "lavfi", "-i", "testsrc=duration=2:size=320x240:rate=25",
                   "-f", "lavfi", "-i", "sine=duration=2", "-c:v", "libx264", "-c:a", "aac", "-shortest", clip]))
            p.WaitForExit();

        var tcp = new TcpListener(IPAddress.Loopback, 0);
        tcp.Start();
        var port = ((IPEndPoint)tcp.LocalEndpoint).Port;
        tcp.Stop();
        _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        _listener.Start();
        _ = Task.Run(ServeAsync);
        ClipUrl = new Uri($"http://127.0.0.1:{port}/clip.mp4");
    }

    private async Task ServeAsync()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext ctx;
            try { ctx = await _listener.GetContextAsync(); } catch { return; }
            var path = Path.Combine(_dir, ctx.Request.Url!.AbsolutePath.TrimStart('/'));
            if (!File.Exists(path)) { ctx.Response.StatusCode = 404; ctx.Response.Close(); continue; }
            var bytes = await File.ReadAllBytesAsync(path);
            ctx.Response.ContentType = "video/mp4";
            ctx.Response.ContentLength64 = bytes.Length;
            if (ctx.Request.HttpMethod != "HEAD") await ctx.Response.OutputStream.WriteAsync(bytes);
            ctx.Response.Close();
        }
    }

    public void Dispose()
    {
        if (_listener.IsListening) _listener.Stop();
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }
}

public class DownloadIntegrationTests(LocalVideoServer server) : IClassFixture<LocalVideoServer>
{
    private sealed class Collector : IProgress<DownloadProgress>
    {
        public List<DownloadProgress> Events { get; } = [];
        public void Report(DownloadProgress value) { lock (Events) Events.Add(value); }
    }

    public static TheoryData<string, string> Cases()
    {
        var data = new TheoryData<string, string>();
        foreach (var provider in new[] { "direct", "yt-dlp" })
            foreach (var fmt in new[] { "mp4", "mkv", "mp3" })
                data.Add(provider, fmt);
        return data;
    }

    [SkippableTheory]
    [MemberData(nameof(Cases))]
    public async Task DownloadsAndConverts(string providerId, string formatId)
    {
        Skip.If(server.ClipUrl is null, "ffmpeg absent");
        Skip.If(providerId == "yt-dlp" && ToolLocator.Find(ToolLocator.YtDlp) is null, "yt-dlp absent");

        IVideoProvider provider = providerId == "direct" ? new DirectHttpProvider() : new YtDlpProvider();
        var format = OutputFormat.All.Single(f => f.Id == formatId);
        var info = await provider.ExtractAsync(server.ClipUrl!);
        Assert.False(string.IsNullOrWhiteSpace(info.Title));
        var quality = format.AudioOnly ? info.Qualities.First(q => q.AudioOnly) : info.Qualities[0];

        var outDir = Directory.CreateTempSubdirectory("md-out").FullName;
        var progress = new Collector();
        var path = await provider.DownloadAsync(new DownloadRequest(info, quality, format, outDir), progress);

        Assert.True(File.Exists(path));
        Assert.Equal("." + format.Extension, Path.GetExtension(path));
        Assert.True(new FileInfo(path).Length > 0);
        Assert.Equal(DownloadStage.Finished, progress.Events[^1].Stage);
        Directory.Delete(outDir, true);
    }

    [SkippableFact]
    public async Task CancellationRemovesPartialFile()
    {
        Skip.If(server.ClipUrl is null, "ffmpeg absent");
        var provider = new DirectHttpProvider();
        var info = await provider.ExtractAsync(server.ClipUrl!);
        var outDir = Directory.CreateTempSubdirectory("md-out").FullName;
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            provider.DownloadAsync(new DownloadRequest(info, info.Qualities[0], OutputFormat.Mp4, outDir), new Collector(), cts.Token));
        Assert.Empty(Directory.GetFiles(outDir));
    }
}
