using Justice.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Justice.Web.Pages.Director;

[Authorize(Roles = nameof(UserRole.Director))]
public sealed class SummaryModel(IAccounts accounts, IManagement management, IConfiguration configuration) : JusticePage
{
    [BindProperty(SupportsGet = true)]
    public DateOnly? From { get; set; }

    [BindProperty(SupportsGet = true)]
    public DateOnly? To { get; set; }

    [BindProperty(SupportsGet = true)]
    public Guid? DepartmentId { get; set; }

    public CompanyClock Clock { get; } = new(configuration);
    public IReadOnlyList<DepartmentDto> Departments { get; private set; } = [];
    public IReadOnlyList<PaymentDto> Payments { get; private set; } = [];
    public StatisticsDto? Summary { get; private set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        var monthStart = new DateOnly(Clock.Today.Year, Clock.Today.Month, 1);
        From ??= monthStart;
        To ??= monthStart.AddMonths(1);

        try
        {
            Departments = await accounts.ListDepartmentsAsync(Actor, cancellationToken);
            var period = new PeriodQuery(From.Value, To.Value, DepartmentId: DepartmentId);
            Summary = await management.StatisticsAsync(Actor, period, cancellationToken);
            Payments = await management.ListPaymentsAsync(Actor, period, cancellationToken);
        }
        catch (JusticeException exception)
        {
            ShowError(exception, string.Empty);
        }
    }
}
