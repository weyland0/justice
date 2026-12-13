namespace Justice.Web.Data;

public sealed class ScaleOption
{
    public Guid Id
    {
        get; set;
    }
    public Guid ScaleId
    {
        get; set;
    }

    private string attributesJson = "{}";
    public string AttributesJson
    {
        get => attributesJson;
        set
        {
            attributesJson = value;
            AttributesKey = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(value)));
        }
    }

    public string AttributesKey { get; private set; } = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes("{}")));
    public string Novelty { get; set; } = "";
    public string Qualification { get; set; } = "";
    public decimal Coefficient
    {
        get; set;
    }
}
