using Justice.Contracts;

namespace Justice.Desktop.ViewModels;

public sealed partial class MainViewModel
{
    public Uri Endpoint
    {
        get;
    }
    public string LoginName { get; set; } = "";
    public string RegistrationName { get; set; } = "";
    public string RegistrationLogin { get; set; } = "";
    public bool RequirePasswordChange => user?.RequirePasswordChange == true;
    public string NewPassword { get; set; } = "";
    public string PasswordConfirmation { get; set; } = "";

    public async Task ChangePasswordAsync(string oldPassword, string newPassword, string confirmation)
    {
        await RunAsync(async () =>
            {
                await api.ChangePasswordAsync(new(oldPassword, newPassword, confirmation), lifetime.Token);
                ClearWorkspace();
                ShowMessage("Пароль изменён. Войдите снова.");
            });
    }

    public bool IsSignedIn => user is not null;
    public string UserName => user?.DisplayName ?? "";
    public int AuthTab
    {
        get => authTab; set => Set(ref authTab, value);
    }

    public Task SignInAsync(string password)
    {
        return RunAsync(async () =>
            {
                if (string.IsNullOrWhiteSpace(LoginName) || string.IsNullOrEmpty(password))
                {
                    ShowMessage("Введите логин и пароль.", true);
                    return;
                }

                user = await api.SignInAsync(new LoginRequest(LoginName.Trim(), password), lifetime.Token);
                if (!user.Roles.Contains(UserRole.Employee))
                {
                    try
                    {
                        await api.SignOutAsync(lifetime.Token);
                    }
                    finally
                    {
                        ClearWorkspace();
                    }

                    ShowMessage("Windows-приложение доступно исполнителям. Для других ролей используйте веб-приложение.", true);
                    return;
                }

                Notify(nameof(IsSignedIn), nameof(UserName), nameof(RequirePasswordChange));
                if (user.RequirePasswordChange)
                {
                    WorkspaceTab = 2;
                    ShowMessage("Смените временный пароль в разделе смены пароля.");
                    return;
                }

                await RefreshTasksCoreAsync(null);
            });
    }

    public Task RegisterAsync(string password, string confirmation)
    {
        return RunAsync(async () =>
            {
                if (string.IsNullOrWhiteSpace(RegistrationLogin) || string.IsNullOrWhiteSpace(RegistrationName) || string.IsNullOrEmpty(password))
                {
                    ShowMessage("Для регистрации заполните имя, логин и пароль.", true);
                    return;
                }

                await api.RegisterAsync(new RegistrationRequest(RegistrationLogin.Trim(), RegistrationName.Trim(), password) { PasswordConfirmation = confirmation }, lifetime.Token);
                LoginName = RegistrationLogin.Trim();
                RegistrationName = "";
                RegistrationLogin = "";
                Notify(nameof(LoginName), nameof(RegistrationName), nameof(RegistrationLogin));
                AuthTab = 0;
                ShowMessage("Заявка отправлена. После подтверждения администратором войдите в Justice.");
            });
    }

    private Task SignOutAsync()
    {
        return RunAsync(async () =>
            {
                await api.SignOutAsync(lifetime.Token);
                ClearWorkspace();
                ShowMessage("Вы вышли из Justice.");
            });
    }
}
