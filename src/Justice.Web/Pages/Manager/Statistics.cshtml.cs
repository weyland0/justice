using Justice.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Justice.Web.Pages.Manager;

[Authorize(Roles = nameof(UserRole.Manager))]
public sealed class StatisticsModel(
    IAccounts accounts,
    IStatistics statistics,
    IPayments payments,
    IConfiguration configuration,
    Justice.Web.Application.Common.MutationExecutor mutations) : JusticePage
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
    public Guid? EmployeeId
    {
        get; set;
    }

    [BindProperty]
    public PaymentForm Input { get; set; } = new();
    public CompanyClock Clock { get; } = new(configuration);
    public IReadOnlyList<UserDto> Employees { get; private set; } = [];
    public StatisticsDto? Summary
    {
        get; private set;
    }
    public IReadOnlyList<PaymentDto> Payments { get; private set; } = [];
    public PaymentDto? CurrentPayment
    {
        get; private set;
    }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        await LoadAsync(cancellationToken);
        if (CurrentPayment is { } existing)
        {
            Input = new PaymentForm
            {
                Salary = existing.Current.Salary,
                Bonus = existing.Current.Bonus,
                Reason = existing.Current.Reason
            };
        }
    }

    public async Task<IActionResult> OnPostSaveAsync(CancellationToken cancellationToken)
    {
        if (EmployeeId is null || From is null || To is null || Input.Salary is null)
        {
            ModelState.AddModelError(string.Empty, "Выберите исполнителя, даты и укажите сумму зарплаты.");
        }

        if (string.IsNullOrWhiteSpace(Input.Reason))
        {
            ModelState.AddModelError("Input.Reason", "Укажите обоснование.");
        }

        if (ModelState.IsValid)
        {
            try
            {
                await mutations.RunAsync(
                    Actor,
                    Input.RequestId,
                    "web.payments.save",
                    new
                    {
                        EmployeeId,
                        From,
                        To,
                        Input
                    },
                    UserRole.Manager,
                    "employee",
                    EmployeeId,
                    () => payments.SavePaymentAsync(
                        Actor,
                        new SavePaymentRequest(
                            EmployeeId!.Value,
                            From!.Value,
                            To!.Value,
                            Input.Salary!.Value,
                            Input.Bonus,
                            Input.Reason,
                            Input.Version,
                            Input.RequestId)
                        {
                            StatisticsRevision = Input.StatisticsRevision
                        },
                        cancellationToken),
                    cancellationToken: cancellationToken);
                Notice("Решение по оплате сохранено.");
                return RedirectToPage(new
                {
                    From,
                    To,
                    EmployeeId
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
        var monthStart = new DateOnly(Clock.Today.Year, Clock.Today.Month, 1);
        From ??= monthStart;
        To ??= monthStart.AddMonths(1);
        try
        {
            Employees = await accounts.ListEmployeesAsync(Actor, cancellationToken);
            var period = new PeriodQuery(From.Value, To.Value, EmployeeId);
            Summary = await statistics.StatisticsAsync(Actor, period, cancellationToken);
            Payments = await payments.ListPaymentsAsync(Actor, period, cancellationToken);
            CurrentPayment = Payments.SingleOrDefault(payment => payment.EmployeeId == EmployeeId && payment.From == From && payment.To == To);
        }
        catch (JusticeException exception)
        {
            ShowError(exception, string.Empty);
        }
    }

    public sealed class PaymentForm
    {
        public decimal? Salary
        {
            get; set;
        }
        public decimal? Bonus
        {
            get; set;
        }
        public string Reason { get; set; } = "";
        public string StatisticsRevision { get; set; } = "";
        public long? Version
        {
            get; set;
        }
        public Guid RequestId
        {
            get; set;
        }
    }
}
