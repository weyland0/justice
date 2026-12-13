namespace Justice.Contracts;

public sealed record V1AccessEdit(
    long Version,
    string Status,
    string[] Roles,
    Guid? DepartmentId,
    Guid? ManagerId,
    Guid[] AllowedDepartmentIds,
    string Reason);
