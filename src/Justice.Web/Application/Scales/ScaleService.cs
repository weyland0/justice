using System.Text.Json;
using Justice.Contracts;
using Justice.Web.Application.Abstractions;
using Justice.Web.Application.Common;
using Justice.Web.Data;
using Justice.Web.Workflow;
using Microsoft.EntityFrameworkCore;

namespace Justice.Web.Application.Scales;

/// <summary>Сценарии шкал сложности: выбор действующей версии, сохранение проекта и утверждение.</summary>
public sealed class ScaleService(JusticeDb db, IAccess access, TimeProvider clock, ManagementAudit audit) : IScales, IScaleSelection
{
    public async Task<ScaleDto> ActiveScaleAsync(Guid actor, CancellationToken cancellationToken = default)
    {
        await access.RequireAsync(actor, cancellationToken, UserRole.Manager);
        return ScaleMapping.ToDto(await GetActiveScaleAsync(clock.GetUtcNow(), cancellationToken));
    }

    public async Task<SelectedScale> SelectAsync(Guid optionId, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var scale = await GetActiveScaleAsync(at, cancellationToken);
        ScaleDefinitionValidator.ValidateStored(scale);
        var option = scale.Options.Find(x => x.Id == optionId) ?? throw new JusticeException(409, "SCALE_CHANGED", "Действующая шкала изменилась.");
        return new SelectedScale(scale.Id, option.Coefficient)
        {
            AttributesJson = option.AttributesJson
        };
    }

    public async Task<Guid> SelectAttributesAsync(Dictionary<string, string> attributes, CancellationToken cancellationToken)
    {
        var scale = await GetActiveScaleAsync(clock.GetUtcNow(), cancellationToken);
        ScaleDefinitionValidator.ValidateStored(scale);
        var match = scale.Options.SingleOrDefault(x => Same(JsonSerializer.Deserialize<Dictionary<string, string>>(x.AttributesJson) ?? [], attributes));
        return match?.Id ?? throw InputValidation.Error("attributes", "Укажите допустимое полное сочетание атрибутов.");
    }

    private static bool Same(Dictionary<string, string> a, Dictionary<string, string> b)
    {
        return a.Count == b.Count && a.All(x => b.TryGetValue(x.Key, out var v) && v == x.Value);
    }

    public async Task<IReadOnlyList<ScaleDto>> ListScalesAsync(Guid actor, CancellationToken cancellationToken = default)
    {
        var user = await access.RequireAsync(actor, cancellationToken, UserRole.Director, UserRole.Manager);
        var q = db.Set<ScaleVersion>().AsNoTracking().Include(x => x.Options).AsQueryable();
        if (!user.HasRole(UserRole.Director))
        {
            q = q.Where(x => x.EffectiveAt != null);
        }

        return (await q.OrderByDescending(x => x.EffectiveAt).ThenBy(x => x.Name).ToListAsync(cancellationToken)).Select(ScaleMapping.ToDto).ToArray();
    }

    public Task<ScaleDto> CreateScaleAsync(Guid actor, CreateScaleRequest input, CancellationToken cancellationToken = default)
    {
        // The web editor submits the same defined two-attribute model as the HTTP contract.
        var rules = input.Options
        .Select(x => new ScaleRule(new() {
                    {
                        "NOVELTY",
                        NoveltyCode(x.Novelty)
                    },
                    {
                        "QUALIFICATION",
                        QualificationCode(x.Qualification)
                    }
                }, x.Coefficient)).ToArray();
        return SaveDefinitionAsync(actor, null, new(input.Name, DemoScaleDefinition.Attributes, rules), cancellationToken);
    }

    private static string NoveltyCode(string value)
    {
        return value switch
        {
            "Типовая" => "TYPICAL",
            "Новая" => "NEW",
            _ => value
        };
    }

    private static string QualificationCode(string value)
    {
        return value switch
        {
            "Базовая" => "BASIC",
            "Повышенная" => "HIGH",
            _ => value
        };
    }

    public async Task<ScaleDto> SaveDefinitionAsync(
        Guid actor,
        Guid? id,
        ScaleDefinitionRequest input,
        CancellationToken cancellationToken = default)
    {
        await access.RequireAsync(actor, cancellationToken, UserRole.Director);
        input = ScaleDefinitionNormalizer.Normalize(input);
        var name = input.Name;
        ScaleDefinitionValidator.Validate(input);
        var scale = id.HasValue ? await db.Set<ScaleVersion>().Include(x => x.Options).SingleOrDefaultAsync(x => x.Id == id, cancellationToken) : null;
        if (id.HasValue && scale == null)
        {
            throw new JusticeException(404, "NOT_FOUND", "Шкала не найдена.");
        }

        var before = scale != null ? ScaleMapping.ToDto(scale) : null;
        if (scale != null)
        {
            WorkflowRules.CheckVersion(scale.Version, input.Version);
            if (scale.EffectiveAt != null)
            {
                throw new JusticeException(409, "SCALE_APPROVED", "Утверждённая шкала неизменяема.");
            }

            db.RemoveRange(scale.Options);
            scale.Options = [];
            scale.Version++;
        }
        else
        {
            scale = new ScaleVersion
            {
                Id = Guid.NewGuid(),
                AuthorId = actor
            };
            db.Add(scale);
        }

        scale.Name = name;
        scale.AttributeDefinitionsJson = JsonSerializer.Serialize(input.AttributeDefinitions);
        scale.Options = input.Rules
        .Select((rule, index) => new ScaleOption
        {
            Id = Guid.NewGuid(),
            ScaleId = scale.Id,
            AttributesJson = JsonSerializer.Serialize(rule.Attributes),
            Novelty = rule.Attributes.GetValueOrDefault("NOVELTY") ?? index.ToString(),
            Qualification = rule.Attributes.GetValueOrDefault("QUALIFICATION") ?? "",
            Coefficient = rule.Coefficient
        }).ToList();
        audit.Record(
            actor,
            id.HasValue ? "Изменён проект шкалы" : "Создан проект шкалы",
            scale.Id.ToString("D"),
            JsonSerializer.Serialize(new
            {
                before,
                after = ScaleMapping.ToDto(scale)
            }));
        await db.SaveChangesAsync(cancellationToken);
        return ScaleMapping.ToDto(scale);
    }

    public async Task<ScaleDto> PublishScaleAsync(
        Guid actor,
        Guid scaleId,
        PublishScaleRequest input,
        CancellationToken cancellationToken = default)
    {
        await access.RequireAsync(actor, cancellationToken, UserRole.Director);
        await using var tx = await db.BeginUnitAsync(cancellationToken);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(746502)", cancellationToken);
        var scale = await db.Set<ScaleVersion>().Include(x => x.Options).SingleOrDefaultAsync(x => x.Id == scaleId, cancellationToken) ?? throw new JusticeException(404, "NOT_FOUND", "Шкала не найдена.");
        WorkflowRules.CheckVersion(scale.Version, input.Version);
        if (scale.EffectiveAt != null)
        {
            throw new JusticeException(409, "SCALE_APPROVED", "Шкала уже утверждена.");
        }

        var now = Milliseconds(clock.GetUtcNow());
        var effective = input.EffectiveAt == default ? now : Milliseconds(input.EffectiveAt);
        if (effective < now)
        {
            throw InputValidation.Error("effectiveFromUtc", "Начало не может быть раньше утверждения.");
        }

        if (await db.Set<ScaleVersion>().AnyAsync(x => x.EffectiveAt == effective, cancellationToken))
        {
            throw new JusticeException(409, "SCALE_COLLISION", "Этот момент уже занят другой версией.");
        }

        ScaleDefinitionValidator.Validate(new(
                scale.Name,
                JsonSerializer.Deserialize<AttributeDefinition[]>(scale.AttributeDefinitionsJson) ?? [],
                scale.Options
                .Select(x => new ScaleRule(JsonSerializer.Deserialize<Dictionary<string, string>>(x.AttributesJson) ?? [], x.Coefficient)).ToArray()));
        scale.EffectiveAt = effective;
        scale.ApprovedAt = now;
        scale.ApprovedBy = actor;
        scale.Version++;
        audit.Record(
            actor,
            "Утверждена шкала",
            scale.Id.ToString("D"),
            JsonSerializer.Serialize(new
            {
                effectiveFromUtc = effective,
                approvedAt = now,
                approvedBy = actor
            }));
        await db.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
        return ScaleMapping.ToDto(scale);
    }

    private async Task<ScaleVersion> GetActiveScaleAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var scale = await db.Set<ScaleVersion>()
            .AsNoTracking()
            .Include(version => version.Options)
            .Where(version => version.EffectiveAt <= now)
            .OrderByDescending(version => version.EffectiveAt)
            .FirstOrDefaultAsync(cancellationToken);
        return scale ?? throw new JusticeException(409, "NO_ACTIVE_SCALE", "Нет действующей утверждённой шкалы.");
    }

    private static DateTimeOffset Milliseconds(DateTimeOffset x)
    {
        return new(x.UtcTicks - x.UtcTicks % TimeSpan.TicksPerMillisecond, TimeSpan.Zero);
    }
}
