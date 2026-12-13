using System.Text.Json;
using Justice.Contracts;
using Justice.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Justice.Web.Application.Scales;

internal static class ScaleMapping
{
    public static ScaleDto ToDto(ScaleVersion x)
    {
        return new(
            x.Id,
            x.Name,
            x.EffectiveAt,
            x.Options
            .Select(o => new ScaleOptionDto(o.Id, o.Novelty, o.Qualification, o.Coefficient) { Attributes = JsonSerializer.Deserialize<Dictionary<string, string>>(o.AttributesJson) ?? [] }).ToArray())
        {
            Version = x.Version,
            AuthorId = x.AuthorId,
            ApprovedAt = x.ApprovedAt,
            AttributeDefinitions = JsonSerializer.Deserialize<AttributeDefinition[]>(x.AttributeDefinitionsJson) ?? []
        };
    }
}
