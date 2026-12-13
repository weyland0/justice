namespace Justice.Web.Data;

public sealed class Payment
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
    public DateOnly From
    {
        get; set;
    }
    public DateOnly To
    {
        get; set;
    }
    public long Version
    {
        get; set;
    }
    public List<PaymentRevision> Revisions { get; set; } = [];
}
