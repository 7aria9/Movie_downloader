using System.Text.RegularExpressions;

namespace MovieDownloader.Core;

public static partial class UrlText
{
    [GeneratedRegex(@"https?://[^\s""'<>]+", RegexOptions.IgnoreCase)]
    private static partial Regex UrlPattern();

    /// <summary>Extrait les liens http(s) distincts d'un texte (séparés par espaces ou retours à la ligne).</summary>
    public static IReadOnlyList<string> Extract(string? text) =>
        string.IsNullOrWhiteSpace(text)
            ? []
            : UrlPattern().Matches(text)
                .Select(m => m.Value.TrimEnd('.', ',', ';', ')'))
                .Distinct(StringComparer.Ordinal)
                .ToList();
}
