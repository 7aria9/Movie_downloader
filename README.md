# Movie Downloader

Application de bureau Windows, sobre et moderne, pour enregistrer en local une vidéo
à partir du lien de sa page de streaming.

- Coller (ou glisser) le lien d'une page, puis **Analyser**.
- L'application affiche la **miniature**, le **titre**, l'auteur, la durée et les
  **qualités disponibles**.
- Choisir la qualité, le **format d'enregistrement** (MP4, MKV, WebM, MP3, M4A) et le dossier.
- **Télécharger** : chaque téléchargement apparaît dans la liste avec sa progression,
  sa vitesse et le temps restant ; il peut être annulé, et le fichier final affiché
  dans l'Explorateur.

> Utilisez l'application uniquement pour des contenus que vous avez le droit
> d'enregistrer, dans le respect des conditions d'utilisation des sites.

## Lancer l'application

Prérequis : Windows 10/11, [Python 3.10+](https://www.python.org/downloads/) et, de
préférence, **ffmpeg** (fusion audio + vidéo en haute qualité et conversions) :

```powershell
winget install Gyan.FFmpeg
```

Puis double-cliquer sur `scripts\lancer.bat`, ou :

```powershell
py -3 -m venv .venv
.venv\Scripts\pip install -r requirements.txt
.venv\Scripts\python -m movie_downloader
```

Sans ffmpeg l'application fonctionne, mais seules les qualités déjà « tout-en-un »
sont récupérables et les conversions sont désactivées (la barre d'état l'indique).

### Créer un exécutable

```powershell
powershell -ExecutionPolicy Bypass -File scripts\build_windows.ps1
```

Le résultat est dans `dist\MovieDownloader\`. Pour embarquer ffmpeg, placez
`ffmpeg.exe` (et `ffprobe.exe`) dans un dossier `ffmpeg\` à la racine du dépôt avant
de lancer le script.

## Architecture

```
movie_downloader/
├── core/                 # indépendant de l'interface
│   ├── models.py         # VideoInfo, QualityOption, OutputFormat, DownloadProgress…
│   ├── provider.py       # interface Provider = une méthode de récupération
│   ├── registry.py       # registre + choix automatique avec repli
│   └── ffmpeg.py         # localisation de ffmpeg
├── providers/            # méthodes de récupération fournies
│   ├── ytdlp_provider.py # yt-dlp : plus d'un millier de sites
│   └── direct_http.py    # lien direct vers un fichier .mp4/.mkv/.webm…
└── ui/                   # interface PySide6 (Qt)
    ├── main_window.py
    ├── widgets.py
    ├── workers.py        # exécution en arrière-plan
    └── theme.py
```

Une **méthode de récupération** (`Provider`) sait, pour certaines URL :

1. `supports(url)` : dire si elle peut tenter de traiter le lien ;
2. `extract(url)` : analyser la page → `VideoInfo` (titre, miniatures, qualités) ;
3. `download(request, on_progress, cancel)` : enregistrer la qualité et le format
   choisis, en signalant la progression et en respectant l'annulation.

En mode **Auto**, le registre essaie les méthodes compatibles par `priority`
décroissante et passe à la suivante en cas d'échec. L'utilisateur peut aussi forcer
une méthode dans la liste déroulante à côté du bouton Analyser.

### Ajouter un site ou une méthode

```python
# movie_downloader/providers/mon_site.py
from movie_downloader.core import Provider, VideoInfo, QualityOption

class MonSiteProvider(Provider):
    id = "mon-site"
    name = "Mon site"
    description = "Récupération via l'API de mon-site.example"
    priority = 20  # essayé avant yt-dlp

    def supports(self, url):
        return "mon-site.example" in url

    def extract(self, url):
        ...
        return VideoInfo(url=url, title=..., provider_id=self.id,
                         qualities=[QualityOption("1080", "1080p", height=1080)],
                         thumbnail_urls=[...], raw=données_privées)

    def download(self, request, on_progress, cancel):
        ...  # appeler cancel.raise_if_cancelled() régulièrement
        return chemin_du_fichier
```

Puis l'enregistrer dans `default_registry()` (`movie_downloader/providers/__init__.py`).
L'interface n'a rien à modifier : la méthode apparaît dans la liste et dans le mode Auto.

## Tests

```bash
pip install pytest
python -m pytest
```

Les tests d'intégration génèrent une petite vidéo avec ffmpeg, la servent en local
et la téléchargent avec chaque méthode dans chaque format (ignorés sans ffmpeg).
