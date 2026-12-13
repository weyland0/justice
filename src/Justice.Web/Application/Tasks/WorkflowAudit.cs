namespace Justice.Web.Application.Tasks;

internal sealed record WorkflowAudit(
    string Action,
    Guid? IntervalId = null,
    Guid? ReportId = null,
    int? Revision = null,
    string? Reason = null);
