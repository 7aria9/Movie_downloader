using System.Net.Http;
using System.Windows;
using System.Windows.Threading;
using MovieDownloader.App.ViewModels;
using MovieDownloader.App.Views;
using MovieDownloader.Core;

namespace MovieDownloader.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandledException;

        var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        var registry = ProviderRegistry.CreateDefault(http);
        var window = new MainWindow { DataContext = new MainViewModel(registry, http) };
        MainWindow = window;
        window.Show();
    }

    private static void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(e.Exception.Message, "Movie Downloader", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
