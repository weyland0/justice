using Justice.Contracts;

namespace Justice.Web.Data;

public sealed class Account
{
    public Guid Id
    {
        get; set;
    }
    public string Login { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    private UserRole role;
    public UserRole Role
    {
        get => role; set
        {
            role = value;
            if (RolesMask == 0)
                RolesMask = 1 << (int)value;
        }
    }
    public int RolesMask
    {
        get; set;
    }
    public bool HasRole(UserRole value) => (RolesMask & (1 << (int)value)) != 0;
    public UserRole[] Roles => Enum.GetValues<UserRole>().Where(HasRole).ToArray();
    public void SetRoles(IEnumerable<UserRole> values)
    {
        var roles = values.Distinct().ToArray();
        RolesMask = roles.Aggregate(0, (mask, item) => mask | (1 << (int)item));
        role = roles.First();
    }
    public long Version { get; set; } = 1;
    public bool RequirePasswordChange
    {
        get; set;
    }
    public string? AccessReason
    {
        get; set;
    }
    public AccountStatus Status
    {
        get; set;
    }
    public Guid? ManagerId
    {
        get; set;
    }
    public Guid? DepartmentId
    {
        get; set;
    }
    public long SessionVersion
    {
        get; set;
    }
}

public sealed class Department
{
    public Guid Id
    {
        get; set;
    }
    public string Name { get; set; } = "";
}

public sealed class DepartmentAccess
{
    public Guid DirectorId
    {
        get; set;
    }
    public Guid DepartmentId
    {
        get; set;
    }
}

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
