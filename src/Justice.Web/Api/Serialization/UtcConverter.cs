using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Justice.Web.Api;

public sealed class UtcConverter : JsonConverter<DateTimeOffset>
{
    public override DateTimeOffset Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o)
    {
        var s = r.GetString();
        if (s == null || !s.EndsWith('Z') || !DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var x))
        {
            throw new JsonException("Ожидается момент UTC с Z.");
        }

        return x.ToUniversalTime();
    }

    public override void Write(Utf8JsonWriter w, DateTimeOffset x, JsonSerializerOptions o)
    {
        w.WriteStringValue(x.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture));
    }
}
