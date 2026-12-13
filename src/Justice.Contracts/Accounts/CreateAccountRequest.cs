namespace Justice.Contracts;

public sealed record CreateAccountRequest(
    string Name,
    string Login,
    string InitialPassword,
    UserRole[] Roles,
    Guid? DepartmentId,
    Guid? ManagerId,
    Guid[] AllowedDepartmentIds);
