using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Justice.Web.Api;

public sealed class DecimalStringConverter : JsonConverter<decimal>
{
    public override decimal Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o)
    {
        if (r.TokenType != JsonTokenType.String || !decimal.TryParse(
                r.GetString(),
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,
                out var d))
        {
            throw new JsonException("Decimal должен быть строкой с точкой.");
        }

        return d;
    }

    public override void Write(Utf8JsonWriter w, decimal x, JsonSerializerOptions o)
    {
        w.WriteStringValue(x.ToString("0.############################", CultureInfo.InvariantCulture));
    }
}
