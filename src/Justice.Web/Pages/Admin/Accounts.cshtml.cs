using Justice.Contracts;
using Justice.Web.Api;
using Justice.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace Justice.Web.Pages.Admin;

[Authorize(Roles = nameof(UserRole.Administrator))]
public sealed class AccountsModel(AccountsService accounts, Mutations mutations) : JusticePage
{
    [BindProperty] public EditForm Input { get; set; } = new();
    [BindProperty] public CreateForm Create { get; set; } = new();
    public IReadOnlyList<UserDto> Accounts { get; private set; } = [];
    public IReadOnlyList<DepartmentDto> Departments { get; private set; } = [];
    public async Task OnGetAsync(CancellationToken ct) => await LoadAsync(ct);
    public async Task<IActionResult> OnPostUpdateAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            await LoadAsync(ct);
            return Page();
        }

        try
        {
            await mutations.RunAsync(Actor, Input.RequestId, "web.users.access", Input, UserRole.Administrator, "user", Input.UserId, async () =>
            {
                await accounts.UpdateAsync(Actor, Input.UserId, new(Input.Status, Input.Roles.FirstOrDefault(), Input.DepartmentId, Input.ManagerId)
                {
                    Version = Input.Version,
                    Reason = Input.Reason,
                    Roles = Input.Roles,
                    AllowedDepartmentIds = Input.AllowedDepartmentIds
                }, ct);
                return new
                {
                    ok = true
                };
            }, ct: ct);
            Notice("Доступ изменён. Затронутые сеансы завершены.");
            return RedirectToPage();
        }
        catch (JusticeException e) { ShowError(e); await LoadAsync(ct); return Page(); }
    }
    public async Task<IActionResult> OnPostCreateAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            await LoadAsync(ct);
            return Page();
        }

        try
        {
            await mutations.RunAsync(Actor, Create.RequestId, "web.users.create", Create, UserRole.Administrator, null, null, () => accounts.CreateAsync(Actor, new(Create.Name, Create.Login, Create.InitialPassword, Create.Roles, Create.DepartmentId, Create.ManagerId, Create.AllowedDepartmentIds), ct), 201, ct);
            Notice("Учётная запись создана. При первом входе нужно сменить пароль.");
            return RedirectToPage();
        }
        catch (JusticeException e) { ShowError(e, nameof(Create)); Create.InitialPassword = ""; ModelState.Remove("Create.InitialPassword"); await LoadAsync(ct); return Page(); }
    }
    private async Task LoadAsync(CancellationToken ct)
    {
        Departments = await accounts.ListDepartmentsAsync(Actor, ct);
        Accounts = await accounts.ListAccountsAsync(Actor, ct);
    }
    public sealed class EditForm
    {
        public Guid UserId
        {
            get; set;
        }
        public long Version
        {
            get; set;
        }
        public Guid RequestId
        {
            get; set;
        }
        public AccountStatus Status
        {
            get; set;
        }
        public UserRole[] Roles { get; set; } = [];
        public Guid? DepartmentId
        {
            get; set;
        }
        public Guid? ManagerId
        {
            get; set;
        }
        public Guid[] AllowedDepartmentIds { get; set; } = []; public string Reason { get; set; } = "";
    }
    public sealed class CreateForm
    {
        public string Name { get; set; } = ""; public string Login { get; set; } = ""; public string InitialPassword { get; set; } = "";
        public UserRole[] Roles { get; set; } = []; public Guid? DepartmentId
        {
            get; set;
        }
        public Guid? ManagerId
        {
            get; set;
        }
        public Guid[] AllowedDepartmentIds { get; set; } = []; public Guid RequestId
        {
            get; set;
        }
    }
}
