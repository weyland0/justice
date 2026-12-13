namespace Justice.Contracts;

public sealed record V1Profile(
    Guid Id,
    long Version,
    string Name,
    string Login,
    string Status,
    string[] Roles,
    Guid? DepartmentId,
    Guid? ManagerId,
    Guid[] AllowedDepartmentIds,
    DateTimeOffset ExpiresAt,
    bool RequirePasswordChange,
    string Timezone);
