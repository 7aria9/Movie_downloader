namespace MovieDownloader.Core.Models;

/// <summary>
/// Une qualité récupérable pour une vidéo. <see cref="Id"/> est opaque pour l'interface :
/// seule la méthode de récupération qui l'a produite sait l'interpréter.
/// </summary>
public sealed record QualityOption(string Id, string Label, int? Height = null, bool AudioOnly = false, long? FileSize = null)
{
    public string Display => FileSize is > 0 ? $"{Label}  ·  ~{Format.Size(FileSize)}" : Label;

    public override string ToString() => Display;
}
