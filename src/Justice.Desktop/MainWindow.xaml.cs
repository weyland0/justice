using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Justice.Desktop.ViewModels;

namespace Justice.Desktop;

public partial class MainWindow : Window
{
    private readonly MainViewModel model;
    private readonly DispatcherTimer timer;

    public MainWindow(MainViewModel model)
    {
        this.model = model;
        InitializeComponent();
        DataContext = model;
        timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => model.RefreshTimerDisplay();
        timer.Start();
    }

    private async void LogIn_Click(object sender, RoutedEventArgs e)
    {
        var password = LoginPassword.Password;
        LoginPassword.Clear();
        await model.SignInAsync(password);
    }

    private async void Register_Click(object sender, RoutedEventArgs e)
    {
        var password = RegistrationPassword.Password;
        RegistrationPassword.Clear();
        await model.RegisterAsync(password);
    }

    private async void TaskList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.Source == TaskList)
        {
            model.SelectedTask = TaskList.SelectedItem as TaskItem;
            await model.LoadSelectionAsync();
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        timer.Stop();
        model.Dispose();
        base.OnClosed(e);
    }
}
