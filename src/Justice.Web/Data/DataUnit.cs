using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Justice.Web.Data;

public sealed class DataUnit(IDbContextTransaction? owned) : IAsyncDisposable
{
    public Task CommitAsync(CancellationToken cancellationToken = default)
    {
        return owned?.CommitAsync(cancellationToken) ?? Task.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        return owned?.DisposeAsync() ?? ValueTask.CompletedTask;
    }
}

public static class DataUnits
{
    public static Task<DataUnit> BeginUnitAsync(this JusticeDb db, CancellationToken cancellationToken = default)
    {
        return db.BeginUnitAsync(IsolationLevel.ReadCommitted, cancellationToken);
    }

    public static async Task<DataUnit> BeginUnitAsync(this JusticeDb db, IsolationLevel isolation, CancellationToken cancellationToken = default)
    {
        return new(db.Database.CurrentTransaction == null ? await db.Database.BeginTransactionAsync(isolation, cancellationToken) : null);
    }
}
