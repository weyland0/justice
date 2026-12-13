namespace Justice.Web.Data;

public sealed class RequestReceipt
{
    public Guid ActorId
    {
        get; set;
    }
    public string Operation { get; set; } = "";
    public Guid RequestId
    {
        get; set;
    }
    public string Fingerprint { get; set; } = "";
    public string Response { get; set; } = "";
    public int StatusCode { get; set; } = 200;
}
