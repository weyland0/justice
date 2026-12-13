using System.Text.Json;

namespace Justice.Web.Application.Common;

public sealed record MutationOutcome(JsonElement Body, int StatusCode);
