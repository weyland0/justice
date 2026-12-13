namespace Justice.Contracts;

public sealed record V1User(
    Guid Id,
    long Version,
    string Name,
    string Login,
    string Status,
    string[] Roles,
    Guid? DepartmentId,
    Guid? ManagerId,
    Guid[] AllowedDepartmentIds);
