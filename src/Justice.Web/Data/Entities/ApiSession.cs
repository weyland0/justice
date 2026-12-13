namespace Justice.Web.Data;

public sealed class ApiSession
{
    public string TokenHash { get; set; } = "";
    public Guid AccountId
    {
        get; set;
    }
    public long AccountVersion
    {
        get; set;
    }
    public DateTimeOffset ExpiresAt
    {
        get; set;
    }
    public DateTimeOffset CreatedAt
    {
        get; set;
    }
    public DateTimeOffset? RevokedAt
    {
        get; set;
    }
    public string Client { get; set; } = "DESKTOP";
}
