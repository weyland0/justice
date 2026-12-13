namespace Justice.Web.Data;

public sealed class PaymentRevision
{
    public Guid PaymentId
    {
        get; set;
    }
    public long Version
    {
        get; set;
    }
    public decimal Salary
    {
        get; set;
    }
    public decimal? Bonus
    {
        get; set;
    }
    public string Reason { get; set; } = "";
    public DateTimeOffset SavedAt
    {
        get; set;
    }
    public Guid AuthorId
    {
        get; set;
    }
    public string AuthorName { get; set; } = "";
    public string StatisticsJson { get; set; } = "";
}
