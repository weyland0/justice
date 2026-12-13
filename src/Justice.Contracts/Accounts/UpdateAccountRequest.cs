namespace Justice.Contracts;

public sealed record UpdateAccountRequest(AccountStatus Status, UserRole Role, Guid? DepartmentId, Guid? ManagerId)
{
    public long Version { get; init; } = 1;
    public string Reason { get; init; } = "Изменение доступа";
    public UserRole[] Roles { get; init; } = [Role];
    public Guid[] AllowedDepartmentIds { get; init; } = [];
}
