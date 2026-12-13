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
        timer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromSeconds(1)
        };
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
        var confirmation = RegistrationConfirmation.Password;
        RegistrationConfirmation.Clear();
        await model.RegisterAsync(password, confirmation);
    }

    private async void TaskList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.Source == TaskList)
        {
            model.SelectedTask = TaskList.SelectedItem as TaskItem;
            await model.LoadSelectionAsync();
        }
    }

    private async void ChangePassword_Click(object sender, RoutedEventArgs e)
    {
        var old = OldPassword.Password;
        var next = ChangedPassword.Password;
        var confirm = ChangedConfirmation.Password;
        OldPassword.Clear();
        ChangedPassword.Clear();
        ChangedConfirmation.Clear();
        await model.ChangePasswordAsync(old, next, confirm);
    }

    protected override void OnClosed(EventArgs e)
    {
        timer.Stop();
        model.Dispose();
        base.OnClosed(e);
    }
}
