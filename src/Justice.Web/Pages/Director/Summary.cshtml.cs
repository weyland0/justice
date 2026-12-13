using Justice.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Justice.Web.Pages.Director;

[Authorize(Roles = nameof(UserRole.Director))]
public sealed class SummaryModel(IAccounts accounts, IStatistics statistics, IPayments payments, IConfiguration configuration) : JusticePage
{
    [BindProperty(SupportsGet = true)]
    public DateOnly? From
    {
        get; set;
    }

    [BindProperty(SupportsGet = true)]
    public DateOnly? To
    {
        get; set;
    }

    [BindProperty(SupportsGet = true)]
    public Guid? DepartmentId
    {
        get; set;
    }
    public CompanyClock Clock { get; } = new(configuration);
    public IReadOnlyList<DepartmentDto> Departments { get; private set; } = [];
    public IReadOnlyList<PaymentDto> Payments { get; private set; } = [];
    public StatisticsDto? Summary
    {
        get; private set;
    }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        var monthStart = new DateOnly(Clock.Today.Year, Clock.Today.Month, 1);
        From ??= monthStart;
        To ??= monthStart.AddMonths(1);
        try
        {
            Departments = await accounts.ListDepartmentsAsync(Actor, cancellationToken);
            DepartmentId ??= Departments.FirstOrDefault()?.Id;
            if (DepartmentId == null)
            {
                Summary = new(From.Value, To.Value, 0, 0, 0, []);
                return;
            }

            var period = new PeriodQuery(From.Value, To.Value, DepartmentId: DepartmentId);
            var summary = await statistics.StatisticsAsync(Actor, period, cancellationToken);
            Payments = await payments.ListPaymentsAsync(Actor, period, cancellationToken);
            Summary = summary;
        }
        catch (JusticeException exception)
        {
            if (exception.StatusCode == StatusCodes.Status404NotFound)
            {
                Response.StatusCode = StatusCodes.Status404NotFound;
            }

            ShowError(exception, string.Empty);
        }
    }
}
