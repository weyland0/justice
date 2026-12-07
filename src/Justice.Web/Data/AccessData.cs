using Justice.Contracts;

namespace Justice.Web.Data;

public sealed class Account
{
    public Guid Id { get; set; }
    public string Login { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public UserRole Role { get; set; }
    public AccountStatus Status { get; set; }
    public Guid? ManagerId { get; set; }
    public Guid? DepartmentId { get; set; }
    public long SessionVersion { get; set; }
}

public sealed class Department
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
}

public sealed class DepartmentAccess
{
    public Guid DirectorId { get; set; }
    public Guid DepartmentId { get; set; }
}

public sealed class AuditEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ActorId { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public string Area { get; set; } = "";
    public string Action { get; set; } = "";
    public string Target { get; set; } = "";
    public string Details { get; set; } = "";
}

public sealed class RequestReceipt
{
    public Guid ActorId { get; set; }
    public string Operation { get; set; } = "";
    public Guid RequestId { get; set; }
    public string Fingerprint { get; set; } = "";
    public string Response { get; set; } = "";
}
