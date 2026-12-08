# Movie Downloader

Application de bureau Windows (C# / WPF), sobre et moderne, pour enregistrer en local une
vidéo à partir du lien de sa page de streaming.

- Coller (ou glisser) le lien d'une page, puis **Analyser**.
- L'application affiche la **miniature**, le **titre**, l'auteur, la durée et les
  **qualités disponibles** (avec la taille estimée).
- Choisir la qualité, le **format d'enregistrement** (MP4, MKV, WebM, MP3, M4A) et le dossier.
- **Télécharger** : chaque téléchargement apparaît dans la liste avec sa progression, sa
  vitesse et le temps restant ; il peut être annulé, et le fichier final affiché dans
  l'Explorateur.
- **Plusieurs téléchargements en même temps** (3 en parallèle, les suivants attendent leur
  tour). Collez plusieurs liens d'un coup (un par ligne ou séparés par des espaces) : chacun
  est analysé puis téléchargé en meilleure qualité, dans le dernier format choisi.

> Utilisez l'application uniquement pour des contenus que vous avez le droit
> d'enregistrer, dans le respect des conditions d'utilisation des sites.

## Utilisation

Windows 10 ou 11. Lancez `MovieDownloader.exe` (aucune installation de .NET nécessaire
pour la version publiée).

Au premier lancement, un bandeau propose d'installer automatiquement les deux outils
externes utilisés, dans `%LOCALAPPDATA%\MovieDownloader\tools` :

- **yt-dlp** : le moteur qui sait lire plus d'un millier de sites de streaming ;
- **ffmpeg** : nécessaire pour la haute qualité (audio et vidéo séparés) et les conversions.

Le bouton « Mettre à jour yt-dlp » (barre du bas) permet de suivre les changements des sites.

Les outils sont aussi trouvés s'ils sont dans un dossier `tools\` à côté de l'exécutable,
dans le dossier indiqué par la variable `MOVIE_DOWNLOADER_TOOLS`, ou dans le `PATH`.

## Télécharger

Chaque merge sur `main` publie automatiquement une
[release](https://github.com/7aria9/Movie_downloader/releases) avec `MovieDownloader.exe`
(version `0.1.<numéro de build>`).

## Compiler

Prérequis : [SDK .NET 8](https://dotnet.microsoft.com/download/dotnet/8.0) (ou Visual Studio 2022).

```powershell
dotnet run --project src\MovieDownloader.App          # lancer en développement
dotnet test                                           # tests
powershell -ExecutionPolicy Bypass -File scripts\publish.ps1   # exe autonome dans publish\
```

## Architecture

```
src/
├── MovieDownloader.Core/          # bibliothèque sans interface (testable partout)
│   ├── IVideoProvider.cs          # interface d'une méthode de récupération
│   ├── ProviderRegistry.cs        # registre + mode Auto avec repli
│   ├── Models/                    # VideoInfo, QualityOption, OutputFormat, DownloadProgress…
│   ├── Providers/
│   │   ├── YtDlpProvider.cs       # yt-dlp : plus d'un millier de sites
│   │   └── DirectHttpProvider.cs  # lien direct vers un fichier .mp4/.mkv/.webm…
│   └── Tools/                     # localisation/installation de yt-dlp et ffmpeg, processus, HTTP
└── MovieDownloader.App/           # interface WPF (MVVM, CommunityToolkit.Mvvm)
    ├── Views/MainWindow.xaml
    ├── ViewModels/
    ├── Services/
    └── Themes/Theme.xaml          # thème sombre inspiré de Windows 11
tests/MovieDownloader.Core.Tests/  # xUnit
```

Une **méthode de récupération** (`IVideoProvider`) sait, pour certaines URL :

1. `Supports(url)` : dire si elle peut tenter de traiter le lien ;
2. `ExtractAsync(url)` : analyser la page → `VideoInfo` (titre, miniatures, qualités) ;
3. `GetOutputFormats(info)` : les formats d'enregistrement possibles ;
4. `DownloadAsync(request, progress, cancellationToken)` : enregistrer la qualité et le
   format choisis, en signalant la progression et en respectant l'annulation.

En mode **Auto**, le registre essaie les méthodes compatibles par `Priority` décroissante et
passe à la suivante en cas d'échec. L'utilisateur peut aussi forcer une méthode dans la liste
déroulante à côté du bouton Analyser.

### Ajouter un site ou une méthode

```csharp
// src/MovieDownloader.Core/Providers/MonSiteProvider.cs
public sealed class MonSiteProvider : IVideoProvider
{
    public string Id => "mon-site";
    public string Name => "Mon site";
    public string Description => "Récupération via l'API de mon-site.example";
    public int Priority => 20; // essayé avant yt-dlp

    public ProviderAvailability CheckAvailability() => ProviderAvailability.Ok;
    public bool Supports(Uri url) => url.Host.EndsWith("mon-site.example");

    public async Task<VideoInfo> ExtractAsync(Uri url, CancellationToken ct = default) =>
        new VideoInfo { Url = url, Title = "…", ProviderId = Id,
                        Qualities = [new QualityOption("1080", "1080p", 1080)],
                        ThumbnailUrls = [/* … */], Raw = /* données privées */ null };

    public IReadOnlyList<OutputFormat> GetOutputFormats(VideoInfo info) => OutputFormat.All;

    public async Task<string> DownloadAsync(DownloadRequest request, IProgress<DownloadProgress> progress,
                                            CancellationToken ct = default)
    {
        // … progress.Report(...) régulièrement, respecter ct …
        return cheminDuFichier;
    }
}
```

Puis l'enregistrer dans `ProviderRegistry.CreateDefault`. L'interface n'a rien à modifier :
la méthode apparaît dans la liste et dans le mode Auto.

## Tests

Les tests d'intégration génèrent une petite vidéo avec ffmpeg, la servent en local et la
téléchargent avec chaque méthode dans chaque format (ignorés si ffmpeg ou yt-dlp sont absents).
