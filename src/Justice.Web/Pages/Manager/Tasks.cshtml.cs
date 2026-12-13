using System.ComponentModel.DataAnnotations;
using Justice.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Justice.Web.Pages.Manager;

[Authorize(Roles = nameof(UserRole.Manager))]
public sealed class TasksModel(
    IWorkflow workflow,
    IAccounts accounts,
    IScales management,
    Justice.Web.Application.Common.MutationExecutor mutations) : JusticePage
{
    [BindProperty(SupportsGet = true)]
    public WorkStatus? Status
    {
        get; set;
    }

    [BindProperty]
    public Assignment Input { get; set; } = new();
    public IReadOnlyList<WorkTaskDto> Tasks { get; private set; } = [];
    public IReadOnlyList<UserDto> Employees { get; private set; } = [];
    public ScaleDto? Scale
    {
        get; private set;
    }
    public string? PageError
    {
        get; private set;
    }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        await LoadAsync(cancellationToken);
    }

    public async Task<IActionResult> OnPostAssignAsync(CancellationToken cancellationToken)
    {
        if (Input.EmployeeId == Guid.Empty)
        {
            ModelState.AddModelError("Input.EmployeeId", "Выберите исполнителя.");
        }

        if (Input.ScaleOptionId == Guid.Empty)
        {
            ModelState.AddModelError("Input.ScaleOptionId", "Выберите сложность.");
        }

        if (ModelState.IsValid)
        {
            try
            {
                var result = await mutations.RunAsync(
                    Actor,
                    Input.RequestId,
                    "web.tasks.create",
                    Input,
                    UserRole.Manager,
                    "employee",
                    Input.EmployeeId,
                    () => workflow.AssignAsync(
                        Actor,
                        new AssignTaskRequest(Input.EmployeeId, Input.Title, Input.Description, Input.ExpectedResult, Input.ScaleOptionId),
                        cancellationToken),
                    201,
                    cancellationToken);
                Notice("Задача назначена.");
                return RedirectToPage("./TaskDetails", new
                {
                    id = result.Body.GetProperty("id").GetGuid()
                });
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
        try
        {
            Tasks = await workflow.ListAsync(Actor, Status, cancellationToken);
            Employees = await accounts.ListEmployeesAsync(Actor, cancellationToken);
            Scale = await management.ActiveScaleAsync(Actor, cancellationToken);
        }
        catch (JusticeException exception)
        {
            PageError = exception.Message;
        }
    }

    public sealed class Assignment
    {
        public Guid RequestId
        {
            get; set;
        }
        public Guid EmployeeId
        {
            get; set;
        }
        public Guid ScaleOptionId
        {
            get; set;
        }

        [Required(ErrorMessage = "Введите название.")]
        [StringLength(200, ErrorMessage = "Максимальная длина названия — 200 символов.")]
        public string Title { get; set; } = "";

        [Required(ErrorMessage = "Введите описание.")]
        [StringLength(4000, ErrorMessage = "Максимальная длина описания — 4000 символов.")]
        public string Description { get; set; } = "";

        [Required(ErrorMessage = "Введите ожидаемый результат.")]
        [StringLength(4000, ErrorMessage = "Максимальная длина результата — 4000 символов.")]
        public string ExpectedResult { get; set; } = "";
    }
}
