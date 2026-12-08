using System.ComponentModel;
using System.Windows;
using MovieDownloader.App.Services;
using MovieDownloader.App.ViewModels;

namespace MovieDownloader.App.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => NativeMethods.UseDarkTitleBar(this);
        Loaded += (_, _) => UrlBox.Focus();
        PreviewDragOver += OnDragOver;
        DataObject.AddPastingHandler(UrlBox, OnUrlPasting);
        Drop += OnDrop;
    }

    /// <summary>
    /// Le champ est sur une ligne : un collage de plusieurs liens (un par ligne) est
    /// converti en liens séparés par des espaces au lieu d'être tronqué.
    /// </summary>
    private void OnUrlPasting(object sender, DataObjectPastingEventArgs e)
    {
        if (e.SourceDataObject.GetData(DataFormats.UnicodeText) is not string text || !text.Contains('\n')) return;
        var urls = MainViewModel.ExtractUrls(text);
        if (urls.Count == 0 || ViewModel is null) return;
        e.CancelCommand();
        ViewModel.Url = string.Join(" ", urls);
        UrlBox.CaretIndex = UrlBox.Text.Length;
    }

    private MainViewModel? ViewModel => DataContext as MainViewModel;

    private static void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.Text) || e.Data.GetDataPresent(DataFormats.UnicodeText)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.UnicodeText) is string text && !string.IsNullOrWhiteSpace(text))
            ViewModel?.AnalyzeDropped(text);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        ViewModel?.CancelAll();
        base.OnClosing(e);
    }
}
