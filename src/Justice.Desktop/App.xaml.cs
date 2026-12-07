using System.Net.Http;
using System.Windows;
using Justice.Desktop.Services;
using Justice.Desktop.ViewModels;

namespace Justice.Desktop;

public partial class App : Application
{
    private HttpClient? client;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        Uri endpoint;
        try
        {
            endpoint = ClientEndpoint.From(e.Args);
        }
        catch (ArgumentException exception)
        {
            MessageBox.Show(exception.Message, "Justice", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        client = new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false
        })
        {
            BaseAddress = endpoint,
            Timeout = TimeSpan.FromSeconds(15)
        };

        MainWindow = new MainWindow(new MainViewModel(new JusticeApi(client), endpoint));
        MainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        client?.Dispose();
        base.OnExit(e);
    }
}
