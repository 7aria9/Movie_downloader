using System.Diagnostics;
using System.IO;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MovieDownloader.Core.Models;

namespace MovieDownloader.App.ViewModels;

public enum DownloadState
{
    Running,
    Done,
    Failed,
    Cancelled,
}

public sealed partial class DownloadItemViewModel : ObservableObject
{
    private readonly CancellationTokenSource _cts = new();

    public DownloadItemViewModel(string title, string subtitle, ImageSource? thumbnail, string status = "En attente…")
    {
        _title = title;
        _subtitle = subtitle;
        _thumbnail = thumbnail;
        _status = status;
    }

    public CancellationToken Token => _cts.Token;

    [ObservableProperty] private string _title;
    [ObservableProperty] private string _subtitle;
    [ObservableProperty] private ImageSource? _thumbnail;
    [ObservableProperty] private double _progress;
    [ObservableProperty] private bool _isIndeterminate = true;
    [ObservableProperty] private string _status;
    [ObservableProperty] private string? _statusDetail;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRunning), nameof(IsDone), nameof(IsFailed))]
    [NotifyCanExecuteChangedFor(nameof(CancelCommand), nameof(ShowInFolderCommand))]
    private DownloadState _state = DownloadState.Running;

    public bool IsRunning => State == DownloadState.Running;
    public bool IsDone => State == DownloadState.Done;
    public bool IsFailed => State == DownloadState.Failed;
    public string? ResultPath { get; private set; }

    public void Report(DownloadProgress p)
    {
        if (State != DownloadState.Running) return;
        switch (p.Stage)
        {
            case DownloadStage.Downloading:
                IsIndeterminate = p.Fraction is null;
                Progress = (p.Fraction ?? 0) * 100;
                var bits = new List<string> { string.IsNullOrEmpty(p.Message) ? "Téléchargement" : p.Message };
                if (p.Fraction is { } f) bits.Add($"{f * 100:0} %");
                if (p.TotalBytes is > 0) bits.Add($"{Format.Size(p.DownloadedBytes)} / {Format.Size(p.TotalBytes)}");
                if (p.Speed is > 0) bits.Add($"{Format.Size(p.Speed)}/s");
                if (p.Eta is { } eta && eta > TimeSpan.Zero) bits.Add($"reste {Format.Duration(eta)}");
                Status = string.Join("  ·  ", bits);
                break;
            case DownloadStage.Processing:
                IsIndeterminate = true;
                Status = p.Message;
                break;
        }
    }

    public void MarkDone(string path)
    {
        ResultPath = path;
        IsIndeterminate = false;
        Progress = 100;
        Status = $"Terminé  ·  {Path.GetFileName(path)}";
        StatusDetail = path;
        State = DownloadState.Done;
    }

    public void MarkFailed(string message)
    {
        IsIndeterminate = false;
        Progress = 100;
        Status = "Échec  ·  " + message.Split('\n')[0];
        StatusDetail = message;
        State = DownloadState.Failed;
    }

    public void MarkCancelled()
    {
        IsIndeterminate = false;
        Progress = 0;
        Status = "Annulé";
        State = DownloadState.Cancelled;
    }

    [RelayCommand(CanExecute = nameof(IsRunning))]
    private void Cancel()
    {
        Status = "Annulation…";
        _cts.Cancel();
    }

    [RelayCommand(CanExecute = nameof(IsDone))]
    private void ShowInFolder()
    {
        if (ResultPath is null) return;
        if (File.Exists(ResultPath))
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{ResultPath}\"") { UseShellExecute = true });
        else if (Path.GetDirectoryName(ResultPath) is { } dir && Directory.Exists(dir))
            Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true });
    }
}
