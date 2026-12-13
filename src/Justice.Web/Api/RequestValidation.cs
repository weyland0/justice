using System.Collections;
using System.Reflection;
using Justice.Contracts;

namespace Justice.Web.Api;

internal static class RequestValidation
{
    public static void Check(EndpointFilterInvocationContext context)
    {
        foreach (var value in context.Arguments)
            if (value is not null && value.GetType().Namespace == typeof(V1Register).Namespace)
            {
                Visit(value, "");
            }
    }

    private static void Visit(object value, string path)
    {
        if (value is string)
        {
            return;
        }

        if (value is IDictionary dictionary)
        {
            foreach (DictionaryEntry pair in dictionary)
            {
                if (pair.Value == null)
                {
                    throw V1Mapping.Invalid(path);
                }

                if (pair.Value is not string)
                {
                    Visit(pair.Value, path);
                }
            }

            return;
        }

        if (value is IEnumerable array)
        {
            foreach (var item in array)
            {
                if (item == null)
                {
                    throw V1Mapping.Invalid(path);
                }

                Visit(item, path);
            }

            return;
        }

        if (value.GetType().Namespace != typeof(V1Register).Namespace)
        {
            return;
        }

        var nullability = new NullabilityInfoContext();
        foreach (var property in value.GetType().GetProperties())
        {
            var field = string.IsNullOrEmpty(path) ? char.ToLowerInvariant(property.Name[0]) + property.Name[1..] : path + "." + property.Name;
            var item = property.GetValue(value);
            if (item == null)
            {
                if (nullability.Create(property).ReadState == NullabilityState.NotNull)
                {
                    throw V1Mapping.Invalid(field);
                }

                continue;
            }

            if (item is Guid id && id == Guid.Empty || item is long version && (property.Name is "Version" or "TaskVersion") && version < 1 || item is DateOnly date && date == default)
            {
                throw V1Mapping.Invalid(field);
            }

            if (item is decimal amount && (property.Name is "Salary" or "Bonus" or "Coefficient") && ((decimal.GetBits(amount)[3] >> 16) & 255) > (property.Name == "Coefficient" ? 4 : 2))
            {
                throw V1Mapping.Invalid(field);
            }

            Visit(item, field);
        }
    }
}
