using System.Text.Json;
using System.Text.RegularExpressions;
using Justice.Contracts;
using Justice.Web.Data;
using Justice.Web.Workflow;
using Microsoft.EntityFrameworkCore;
using Npgsql;
namespace Justice.Web.Services;

public sealed partial class ManagementService(JusticeDb db, IAccess access, TimeProvider clock, CompanyTime companyTime) : IManagement, IScaleSelection
{
    public async Task<ScaleDto> ActiveScaleAsync(Guid actor, CancellationToken cancellationToken = default)
    {
        await access.RequireAsync(actor, cancellationToken, UserRole.Manager);
        return ToScale(await GetActiveScaleAsync(clock.GetUtcNow(), cancellationToken));
    }
    public async Task<SelectedScale> SelectAsync(Guid optionId, DateTimeOffset at, CancellationToken ct)
    {
        var scale = await GetActiveScaleAsync(at, ct);
        ValidateStoredScale(scale);
        var option = scale.Options.Find(x => x.Id == optionId)
            ?? throw new JusticeException(409, "SCALE_CHANGED", "Действующая шкала изменилась.");
        return new SelectedScale(scale.Id, option.Coefficient) { AttributesJson = option.AttributesJson };
    }
    public async Task<Guid> SelectAttributesAsync(Dictionary<string, string> attributes, CancellationToken ct)
    {
        var scale = await GetActiveScaleAsync(clock.GetUtcNow(), ct);
        ValidateStoredScale(scale);
        var match = scale.Options.SingleOrDefault(x => Same(JsonSerializer.Deserialize<Dictionary<string, string>>(x.AttributesJson) ?? [], attributes));
        return match?.Id ?? throw AccountsService.Validation("attributes", "Укажите допустимое полное сочетание атрибутов.");
    }
    private static bool Same(Dictionary<string, string> a, Dictionary<string, string> b) => a.Count == b.Count && a.All(x => b.TryGetValue(x.Key, out var v) && v == x.Value);
    public async Task<IReadOnlyList<ScaleDto>> ListScalesAsync(Guid actor, CancellationToken cancellationToken = default)
    {
        var user = await access.RequireAsync(actor, cancellationToken, UserRole.Director, UserRole.Manager);
        var q = db.Set<ScaleVersion>().AsNoTracking().Include(x => x.Options).AsQueryable();
        if (!user.HasRole(UserRole.Director))
            q = q.Where(x => x.EffectiveAt != null);
        return (await q.OrderByDescending(x => x.EffectiveAt).ThenBy(x => x.Name).ToListAsync(cancellationToken)).Select(ToScale).ToArray();
    }
    public static IReadOnlyList<AttributeDefinition> DemoDefinitions => [
        new("NOVELTY","Новизна",[new("TYPICAL","Типовая"),new("NEW","Новая")]),
        new("QUALIFICATION","Квалификация",[new("BASIC","Базовая"),new("HIGH","Повышенная")])];
    public static IReadOnlyList<ScaleRule> DemoRules => [
        new(new(){{"NOVELTY","TYPICAL"},{"QUALIFICATION","BASIC"}},1m),
        new(new(){{"NOVELTY","NEW"},{"QUALIFICATION","BASIC"}},1.25m),
        new(new(){{"NOVELTY","TYPICAL"},{"QUALIFICATION","HIGH"}},1.5m),
        new(new(){{"NOVELTY","NEW"},{"QUALIFICATION","HIGH"}},1.75m)];
    public Task<ScaleDto> CreateScaleAsync(Guid actor, CreateScaleRequest input, CancellationToken cancellationToken = default)
    {
        // The web editor submits the same defined two-attribute model as the HTTP contract.
        var rules = input.Options.Select(x => new ScaleRule(new() { { "NOVELTY", NoveltyCode(x.Novelty) }, { "QUALIFICATION", QualificationCode(x.Qualification) } }, x.Coefficient)).ToArray();
        return SaveDefinitionAsync(actor, null, new(input.Name, DemoDefinitions, rules), cancellationToken);
    }
    private static string NoveltyCode(string value) => value switch { "Типовая" => "TYPICAL", "Новая" => "NEW", _ => value };
    private static string QualificationCode(string value) => value switch { "Базовая" => "BASIC", "Повышенная" => "HIGH", _ => value };
    public async Task<ScaleDto> SaveDefinitionAsync(Guid actor, Guid? id, ScaleDefinitionRequest input, CancellationToken ct = default)
    {
        await access.RequireAsync(actor, ct, UserRole.Director);
        var name = AccountsService.Required(input.Name, 100, "name", "название шкалы");
        if (input.AttributeDefinitions is not { Count: > 0 } || input.Rules is not { Count: > 0 } || input.AttributeDefinitions.Any(a => a == null || a.Code == null || a.Values == null || a.Values.Any(v => v == null || v.Code == null)) || input.Rules.Any(r => r == null || r.Attributes == null || r.Attributes.Any(p => p.Value == null)))
            throw AccountsService.Validation("rules", "Укажите полное определение атрибутов и правил.");
        var definitions = input.AttributeDefinitions.Select(a => new AttributeDefinition(a.Code.Trim(), AccountsService.Required(a.Name, 100, "attributeDefinitions", "название атрибута"), a.Values.Select(v => new AttributeValue(v.Code.Trim(), AccountsService.Required(v.Name, 100, "attributeDefinitions", "название значения"))).ToArray())).ToArray();
        var rules = input.Rules.Select(r => { var attributes = new Dictionary<string, string>(); foreach (var pair in r.Attributes) { if (!attributes.TryAdd(pair.Key.Trim(), pair.Value.Trim())) throw AccountsService.Validation("rules", "Коды атрибутов повторяются."); } return new ScaleRule(attributes, r.Coefficient); }).ToArray();
        input = input with
        {
            Name = name,
            AttributeDefinitions = definitions,
            Rules = rules
        };
        ValidateDefinition(input);
        var scale = id.HasValue ? await db.Set<ScaleVersion>().Include(x => x.Options).SingleOrDefaultAsync(x => x.Id == id, ct) : null;
        if (id.HasValue && scale == null)
            throw new JusticeException(404, "NOT_FOUND", "Шкала не найдена.");
        var before = scale != null ? ToScale(scale) : null;
        if (scale != null)
        {
            WorkflowRules.CheckVersion(scale.Version, input.Version);
            if (scale.EffectiveAt != null)
                throw new JusticeException(409, "SCALE_APPROVED", "Утверждённая шкала неизменяема.");
            db.RemoveRange(scale.Options);
            scale.Options = [];
            scale.Version++;
        }
        else
        {
            scale = new ScaleVersion { Id = Guid.NewGuid(), AuthorId = actor };
            db.Add(scale);
        }
        scale.Name = name;
        scale.AttributeDefinitionsJson = JsonSerializer.Serialize(input.AttributeDefinitions);
        scale.Options = input.Rules.Select((rule, index) => new ScaleOption { Id = Guid.NewGuid(), ScaleId = scale.Id, AttributesJson = JsonSerializer.Serialize(rule.Attributes), Novelty = rule.Attributes.GetValueOrDefault("NOVELTY") ?? index.ToString(), Qualification = rule.Attributes.GetValueOrDefault("QUALIFICATION") ?? "", Coefficient = rule.Coefficient }).ToList();
        AddManagementAudit(actor, id.HasValue ? "Изменён проект шкалы" : "Создан проект шкалы", scale.Id.ToString("D"), JsonSerializer.Serialize(new
        {
            before,
            after = ToScale(scale)
        }));
        await db.SaveChangesAsync(ct);
        return ToScale(scale);
    }
    private static void ValidateDefinition(ScaleDefinitionRequest input)
    {
        if (input.AttributeDefinitions is not { Count: > 0 } || input.Rules is not { Count: > 0 })
            throw AccountsService.Validation("rules", "Укажите атрибуты и все сочетания правил.");
        var codes = new HashSet<string>(StringComparer.Ordinal);
        long combinations = 1;
        foreach (var attribute in input.AttributeDefinitions)
        {
            Code(attribute.Code);
            AccountsService.Required(attribute.Name, 100, "attributeDefinitions", "название атрибута");
            if (!codes.Add(attribute.Code) || attribute.Values is not { Count: > 0 })
                throw AccountsService.Validation("attributeDefinitions", "Атрибуты должны быть уникальными и иметь значения.");
            var values = new HashSet<string>(StringComparer.Ordinal);
            foreach (var value in attribute.Values)
            {
                Code(value.Code);
                AccountsService.Required(value.Name, 100, "attributeDefinitions", "название значения");
                if (!values.Add(value.Code))
                    throw AccountsService.Validation("attributeDefinitions", "Значения не должны повторяться.");
            }
            combinations *= attribute.Values.Count;
            if (combinations > 10000)
                throw AccountsService.Validation("rules", "Слишком много сочетаний атрибутов.");
        }
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rule in input.Rules)
        {
            if (rule.Attributes.Count != codes.Count || input.AttributeDefinitions.Any(a => !rule.Attributes.TryGetValue(a.Code, out var v) || !a.Values.Any(x => x.Code == v)))
                throw AccountsService.Validation("rules", "Правило должно содержать допустимые значения всех атрибутов.");
            if (rule.Coefficient <= 0 || rule.Coefficient > 99999999.9999m || ((decimal.GetBits(rule.Coefficient)[3] >> 16) & 255) > 4)
                throw AccountsService.Validation("coefficient", "Коэффициент: положительное decimal(12,4), без округления входа.");
            var key = JsonSerializer.Serialize(rule.Attributes.OrderBy(x => x.Key, StringComparer.Ordinal).ToArray());
            if (!seen.Add(key))
                throw AccountsService.Validation("rules", "Сочетание повторяется.");
        }
        if (seen.Count != combinations)
            throw AccountsService.Validation("rules", "Для каждого сочетания требуется ровно одно правило.");
    }
    private static void ValidateStoredScale(ScaleVersion scale)
    {
        try
        {
            ValidateDefinition(new(scale.Name, JsonSerializer.Deserialize<AttributeDefinition[]>(scale.AttributeDefinitionsJson) ?? [], scale.Options.Select(o => new ScaleRule(JsonSerializer.Deserialize<Dictionary<string, string>>(o.AttributesJson) ?? [], o.Coefficient)).ToArray()));
        }
        catch (JusticeException) { throw new JusticeException(409, "SCALE_REPLACEMENT_REQUIRED", "Старая шкала неполна. Руководитель должен утвердить новую версию; прежние задачи и коэффициенты сохраняются."); }
    }
    private static void Code(string value)
    {
        if (!Regex.IsMatch(value ?? "", @"\A[A-Za-z0-9_]{1,32}\z"))
            throw AccountsService.Validation("code", "Код: 1–32 латинских буквы, цифры или подчёркивание.");
    }
    public async Task<ScaleDto> PublishScaleAsync(Guid actor, Guid scaleId, PublishScaleRequest input, CancellationToken cancellationToken = default)
    {
        await access.RequireAsync(actor, cancellationToken, UserRole.Director);
        await using var tx = await db.BeginUnitAsync(cancellationToken);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(746502)", cancellationToken);
        var scale = await db.Set<ScaleVersion>().Include(x => x.Options).SingleOrDefaultAsync(x => x.Id == scaleId, cancellationToken) ?? throw new JusticeException(404, "NOT_FOUND", "Шкала не найдена.");
        WorkflowRules.CheckVersion(scale.Version, input.Version);
        if (scale.EffectiveAt != null)
            throw new JusticeException(409, "SCALE_APPROVED", "Шкала уже утверждена.");
        var now = Milliseconds(clock.GetUtcNow());
        var effective = input.EffectiveAt == default ? now : Milliseconds(input.EffectiveAt);
        if (effective < now)
            throw AccountsService.Validation("effectiveFromUtc", "Начало не может быть раньше утверждения.");
        if (await db.Set<ScaleVersion>().AnyAsync(x => x.EffectiveAt == effective, cancellationToken))
            throw new JusticeException(409, "SCALE_COLLISION", "Этот момент уже занят другой версией.");
        ValidateDefinition(new(scale.Name, JsonSerializer.Deserialize<AttributeDefinition[]>(scale.AttributeDefinitionsJson) ?? [], scale.Options.Select(x => new ScaleRule(JsonSerializer.Deserialize<Dictionary<string, string>>(x.AttributesJson) ?? [], x.Coefficient)).ToArray()));
        scale.EffectiveAt = effective;
        scale.ApprovedAt = now;
        scale.ApprovedBy = actor;
        scale.Version++;
        AddManagementAudit(actor, "Утверждена шкала", scale.Id.ToString("D"), JsonSerializer.Serialize(new
        {
            effectiveFromUtc = effective,
            approvedAt = now,
            approvedBy = actor
        }));
        await db.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
        return ToScale(scale);
    }
    private async Task<ScaleVersion> GetActiveScaleAsync(DateTimeOffset now, CancellationToken ct) => await db.Set<ScaleVersion>().AsNoTracking().Include(x => x.Options).Where(x => x.EffectiveAt <= now).OrderByDescending(x => x.EffectiveAt).FirstOrDefaultAsync(ct) ?? throw new JusticeException(409, "NO_ACTIVE_SCALE", "Нет действующей утверждённой шкалы.");
    private static ScaleDto ToScale(ScaleVersion x) => new(x.Id, x.Name, x.EffectiveAt, x.Options.Select(o => new ScaleOptionDto(o.Id, o.Novelty, o.Qualification, o.Coefficient) { Attributes = JsonSerializer.Deserialize<Dictionary<string, string>>(o.AttributesJson) ?? [] }).ToArray()) { Version = x.Version, AuthorId = x.AuthorId, ApprovedAt = x.ApprovedAt, AttributeDefinitions = JsonSerializer.Deserialize<AttributeDefinition[]>(x.AttributeDefinitionsJson) ?? [] };
    private void AddManagementAudit(Guid actor, string action, string target, string details) => db.Audit.Add(new AuditEntry { ActorId = actor, OccurredAt = clock.GetUtcNow(), Area = "management", Action = action, Target = target, Details = details });
    private static DateTimeOffset Milliseconds(DateTimeOffset x) => new(x.UtcTicks - x.UtcTicks % TimeSpan.TicksPerMillisecond, TimeSpan.Zero);
}
public sealed class CompanyTime(IConfiguration configuration)
{
    public TimeZoneInfo Zone { get; } = TimeZoneInfo.FindSystemTimeZoneById(configuration["Justice:TimeZone"] ?? "Europe/Moscow");
    public DateTimeOffset StartOfDay(DateOnly date) => new(TimeZoneInfo.ConvertTimeToUtc(date.ToDateTime(TimeOnly.MinValue), Zone));
}
