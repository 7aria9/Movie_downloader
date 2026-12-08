using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using MovieDownloader.App.Services;
using MovieDownloader.Core;
using MovieDownloader.Core.Models;
using MovieDownloader.Core.Tools;

namespace MovieDownloader.App.ViewModels;

public enum PreviewState
{
    Empty,
    Loading,
    Ready,
    Error,
}

public sealed partial class MainViewModel : ObservableObject
{
    private const string EmptyText = "Aucune vidéo pour l'instant. Collez un lien ci-dessus ou glissez-le dans la fenêtre.";

    private readonly ProviderRegistry _registry;
    private readonly HttpClient _http;
    private readonly AppSettings _settings;
    private CancellationTokenSource? _analysisCts;
    private VideoInfo? _info;

    public MainViewModel(ProviderRegistry registry, HttpClient http)
    {
        _registry = registry;
        _http = http;
        _settings = SettingsService.Load();
        _outputFolder = string.IsNullOrWhiteSpace(_settings.OutputFolder) ? SettingsService.DefaultOutputFolder() : _settings.OutputFolder;
        RefreshMethods();
        _selectedMethod = Methods.FirstOrDefault(m => m.Id == _settings.MethodId && m.IsAvailable) ?? Methods[0];
        RefreshTools();
        Downloads.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasDownloads));
    }

    // ------------------------------------------------------------------ saisie du lien
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AnalyzeCommand))]
    private string _url = "";

    public ObservableCollection<ProviderChoice> Methods { get; } = [];

    [ObservableProperty] private ProviderChoice _selectedMethod;

    partial void OnSelectedMethodChanged(ProviderChoice value)
    {
        _settings.MethodId = value.Id;
        SettingsService.Save(_settings);
    }

    private void RefreshMethods()
    {
        var selectedId = SelectedMethod?.Id;
        Methods.Clear();
        Methods.Add(new ProviderChoice(null, "Auto", "Essaie chaque méthode compatible, par ordre de priorité.", true));
        foreach (var p in _registry.All)
        {
            var a = p.CheckAvailability();
            Methods.Add(new ProviderChoice(p.Id, p.Name, a.IsAvailable ? p.Description : $"Indisponible : {a.Reason}", a.IsAvailable));
        }
        if (SelectedMethod is not null)
            SelectedMethod = Methods.FirstOrDefault(m => m.Id == selectedId && m.IsAvailable) ?? Methods[0];
    }

    // ------------------------------------------------------------------ aperçu
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty), nameof(IsLoading), nameof(IsReady), nameof(IsError), nameof(ShowPlaceholder))]
    [NotifyCanExecuteChangedFor(nameof(DownloadCommand))]
    private PreviewState _state = PreviewState.Empty;

    public bool IsEmpty => State == PreviewState.Empty;
    public bool IsLoading => State == PreviewState.Loading;
    public bool IsReady => State == PreviewState.Ready;
    public bool IsError => State == PreviewState.Error;
    public bool ShowPlaceholder => State != PreviewState.Ready;

    [ObservableProperty] private string _placeholderText = EmptyText;
    [ObservableProperty] private string _videoTitle = "";
    [ObservableProperty] private string _metaText = "";
    [ObservableProperty] private string _methodText = "";
    [ObservableProperty] private string _durationText = "";
    [ObservableProperty] private ImageSource? _thumbnail;
    [ObservableProperty] private string _thumbnailText = "";

    public ObservableCollection<QualityOption> Qualities { get; } = [];
    public ObservableCollection<OutputFormat> Formats { get; } = [];

    [ObservableProperty] private QualityOption? _selectedQuality;
    [ObservableProperty] private OutputFormat? _selectedFormat;
    [ObservableProperty] private bool _isQualityEnabled = true;
    [ObservableProperty] private string _hintText = "";

    [ObservableProperty] private string _outputFolder;

    partial void OnSelectedQualityChanged(QualityOption? value)
    {
        if (value is { AudioOnly: true } && SelectedFormat is { AudioOnly: false } && Formats.FirstOrDefault(f => f.AudioOnly) is { } audio)
            SelectedFormat = audio;
        UpdateHint();
    }

    partial void OnSelectedFormatChanged(OutputFormat? value)
    {
        if (value is null) return;
        _settings.FormatId = value.Id;
        SettingsService.Save(_settings);

        var audioQuality = Qualities.FirstOrDefault(q => q.AudioOnly);
        if (value.AudioOnly)
        {
            if (audioQuality is not null) SelectedQuality = audioQuality;
            IsQualityEnabled = false;
        }
        else
        {
            IsQualityEnabled = true;
            if (SelectedQuality is { AudioOnly: true } && Qualities.Count > 1) SelectedQuality = Qualities[0];
        }
        UpdateHint();
    }

    private void UpdateHint() =>
        HintText = SelectedFormat is { AudioOnly: true } ? "Seule la piste audio sera enregistrée." : "";

    private bool CanAnalyze() => !string.IsNullOrWhiteSpace(Url);

    [RelayCommand(CanExecute = nameof(CanAnalyze))]
    private async Task AnalyzeAsync()
    {
        _analysisCts?.Cancel();
        var cts = _analysisCts = new CancellationTokenSource();
        _info = null;
        PlaceholderText = "Analyse de la page…";
        State = PreviewState.Loading;

        try
        {
            var info = await _registry.ExtractAsync(Url, SelectedMethod.Id, cts.Token);
            if (cts.IsCancellationRequested) return;
            ShowInfo(info);
            await LoadThumbnailAsync(info, cts.Token);
        }
        catch (OperationCanceledException)
        {
        }
        catch (ProviderException ex)
        {
            if (cts.IsCancellationRequested) return;
            PlaceholderText = ex.Message;
            State = PreviewState.Error;
        }
    }

    private void ShowInfo(VideoInfo info)
    {
        _info = info;
        var provider = _registry.Get(info.ProviderId);
        VideoTitle = info.Title;
        MetaText = string.Join("  ·  ", new[] { info.Uploader, info.Site, Format.Duration(info.Duration) }.Where(s => !string.IsNullOrEmpty(s)));
        MethodText = $"Récupéré via {provider.Name}";
        DurationText = Format.Duration(info.Duration);

        Qualities.Clear();
        foreach (var q in info.Qualities) Qualities.Add(q);
        Formats.Clear();
        foreach (var f in provider.GetOutputFormats(info)) Formats.Add(f);

        SelectedQuality = Qualities.FirstOrDefault();
        SelectedFormat = Formats.FirstOrDefault(f => f.Id == _settings.FormatId) ?? Formats.FirstOrDefault();
        OnSelectedFormatChanged(SelectedFormat);
        State = PreviewState.Ready;
    }

    private async Task LoadThumbnailAsync(VideoInfo info, CancellationToken token)
    {
        Thumbnail = null;
        if (info.ThumbnailUrls.Count == 0)
        {
            ThumbnailText = "Pas d'aperçu";
            return;
        }
        ThumbnailText = "Chargement…";
        var image = await ImageLoader.LoadAsync(_http, info.ThumbnailUrls, token);
        if (token.IsCancellationRequested) return;
        Thumbnail = image;
        ThumbnailText = image is null ? "Aperçu indisponible" : "";
    }

    [RelayCommand]
    private void PasteAndAnalyze()
    {
        if (!Clipboard.ContainsText()) return;
        Url = Clipboard.GetText().Trim();
        if (AnalyzeCommand.CanExecute(null)) AnalyzeCommand.Execute(null);
    }

    public void AnalyzeDropped(string text)
    {
        Url = text.Trim();
        if (AnalyzeCommand.CanExecute(null)) AnalyzeCommand.Execute(null);
    }

    [RelayCommand]
    private void BrowseFolder()
    {
        var dialog = new OpenFolderDialog { Title = "Dossier de destination", InitialDirectory = OutputFolder };
        if (dialog.ShowDialog() != true) return;
        OutputFolder = dialog.FolderName;
        _settings.OutputFolder = OutputFolder;
        SettingsService.Save(_settings);
    }

    // ------------------------------------------------------------------ téléchargements
    public ObservableCollection<DownloadItemViewModel> Downloads { get; } = [];
    public bool HasDownloads => Downloads.Count > 0;

    private bool CanDownload() => IsReady;

    [RelayCommand(CanExecute = nameof(CanDownload))]
    private async Task DownloadAsync()
    {
        if (_info is null || SelectedQuality is null || SelectedFormat is null) return;
        var info = _info;
        var provider = _registry.Get(info.ProviderId);
        var request = new DownloadRequest(info, SelectedQuality, SelectedFormat, OutputFolder);
        var item = new DownloadItemViewModel(info.Title, $"{SelectedQuality.Label} · {SelectedFormat.Extension.ToUpperInvariant()}", Thumbnail);
        Downloads.Insert(0, item);

        var progress = new Progress<DownloadProgress>(item.Report);
        try
        {
            var path = await Task.Run(() => provider.DownloadAsync(request, progress, item.Token));
            item.MarkDone(path);
        }
        catch (OperationCanceledException)
        {
            item.MarkCancelled();
        }
        catch (ProviderException ex)
        {
            item.MarkFailed(ex.Message);
        }
        catch (Exception ex)
        {
            item.MarkFailed($"Erreur inattendue : {ex.Message}");
        }
    }

    [RelayCommand]
    private void ClearFinished()
    {
        foreach (var item in Downloads.Where(d => !d.IsRunning).ToList())
            Downloads.Remove(item);
    }

    public void CancelAll()
    {
        _analysisCts?.Cancel();
        foreach (var item in Downloads.Where(d => d.IsRunning))
            item.CancelCommand.Execute(null);
    }

    // ------------------------------------------------------------------ outils (yt-dlp, ffmpeg)
    [ObservableProperty] private bool _isYtDlpMissing;
    [ObservableProperty] private bool _isFfmpegMissing;
    [ObservableProperty] private string _toolsStatus = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(InstallYtDlpCommand), nameof(InstallFfmpegCommand), nameof(UpdateYtDlpCommand))]
    private bool _isToolBusy;

    [ObservableProperty] private string _toolBusyText = "";

    private void RefreshTools()
    {
        var ytDlp = ToolLocator.Find(ToolLocator.YtDlp);
        var ffmpeg = ToolLocator.Find(ToolLocator.Ffmpeg);
        IsYtDlpMissing = ytDlp is null;
        IsFfmpegMissing = ffmpeg is null;
        ToolsStatus = string.Join("   ·   ", new[]
        {
            ytDlp is null ? "yt-dlp : absent" : "yt-dlp : prêt",
            ffmpeg is null ? "ffmpeg : absent (formats limités)" : "ffmpeg : prêt",
        });
        RefreshMethods();
    }

    private bool CanUseTools() => !IsToolBusy;

    private async Task RunToolTaskAsync(string label, Func<IProgress<DownloadProgress>, Task<string>> action)
    {
        IsToolBusy = true;
        ToolBusyText = label;
        var progress = new Progress<DownloadProgress>(p =>
            ToolBusyText = p.Fraction is { } f ? $"{label} {f * 100:0} %" : string.IsNullOrEmpty(p.Message) ? label : p.Message);
        try
        {
            var message = await Task.Run(() => action(progress));
            ToolBusyText = message;
        }
        catch (Exception ex) when (ex is ProviderException or HttpRequestException or IOException or UnauthorizedAccessException)
        {
            ToolBusyText = "";
            MessageBox.Show(ex.Message, "Movie Downloader", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            IsToolBusy = false;
            RefreshTools();
        }
    }

    [RelayCommand(CanExecute = nameof(CanUseTools))]
    private Task InstallYtDlpAsync() => RunToolTaskAsync("Installation de yt-dlp…", async p =>
    {
        await ToolInstaller.InstallYtDlpAsync(_http, p);
        return "yt-dlp installé.";
    });

    [RelayCommand(CanExecute = nameof(CanUseTools))]
    private Task InstallFfmpegAsync() => RunToolTaskAsync("Installation de ffmpeg…", async p =>
    {
        await ToolInstaller.InstallFfmpegAsync(_http, p);
        return "ffmpeg installé.";
    });

    [RelayCommand(CanExecute = nameof(CanUseTools))]
    private Task UpdateYtDlpAsync() => RunToolTaskAsync("Mise à jour de yt-dlp…", async _ =>
    {
        var path = ToolLocator.Find(ToolLocator.YtDlp) ?? throw new ProviderException("yt-dlp n'est pas installé.");
        return await ToolInstaller.UpdateYtDlpAsync(path);
    });

    [RelayCommand]
    private static void OpenToolsFolder()
    {
        Directory.CreateDirectory(ToolLocator.UserToolsDirectory);
        Process.Start(new ProcessStartInfo(ToolLocator.UserToolsDirectory) { UseShellExecute = true });
    }
}
