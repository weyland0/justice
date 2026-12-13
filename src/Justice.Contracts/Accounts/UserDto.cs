namespace Justice.Contracts;

public sealed record UserDto(
    Guid Id,
    string Login,
    string DisplayName,
    UserRole Role,
    AccountStatus Status,
    Guid? DepartmentId,
    Guid? ManagerId)
{
    public long Version { get; init; } = 1;
    public UserRole[] Roles { get; init; } = [Role];
    public Guid[] AllowedDepartmentIds { get; init; } = [];
    public bool RequirePasswordChange
    {
        get; init;
    }
}
