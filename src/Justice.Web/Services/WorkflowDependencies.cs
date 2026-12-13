using Justice.Contracts;
using Justice.Web.Data;

namespace Justice.Web.Services;

public interface IAccess
{
    Task<Account> RequireAsync(Guid actor, CancellationToken cancellationToken, params UserRole[] roles);
}

public interface IScaleSelection
{
    Task<SelectedScale> SelectAsync(Guid optionId, DateTimeOffset at, CancellationToken cancellationToken);
}

public sealed record SelectedScale(Guid ScaleId, decimal Coefficient)
{
    public string AttributesJson { get; init; } = "{}";
}
