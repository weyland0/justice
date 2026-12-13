namespace Justice.Contracts;

public interface IScales
{
    Task<ScaleDto> ActiveScaleAsync(Guid actor, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ScaleDto>> ListScalesAsync(Guid actor, CancellationToken cancellationToken = default);
    Task<ScaleDto> CreateScaleAsync(Guid actor, CreateScaleRequest input, CancellationToken cancellationToken = default);
    Task<ScaleDto> PublishScaleAsync(
        Guid actor,
        Guid scaleId,
        PublishScaleRequest input,
        CancellationToken cancellationToken = default);
}
