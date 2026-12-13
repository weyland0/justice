namespace Justice.Contracts;

public sealed record V1UserCreate(
    string Name,
    string Login,
    string InitialPassword,
    string[] Roles,
    Guid? DepartmentId,
    Guid? ManagerId,
    Guid[] AllowedDepartmentIds);
