namespace Justice.Contracts;

public interface IAccounts
{
    Task<UserDto> SignInAsync(LoginRequest input, CancellationToken cancellationToken = default);
    Task RegisterAsync(RegistrationRequest input, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<UserDto>> ListAccountsAsync(Guid actor, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<DepartmentDto>> ListDepartmentsAsync(Guid actor, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<UserDto>> ListEmployeesAsync(Guid actor, CancellationToken cancellationToken = default);
    Task UpdateAsync(
        Guid actor,
        Guid userId,
        UpdateAccountRequest input,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AuditDto>> AccessAuditAsync(Guid actor, CancellationToken cancellationToken = default);
}
