using System.Text.Json;
using System.Text.RegularExpressions;
using Justice.Contracts;
using Justice.Web.Application.Common;
using Justice.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Justice.Web.Application.Scales;

internal static class ScaleDefinitionValidator
{
    public static void Validate(ScaleDefinitionRequest input)
    {
        if (input.AttributeDefinitions is not { Count: > 0 } || input.Rules is not { Count: > 0 })
        {
            throw InputValidation.Error("rules", "Укажите атрибуты и все сочетания правил.");
        }

        var codes = new HashSet<string>(StringComparer.Ordinal);
        long combinations = 1;
        foreach (var attribute in input.AttributeDefinitions)
        {
            Code(attribute.Code);
            InputValidation.RequiredText(attribute.Name, 100, "attributeDefinitions", "название атрибута");
            if (!codes.Add(attribute.Code) || attribute.Values is not { Count: > 0 })
            {
                throw InputValidation.Error("attributeDefinitions", "Атрибуты должны быть уникальными и иметь значения.");
            }

            var values = new HashSet<string>(StringComparer.Ordinal);
            foreach (var value in attribute.Values)
            {
                Code(value.Code);
                InputValidation.RequiredText(value.Name, 100, "attributeDefinitions", "название значения");
                if (!values.Add(value.Code))
                {
                    throw InputValidation.Error("attributeDefinitions", "Значения не должны повторяться.");
                }
            }

            combinations *= attribute.Values.Count;
            if (combinations > 10000)
            {
                throw InputValidation.Error("rules", "Слишком много сочетаний атрибутов.");
            }
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rule in input.Rules)
        {
            if (rule.Attributes.Count != codes.Count || input.AttributeDefinitions.Any(a => !rule.Attributes.TryGetValue(a.Code, out var v) || !a.Values.Any(x => x.Code == v)))
            {
                throw InputValidation.Error("rules", "Правило должно содержать допустимые значения всех атрибутов.");
            }

            if (rule.Coefficient <= 0 || rule.Coefficient > 99999999.9999m || ((decimal.GetBits(rule.Coefficient)[3] >> 16) & 255) > 4)
            {
                throw InputValidation.Error("coefficient", "Коэффициент: положительное decimal(12,4), без округления входа.");
            }

            var key = JsonSerializer.Serialize(rule.Attributes.OrderBy(x => x.Key, StringComparer.Ordinal).ToArray());
            if (!seen.Add(key))
            {
                throw InputValidation.Error("rules", "Сочетание повторяется.");
            }
        }

        if (seen.Count != combinations)
        {
            throw InputValidation.Error("rules", "Для каждого сочетания требуется ровно одно правило.");
        }
    }

    public static void ValidateStored(ScaleVersion scale)
    {
        try
        {
            Validate(new(
                    scale.Name,
                    JsonSerializer.Deserialize<AttributeDefinition[]>(scale.AttributeDefinitionsJson) ?? [],
                    scale.Options
                    .Select(o => new ScaleRule(JsonSerializer.Deserialize<Dictionary<string, string>>(o.AttributesJson) ?? [], o.Coefficient)).ToArray()));
        }
        catch (JusticeException)
        {
            throw new JusticeException(
                409,
                "SCALE_REPLACEMENT_REQUIRED",
                "Старая шкала неполна. Руководитель должен утвердить новую версию; прежние задачи и коэффициенты сохраняются.");
        }
    }

    private static void Code(string value)
    {
        if (!Regex.IsMatch(value ?? "", @"\A[A-Za-z0-9_]{1,32}\z"))
        {
            throw InputValidation.Error("code", "Код: 1–32 латинских буквы, цифры или подчёркивание.");
        }
    }
}
