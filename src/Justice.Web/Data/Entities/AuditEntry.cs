namespace Justice.Web.Data;

public sealed class AuditEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ActorId
    {
        get; set;
    }
    public DateTimeOffset OccurredAt
    {
        get; set;
    }
    public string Area { get; set; } = "";
    public string Action { get; set; } = "";
    public string Target { get; set; } = "";
    public string Details { get; set; } = "";
}
