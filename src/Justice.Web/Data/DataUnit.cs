using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
namespace Justice.Web.Data;

public sealed class DataUnit(IDbContextTransaction? owned) : IAsyncDisposable
{
    public Task CommitAsync(CancellationToken ct = default) => owned?.CommitAsync(ct) ?? Task.CompletedTask;
    public ValueTask DisposeAsync() => owned?.DisposeAsync() ?? ValueTask.CompletedTask;
}
public static class DataUnits
{
    public static Task<DataUnit> BeginUnitAsync(this JusticeDb db, CancellationToken ct = default) => db.BeginUnitAsync(IsolationLevel.ReadCommitted, ct);
    public static async Task<DataUnit> BeginUnitAsync(this JusticeDb db, IsolationLevel isolation, CancellationToken ct = default) => new(db.Database.CurrentTransaction == null ? await db.Database.BeginTransactionAsync(isolation, ct) : null);
}
