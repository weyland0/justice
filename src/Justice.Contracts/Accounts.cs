namespace Justice.Contracts;

public enum UserRole { Employee, Manager, Administrator, Director }
public enum AccountStatus { Pending, Active, Blocked }

public sealed record LoginRequest(string Login, string Password);
public sealed record RegistrationRequest(string Login, string DisplayName, string Password);
public sealed record UserDto(Guid Id, string Login, string DisplayName, UserRole Role,
    AccountStatus Status, Guid? DepartmentId, Guid? ManagerId);
public sealed record SessionDto(UserDto User, string AccessToken);
public sealed record DepartmentDto(Guid Id, string Name);
public sealed record UpdateAccountRequest(AccountStatus Status, UserRole Role, Guid? DepartmentId,
    Guid? ManagerId);
public sealed record AuditDto(DateTimeOffset OccurredAt, string ActorName, string Action,
    string Target, string Details);
public sealed record ApiError(string Code, string Message, string? Field = null);

public sealed class JusticeException(int statusCode, string code, string message, string? field = null)
    : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public ApiError Error { get; } = new(code, message, field);
}

public interface IAccounts
{
    Task<UserDto> SignInAsync(LoginRequest input, CancellationToken cancellationToken = default);
    Task RegisterAsync(RegistrationRequest input, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<UserDto>> ListAccountsAsync(Guid actor, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<DepartmentDto>> ListDepartmentsAsync(Guid actor, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<UserDto>> ListEmployeesAsync(Guid actor, CancellationToken cancellationToken = default);
    Task UpdateAsync(Guid actor, Guid userId, UpdateAccountRequest input, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AuditDto>> AccessAuditAsync(Guid actor, CancellationToken cancellationToken = default);
}
