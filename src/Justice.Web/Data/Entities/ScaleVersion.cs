namespace Justice.Web.Data;

public sealed class ScaleVersion
{
    public Guid Id
    {
        get; set;
    }
    public string Name { get; set; } = "";
    public Guid AuthorId
    {
        get; set;
    }
    public DateTimeOffset? EffectiveAt
    {
        get; set;
    }
    public List<ScaleOption> Options { get; set; } = [];
    public long Version { get; set; } = 1;
    public DateTimeOffset? ApprovedAt
    {
        get; set;
    }
    public Guid? ApprovedBy
    {
        get; set;
    }
    public string AttributeDefinitionsJson { get; set; } = "[]";
}
