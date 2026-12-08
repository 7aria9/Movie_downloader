namespace MovieDownloader.Core;

/// <summary>Erreur lisible par l'utilisateur, levée par une méthode de récupération.</summary>
public class ProviderException(string message, Exception? inner = null) : Exception(message, inner);
