using Justice.Contracts;
using Justice.Web.Application.Common;

namespace Justice.Web.Application.Scales;

internal static class ScaleDefinitionNormalizer
{
    public static ScaleDefinitionRequest Normalize(ScaleDefinitionRequest input)
    {
        var name = InputValidation.RequiredText(input.Name, 100, "name", "название шкалы");
        var missingDefinitions = input.AttributeDefinitions is not { Count: > 0 };
        var missingRules = input.Rules is not { Count: > 0 };
        if (missingDefinitions || missingRules)
        {
            throw IncompleteDefinition();
        }

        var definitions = input.AttributeDefinitions!.Select(NormalizeAttribute).ToArray();
        var rules = input.Rules!.Select(NormalizeRule).ToArray();
        return input with
        {
            Name = name,
            AttributeDefinitions = definitions,
            Rules = rules
        };
    }

    private static AttributeDefinition NormalizeAttribute(AttributeDefinition attribute)
    {
        if (attribute is null || attribute.Code is null || attribute.Values is null)
        {
            throw IncompleteDefinition();
        }

        var name = InputValidation.RequiredText(attribute.Name, 100, "attributeDefinitions", "название атрибута");
        var values = attribute.Values.Select(NormalizeValue).ToArray();
        return new AttributeDefinition(attribute.Code.Trim(), name, values);
    }

    private static AttributeValue NormalizeValue(AttributeValue value)
    {
        if (value is null || value.Code is null)
        {
            throw IncompleteDefinition();
        }

        var name = InputValidation.RequiredText(value.Name, 100, "attributeDefinitions", "название значения");
        return new AttributeValue(value.Code.Trim(), name);
    }

    private static ScaleRule NormalizeRule(ScaleRule rule)
    {
        if (rule is null || rule.Attributes is null || rule.Attributes.Any(pair => pair.Value is null))
        {
            throw IncompleteDefinition();
        }

        var attributes = new Dictionary<string, string>();
        foreach (var pair in rule.Attributes)
        {
            if (!attributes.TryAdd(pair.Key.Trim(), pair.Value.Trim()))
            {
                throw InputValidation.Error("rules", "Коды атрибутов повторяются.");
            }
        }

        return new ScaleRule(attributes, rule.Coefficient);
    }

    private static JusticeException IncompleteDefinition()
    {
        return InputValidation.Error("rules", "Укажите полное определение атрибутов и правил.");
    }
}
