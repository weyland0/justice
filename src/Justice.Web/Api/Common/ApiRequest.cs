using Justice.Contracts;
using Justice.Web.Application.Common;
using Justice.Web.Infrastructure.Authentication;
using Microsoft.EntityFrameworkCore;

namespace Justice.Web.Api;

internal static class ApiRequest
{
    public static Guid CurrentUserId(HttpContext h)
    {
        return WebSession.Actor(h.User);
    }

    public static Guid IdempotencyKey(HttpContext h)
    {
        return Guid.TryParse(h.Request.Headers["Idempotency-Key"], out var id) && id != Guid.Empty ? id : throw new JusticeException(400, "IDEMPOTENCY_KEY_REQUIRED", "Укажите UUID в Idempotency-Key.");
    }

    public static IResult ToHttpResponse(MutationOutcome x)
    {
        return Results.Json(x.Body, statusCode: x.StatusCode);
    }

    public static (int Page, int Size) ReadPagination(HttpRequest r)
    {
        int Number(string key, int fallback) => !r.Query.ContainsKey(key) ? fallback : int.TryParse(r.Query[key], out var n) ? n : throw V1Mapping.Invalid(key);
        var page = Number("page", 1);
        var size = Number("pageSize", 50);
        if (page < 1 || size < 1 || size > 100)
        {
            throw V1Mapping.Invalid("page");
        }

        return (page, size);
    }

    public static PageResult<T> Paginate<T>(HttpRequest r, IReadOnlyList<T> items)
    {
        var (p, s) = ReadPagination(r);
        return new((long)(p - 1) * s >= items.Count ? [] : items.Skip((p - 1) * s).Take(s).ToArray(), p, s, items.Count);
    }

    public static DateOnly? OptionalDate(HttpContext h, string key)
    {
        return !h.Request.Query.ContainsKey(key) ? null : DateOnly.TryParseExact(h.Request.Query[key], "yyyy-MM-dd", out var value) && value != default ? value : throw V1Mapping.Invalid(key);
    }

    public static DateOnly RequiredDate(HttpContext h, string key)
    {
        return OptionalDate(h, key) ?? throw V1Mapping.Invalid(key);
    }

    public static Guid? OptionalId(HttpContext h, string key)
    {
        return !h.Request.Query.ContainsKey(key) ? null : Guid.TryParse(h.Request.Query[key], out var id) && id != Guid.Empty ? id : throw V1Mapping.Invalid(key);
    }

    public static Guid[]? OptionalIds(HttpContext h, string key)
    {
        return !h.Request.Query.ContainsKey(key) ? null : h.Request.Query[key].SelectMany(x => (x ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
        .Select(x => Guid.TryParse(x, out var g) && g != Guid.Empty ? g : throw V1Mapping.Invalid(key)).Distinct().ToArray();
    }

    public static DateTimeOffset? OptionalUtcInstant(HttpContext h, string key)
    {
        return !h.Request.Query.ContainsKey(key) ? null : DateTimeOffset.TryParse(h.Request.Query[key], out var x) ? x.ToUniversalTime() : throw V1Mapping.Invalid(key);
    }
}
