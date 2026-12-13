using Justice.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Justice.Web.Pages.Manager;

[Authorize(Roles = nameof(UserRole.Manager))]
public sealed class TaskDetailsModel(
    IWorkflow workflow,
    IConfiguration configuration,
    Justice.Web.Application.Common.MutationExecutor mutations,
    Justice.Web.Api.AuditQueries queries) : JusticePage
{
    public WorkTaskDto Work { get; private set; } = null!;
    public IReadOnlyList<V1Audit> Audit { get; private set; } = [];
    public CompanyClock Clock { get; } = new(configuration);

    [BindProperty]
    public ReviewForm Review { get; set; } = new();

    [BindProperty]
    public CorrectionForm Correction { get; set; } = new();

    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken cancellationToken)
    {
        return await LoadAsync(id, cancellationToken) ? Page() : NotFound();
    }

    public async Task<IActionResult> OnPostReviewAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!await LoadAsync(id, cancellationToken))
        {
            return NotFound();
        }

        if (ModelState.IsValid)
        {
            try
            {
                await mutations.RunAsync(
                    Actor,
                    Review.RequestId,
                    "web.reports.review",
                    new
                    {
                        id,
                        Review
                    },
                    UserRole.Manager,
                    "task",
                    id,
                    () => workflow.ReviewAsync(
                        Actor,
                        id,
                        new ReviewReportRequest(Review.ReportId, Review.Decision, Review.Comment, Review.Version, Review.RequestId),
                        cancellationToken),
                    cancellationToken: cancellationToken);
                Notice(Review.Decision == ReviewDecision.Accept ? "Отчёт принят." : "Отчёт возвращён исполнителю.");
                return RedirectToPage(new
                {
                    id
                });
            }
            catch (JusticeException exception)
            {
                ShowError(exception, nameof(Review));
                await LoadAsync(id, cancellationToken);
            }
        }

        return Page();
    }

    public async Task<IActionResult> OnPostCorrectAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!await LoadAsync(id, cancellationToken))
        {
            return NotFound();
        }

        if (string.IsNullOrWhiteSpace(Correction.Reason))
        {
            ModelState.AddModelError("Correction.Reason", "Укажите причину исправления.");
        }

        if (Correction.Start is null || Correction.End is null)
        {
            ModelState.AddModelError(string.Empty, "Укажите начало и конец интервала.");
        }

        if (ModelState.IsValid)
        {
            try
            {
                var input = new CorrectIntervalRequest(
                    Correction.IntervalId,
                    Clock.ToUtc(Correction.Start!.Value),
                    Clock.ToUtc(Correction.End!.Value),
                    Correction.Reason,
                    Correction.Version)
                {
                    RequestId = Correction.RequestId,
                    CloseOpen = Correction.CloseOpen
                };
                await mutations.RunAsync(
                    Actor,
                    Correction.RequestId,
                    "web.intervals.correct",
                    new
                    {
                        id,
                        input
                    },
                    UserRole.Manager,
                    "task",
                    id,
                    () => workflow.CorrectAsync(Actor, id, input, cancellationToken),
                    cancellationToken: cancellationToken);
                Notice("Интервал исправлен.");
                return RedirectToPage(new
                {
                    id
                });
            }
            catch (JusticeException exception)
            {
                ShowError(exception, nameof(Correction));
                await LoadAsync(id, cancellationToken);
            }
            catch (ArgumentException)
            {
                ModelState.AddModelError(string.Empty, "Проверьте начало и конец интервала в часовом поясе компании.");
            }
        }

        return Page();
    }

    private async Task<bool> LoadAsync(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            Work = await workflow.GetAsync(Actor, id, cancellationToken);
            Audit = await queries.TaskAuditAsync(Actor, id, cancellationToken);
            return true;
        }
        catch (JusticeException exception) when (exception.StatusCode == 404)
        {
            return false;
        }
    }

    public sealed class ReviewForm
    {
        public Guid ReportId
        {
            get; set;
        }
        public ReviewDecision Decision
        {
            get; set;
        }
        public string? Comment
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
    }

    public sealed class CorrectionForm
    {
        public Guid RequestId
        {
            get; set;
        }
        public bool CloseOpen
        {
            get; set;
        }
        public Guid IntervalId
        {
            get; set;
        }
        public DateTime? Start
        {
            get; set;
        }
        public DateTime? End
        {
            get; set;
        }
        public string Reason { get; set; } = "";
        public long Version
        {
            get; set;
        }
    }

    public string Bounds(object? value)
    {
        if (value is not System.Text.Json.JsonElement e || e.ValueKind != System.Text.Json.JsonValueKind.Object)
        {
            return "—";
        }

        string Date(string key) => e.TryGetProperty(key, out var x) && x.ValueKind == System.Text.Json.JsonValueKind.String && DateTimeOffset.TryParse(x.GetString(), out var at) ? Clock.Format(at) : "открыт";
        return Date("Start") + " — " + Date("End");
    }
}
