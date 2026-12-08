using System.IO;
using System.Net.Http;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MovieDownloader.Core.Tools;

namespace MovieDownloader.App.Services;

public static class ImageLoader
{
    /// <summary>Charge la première miniature décodable parmi <paramref name="urls"/>.</summary>
    public static async Task<ImageSource?> LoadAsync(HttpClient http, IEnumerable<Uri> urls, CancellationToken cancellationToken)
    {
        foreach (var url in urls)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.UserAgent.ParseAdd(HttpDownloader.UserAgent);
                using var response = await http.SendAsync(request, cancellationToken);
                if (!response.IsSuccessStatusCode) continue;
                var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.DecodePixelWidth = 640;
                image.StreamSource = new MemoryStream(bytes);
                image.EndInit();
                image.Freeze();
                return image;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                // Format non décodable (ex. WebP sans codec) ou réseau : on essaie la suivante.
            }
        }
        return null;
    }
}
