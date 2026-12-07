using Justice.Contracts;
using Justice.Web.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Justice.Web.Services;

public sealed partial class ManagementService(JusticeDb db, IAccess access, TimeProvider clock,
    CompanyTime companyTime) : IManagement, IScaleSelection
{
    public async Task<ScaleDto> ActiveScaleAsync(Guid actor, CancellationToken cancellationToken = default)
    {
        await access.RequireAsync(actor, cancellationToken, UserRole.Manager);
        return ToScale(await GetActiveScaleAsync(clock.GetUtcNow(), cancellationToken));
    }

    public async Task<SelectedScale> SelectAsync(Guid optionId, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var scale = await GetActiveScaleAsync(at, cancellationToken);
        var option = scale.Options.Find(item => item.Id == optionId)
            ?? throw new JusticeException(409, "scale_changed", "Действующая шкала изменилась. Выберите сложность снова.", "scaleOptionId");
        return new SelectedScale(scale.Id, option.Coefficient);
    }

    public async Task<IReadOnlyList<ScaleDto>> ListScalesAsync(Guid actor, CancellationToken cancellationToken = default)
    {
        await access.RequireAsync(actor, cancellationToken, UserRole.Director);
        return (await db.Set<ScaleVersion>().AsNoTracking().Include(scale => scale.Options)
            .OrderByDescending(scale => scale.EffectiveAt).ThenBy(scale => scale.Name)
            .ToListAsync(cancellationToken)).ConvertAll(ToScale);
    }

    public async Task<ScaleDto> CreateScaleAsync(Guid actor, CreateScaleRequest input, CancellationToken cancellationToken = default)
    {
        await access.RequireAsync(actor, cancellationToken, UserRole.Director);
        var name = AccountsService.Required(input.Name, 200, "name", "название шкалы");
        if (input.Options is not { Count: > 0 })
            throw AccountsService.Validation("options", "Добавьте хотя бы одно сочетание атрибутов.");

        var scale = new ScaleVersion { Id = Guid.NewGuid(), Name = name, AuthorId = actor };
        var combinations = new HashSet<(string Novelty, string Qualification)>();
        foreach (var option in input.Options)
        {
            var novelty = AccountsService.Required(option.Novelty, 100, "options", "уровень новизны");
            var qualification = AccountsService.Required(option.Qualification, 100, "options", "квалификацию");
            if (option.Coefficient <= 0)
                throw AccountsService.Validation("options", "Коэффициент сложности должен быть положительным.");
            if (!combinations.Add((novelty.ToUpperInvariant(), qualification.ToUpperInvariant())))
                throw AccountsService.Validation("options", "Каждое сочетание атрибутов должно встречаться один раз.");
            scale.Options.Add(new ScaleOption
            {
                Id = Guid.NewGuid(), ScaleId = scale.Id, Novelty = novelty, Qualification = qualification,
                Coefficient = option.Coefficient
            });
        }

        db.Add(scale);
        AddManagementAudit(actor, "Создана версия шкалы", scale.Name, "");
        await db.SaveChangesAsync(cancellationToken);
        return ToScale(scale);
    }

    public async Task<ScaleDto> PublishScaleAsync(Guid actor, Guid scaleId, PublishScaleRequest input,
        CancellationToken cancellationToken = default)
    {
        await access.RequireAsync(actor, cancellationToken, UserRole.Director);
        var scale = await db.Set<ScaleVersion>().Include(item => item.Options)
            .SingleOrDefaultAsync(item => item.Id == scaleId, cancellationToken)
            ?? throw new JusticeException(404, "scale_not_found", "Версия шкалы не найдена.");
        if (scale.EffectiveAt is not null)
            throw new JusticeException(409, "scale_already_published", "Эта версия шкалы уже утверждена.");
        if (input.EffectiveAt == default)
            throw AccountsService.Validation("effectiveAt", "Укажите дату вступления в силу.");

        scale.EffectiveAt = input.EffectiveAt.ToUniversalTime();
        AddManagementAudit(actor, "Утверждена версия шкалы", scale.Name, scale.EffectiveAt.Value.ToString("O"));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new JusticeException(409, "scale_collision", "Версия шкалы с такой датой действия уже утверждена.");
        }
        return ToScale(scale);
    }

    private async Task<ScaleVersion> GetActiveScaleAsync(DateTimeOffset now, CancellationToken ct) =>
        await db.Set<ScaleVersion>().AsNoTracking().Include(scale => scale.Options)
            .Where(scale => scale.EffectiveAt <= now).OrderByDescending(scale => scale.EffectiveAt)
            .FirstOrDefaultAsync(ct)
        ?? throw new JusticeException(409, "no_active_scale", "Руководитель ещё не утвердил действующую шкалу сложности.");

    private static ScaleDto ToScale(ScaleVersion scale) =>
        new(scale.Id, scale.Name, scale.EffectiveAt, scale.Options.OrderBy(option => option.Novelty)
            .ThenBy(option => option.Qualification)
            .Select(option => new ScaleOptionDto(option.Id, option.Novelty, option.Qualification, option.Coefficient)).ToArray());

    private void AddManagementAudit(Guid actor, string action, string target, string details) =>
        db.Audit.Add(new AuditEntry
        {
            ActorId = actor, OccurredAt = clock.GetUtcNow(), Area = "management",
            Action = action, Target = target, Details = details
        });
}

public sealed class CompanyTime(IConfiguration configuration)
{
    public TimeZoneInfo Zone { get; } =
        TimeZoneInfo.FindSystemTimeZoneById(configuration["Justice:TimeZone"] ?? "Europe/Moscow");

    public DateTimeOffset StartOfDay(DateOnly date) =>
        new(TimeZoneInfo.ConvertTimeToUtc(date.ToDateTime(TimeOnly.MinValue), Zone));
}
