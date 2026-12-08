namespace MovieDownloader.App.ViewModels;

/// <summary>Entrée de la liste « Méthode » (null = Auto).</summary>
public sealed record ProviderChoice(string? Id, string Name, string Description, bool IsAvailable)
{
    public string Display => $"Méthode : {Name}";
}
