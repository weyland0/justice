namespace Justice.Web.Workflow;

public sealed class WorkInterval
{
    public Guid Id
    {
        get; set;
    }
    public Guid TaskId
    {
        get; set;
    }
    public Guid EmployeeId
    {
        get; set;
    }
    public DateTimeOffset Start
    {
        get; set;
    }
    public DateTimeOffset? End
    {
        get; set;
    }
    public long Version { get; set; } = 1;
}
