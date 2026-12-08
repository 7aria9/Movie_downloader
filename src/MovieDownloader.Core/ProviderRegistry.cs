using MovieDownloader.Core.Models;
using MovieDownloader.Core.Providers;

namespace MovieDownloader.Core;

/// <summary>Registre des méthodes de récupération et sélection automatique avec repli.</summary>
public sealed class ProviderRegistry
{
    private readonly Dictionary<string, IVideoProvider> _providers = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Registre fourni avec l'application. Ajoutez ici les nouvelles méthodes.</summary>
    public static ProviderRegistry CreateDefault(HttpClient? http = null)
    {
        var registry = new ProviderRegistry();
        registry.Register(new DirectHttpProvider(http));
        registry.Register(new YtDlpProvider());
        return registry;
    }

    public void Register(IVideoProvider provider)
    {
        if (string.IsNullOrWhiteSpace(provider.Id))
            throw new ArgumentException("Une méthode de récupération doit avoir un identifiant.", nameof(provider));
        if (!_providers.TryAdd(provider.Id, provider))
            throw new InvalidOperationException($"Méthode déjà enregistrée : {provider.Id}");
    }

    public IVideoProvider Get(string id) =>
        _providers.TryGetValue(id, out var p) ? p : throw new ProviderException($"Méthode de récupération inconnue : {id}");

    /// <summary>Toutes les méthodes, par priorité décroissante.</summary>
    public IReadOnlyList<IVideoProvider> All =>
        _providers.Values.OrderByDescending(p => p.Priority).ThenBy(p => p.Name).ToList();

    /// <summary>Méthodes disponibles capables de traiter l'URL, par priorité décroissante.</summary>
    public IReadOnlyList<IVideoProvider> Candidates(Uri url) =>
        All.Where(p => p.CheckAvailability().IsAvailable && p.Supports(url)).ToList();

    public static Uri ParseUrl(string? text)
    {
        text = text?.Trim();
        if (string.IsNullOrEmpty(text))
            throw new ProviderException("Collez d'abord le lien d'une page vidéo.");
        if (!Uri.TryCreate(text, UriKind.Absolute, out var url) || (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps))
            throw new ProviderException("Le lien doit commencer par http:// ou https://");
        return url;
    }

    /// <summary>
    /// Analyse l'URL. Avec <paramref name="providerId"/>, seule cette méthode est utilisée ;
    /// sinon (mode Auto) chaque méthode candidate est essayée jusqu'à ce que l'une réussisse.
    /// </summary>
    public async Task<VideoInfo> ExtractAsync(string urlText, string? providerId = null, CancellationToken cancellationToken = default)
    {
        var url = ParseUrl(urlText);

        if (!string.IsNullOrEmpty(providerId))
        {
            var provider = Get(providerId);
            var availability = provider.CheckAvailability();
            if (!availability.IsAvailable)
                throw new ProviderException($"{provider.Name} n'est pas disponible : {availability.Reason}");
            return await provider.ExtractAsync(url, cancellationToken).ConfigureAwait(false);
        }

        var candidates = Candidates(url);
        if (candidates.Count == 0)
        {
            var missing = All.Select(p => (p, a: p.CheckAvailability())).Where(x => !x.a.IsAvailable).ToList();
            var hint = missing.Count > 0 ? "\n" + string.Join("\n", missing.Select(x => $"{x.p.Name} : {x.a.Reason}")) : "";
            throw new ProviderException("Aucune méthode de récupération disponible ne prend en charge ce lien." + hint);
        }

        var errors = new List<string>();
        foreach (var provider in candidates)
        {
            try
            {
                return await provider.ExtractAsync(url, cancellationToken).ConfigureAwait(false);
            }
            catch (ProviderException ex)
            {
                errors.Add($"{provider.Name} : {ex.Message}");
            }
        }
        throw new ProviderException(errors.Count == 1
            ? errors[0]
            : "Aucune méthode n'a pu analyser ce lien.\n" + string.Join("\n", errors));
    }
}
