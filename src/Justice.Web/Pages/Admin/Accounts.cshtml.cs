using Justice.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Justice.Web.Pages.Admin;

[Authorize(Roles = nameof(UserRole.Administrator))]
public sealed class AccountsModel(IAccounts accounts) : JusticePage
{
    [BindProperty]
    public EditForm Input { get; set; } = new();

    public IReadOnlyList<UserDto> Accounts { get; private set; } = [];
    public IReadOnlyList<DepartmentDto> Departments { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken cancellationToken) => await LoadAsync(cancellationToken);

    public async Task<IActionResult> OnPostUpdateAsync(CancellationToken cancellationToken)
    {
        if (Input.UserId == Guid.Empty)
            ModelState.AddModelError(string.Empty, "Выберите учётную запись.");

        if (ModelState.IsValid)
        {
            try
            {
                await accounts.UpdateAsync(Actor, Input.UserId, new UpdateAccountRequest(
                    Input.Status, Input.Role, Input.DepartmentId, Input.ManagerId), cancellationToken);
                Notice("Настройки доступа сохранены.");
                return RedirectToPage();
            }
            catch (JusticeException exception)
            {
                ShowError(exception);
            }
        }

        await LoadAsync(cancellationToken);
        return Page();
    }

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        Departments = await accounts.ListDepartmentsAsync(Actor, cancellationToken);
        Accounts = await accounts.ListAccountsAsync(Actor, cancellationToken);
    }

    public sealed class EditForm
    {
        public Guid UserId { get; set; }
        public AccountStatus Status { get; set; }
        public UserRole Role { get; set; }
        public Guid? DepartmentId { get; set; }
        public Guid? ManagerId { get; set; }
    }
}
