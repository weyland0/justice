namespace Justice.Web.Application.Abstractions;

public interface IScaleSelection
{
    Task<SelectedScale> SelectAsync(Guid optionId, DateTimeOffset at, CancellationToken cancellationToken);
}
