using Justice.Contracts;
using Justice.Web.Data;

namespace Justice.Web.Application.Abstractions;

public interface IAccess
{
    Task<Account> RequireAsync(Guid actor, CancellationToken cancellationToken, params UserRole[] roles);
}
