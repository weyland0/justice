using Justice.Contracts;

namespace Justice.Web.Workflow;

public sealed class WorkReport
{
    public Guid Id
    {
        get; set;
    }
    public Guid TaskId
    {
        get; set;
    }
    public int Revision
    {
        get; set;
    }
    public Guid SubmittedBy
    {
        get; set;
    }
    public string Text { get; set; } = "";
    public string? Link
    {
        get; set;
    }
    public string IntervalsSnapshotJson { get; set; } = "[]";
    public string ReviewedIntervalsJson { get; set; } = "[]";
    public DateTimeOffset SubmittedAt
    {
        get; set;
    }
    public ReviewDecision? Decision
    {
        get; set;
    }
    public string? Comment
    {
        get; set;
    }
    public Guid? ReviewedBy
    {
        get; set;
    }
    public string? ReviewerName
    {
        get; set;
    }
    public DateTimeOffset? ReviewedAt
    {
        get; set;
    }
}
