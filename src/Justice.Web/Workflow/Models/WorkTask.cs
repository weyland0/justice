using Justice.Contracts;
using Justice.Web.Data;

namespace Justice.Web.Workflow;

public sealed class WorkTask
{
    public Guid Id
    {
        get; set;
    }
    public Guid EmployeeId
    {
        get; set;
    }
    public Account Employee { get; set; } = null!;
    public Guid ManagerId
    {
        get; set;
    }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string ExpectedResult { get; set; } = "";
    public Guid ScaleVersionId
    {
        get; set;
    }
    public Guid ScaleOptionId
    {
        get; set;
    }
    public string AttributesJson { get; set; } = "{}";
    public long? ActualMilliseconds
    {
        get; set;
    }
    public decimal? WeightedMilliseconds
    {
        get; set;
    }
    public decimal Coefficient
    {
        get; set;
    }
    public WorkStatus Status
    {
        get; set;
    }
    public TimerState TimerState
    {
        get; set;
    }
    public long Version { get; set; } = 1;
    public DateTimeOffset CreatedAt
    {
        get; set;
    }
    public Guid? AcceptedReportId
    {
        get; set;
    }
    public DateTimeOffset? AcceptedAt
    {
        get; set;
    }
    public decimal? ActualHours
    {
        get; set;
    }
    public decimal? WeightedHours
    {
        get; set;
    }
    public List<WorkInterval> Intervals { get; set; } = [];
    public List<WorkReport> Reports { get; set; } = [];
}
