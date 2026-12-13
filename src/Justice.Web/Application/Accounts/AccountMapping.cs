using Justice.Contracts;
using Justice.Web.Data;

namespace Justice.Web.Application.Accounts;

internal static class AccountMapping
{
    internal static UserDto ToDto(Account user, Guid[]? allowed = null)
    {
        return new(user.Id, user.Login, user.DisplayName, user.Role, user.Status, user.DepartmentId, user.ManagerId)
        {
            Version = user.Version,
            Roles = user.Roles,
            AllowedDepartmentIds = allowed ?? [],
            RequirePasswordChange = user.RequirePasswordChange
        };
    }
}
