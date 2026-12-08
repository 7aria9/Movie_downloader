using MovieDownloader.Core.Models;

namespace MovieDownloader.Core;

/// <summary>
/// Une méthode de récupération. Pour ajouter un site ou une technique (API dédiée, HLS,
/// navigateur piloté…), implémenter cette interface et l'enregistrer dans
/// <see cref="ProviderRegistry.CreateDefault"/>.
/// </summary>
public interface IVideoProvider
{
    /// <summary>Identifiant stable (enregistré dans les réglages).</summary>
    string Id { get; }

    /// <summary>Nom affiché dans l'interface.</summary>
    string Name { get; }

    /// <summary>Description courte (infobulle).</summary>
    string Description { get; }

    /// <summary>Plus la valeur est haute, plus la méthode est essayée tôt en mode Auto.</summary>
    int Priority { get; }

    /// <summary>Indique si la méthode est utilisable (outils présents…) et pourquoi sinon.</summary>
    ProviderAvailability CheckAvailability();

    /// <summary>Vrai si cette méthode peut tenter de traiter l'URL.</summary>
    bool Supports(Uri url);

    /// <summary>Analyse la page : titre, miniatures, qualités.</summary>
    Task<VideoInfo> ExtractAsync(Uri url, CancellationToken cancellationToken = default);

    /// <summary>Formats d'enregistrement proposés pour cette vidéo.</summary>
    IReadOnlyList<OutputFormat> GetOutputFormats(VideoInfo info);

    /// <summary>Télécharge la vidéo et renvoie le chemin du fichier final.</summary>
    Task<string> DownloadAsync(DownloadRequest request, IProgress<DownloadProgress> progress, CancellationToken cancellationToken = default);
}

public sealed record ProviderAvailability(bool IsAvailable, string Reason = "")
{
    public static readonly ProviderAvailability Ok = new(true);
    public static ProviderAvailability Missing(string reason) => new(false, reason);
}
