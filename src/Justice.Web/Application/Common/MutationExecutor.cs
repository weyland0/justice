using System.Security.Cryptography;
using System.Text.Json;
using Justice.Contracts;
using Justice.Web.Application.Abstractions;
using Justice.Web.Data;
using Justice.Web.Workflow;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Justice.Web.Application.Common;

/// <summary>Общая оболочка изменений из API и веб-форм: повторный запрос не создает вторую операцию.</summary>
public sealed class MutationExecutor(JusticeDb db, IAccess access, IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions> options)
{
    public async Task<MutationOutcome> RunAsync<T>(
        Guid actor,
        Guid key,
        string operation,
        object payload,
        UserRole role,
        string? kind,
        Guid? target,
        Func<Task<T>> action,
        int status = 200,
        CancellationToken cancellationToken = default)
    {
        if (key == Guid.Empty)
        {
            throw new JusticeException(400, "IDEMPOTENCY_KEY_REQUIRED", "Укажите UUID в Idempotency-Key.");
        }

        await using var tx = await db.BeginUnitAsync(cancellationToken);
        await db.Database.ExecuteSqlRawAsync(role == UserRole.Administrator ? "SELECT pg_advisory_xact_lock(746501)" : "SELECT pg_advisory_xact_lock_shared(746501)", cancellationToken);
        await access.RequireAsync(actor, cancellationToken, role);
        await GuardAsync(actor, role, kind, target, cancellationToken);
        var lockKey = $"v1:{actor:D}:{operation}:{key:D}";
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({lockKey},0))", cancellationToken);
        var input = JsonSerializer.SerializeToElement(payload, payload.GetType(), options.Value.SerializerOptions);
        var fingerprint = Convert.ToHexString(SHA256.HashData(Canonical(input)));
        var receipt = await db.RequestReceipts.FindAsync([
                actor,
                operation,
                key
            ], cancellationToken);
        if (receipt != null)
        {
            if (receipt.Fingerprint != fingerprint)
            {
                throw new JusticeException(409, "IDEMPOTENCY_CONFLICT", "Ключ уже использован с другим содержимым.");
            }

            return new(JsonSerializer.Deserialize<JsonElement>(receipt.Response), receipt.StatusCode);
        }

        var result = await action();
        var body = JsonSerializer.SerializeToElement(result, options.Value.SerializerOptions);
        db.RequestReceipts.Add(new RequestReceipt
        {
            ActorId = actor,
            Operation = operation,
            RequestId = key,
            Fingerprint = fingerprint,
            Response = body.GetRawText(),
            StatusCode = status
        });
        await db.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
        return new(body, status);
    }

    private async Task GuardAsync(Guid actor, UserRole role, string? kind, Guid? target, CancellationToken cancellationToken)
    {
        if (kind == null || target == null)
        {
            return;
        }

        var id = target.Value;
        bool exists = kind switch
        {
            "task" => await db.Set<WorkTask>()
            .AnyAsync(t => t.Id == id && (role == UserRole.Employee ? t.EmployeeId == actor : t.Employee.ManagerId == actor), cancellationToken),
            "employee" => await db.Accounts.AnyAsync(u => u.Id == id && u.ManagerId == actor, cancellationToken),
            "interval" => await (
                from i in db.Set<WorkInterval>()
                join t in db.Set<WorkTask>() on i.TaskId equals t.Id
                where i.Id == id && t.Employee.ManagerId == actor
                select i)
            .AnyAsync(cancellationToken),
            "report" => await (
                from r in db.Set<WorkReport>()
                join t in db.Set<WorkTask>() on r.TaskId equals t.Id
                where r.Id == id && t.Employee.ManagerId == actor
                select r)
            .AnyAsync(cancellationToken),
            "payment" => await db.Set<Payment>().AnyAsync(p => p.Id == id && p.Employee.ManagerId == actor, cancellationToken),
            "scale" => await db.Set<ScaleVersion>().AnyAsync(s => s.Id == id, cancellationToken),
            "user" => await db.Accounts.AnyAsync(u => u.Id == id, cancellationToken),
            _ => false
        };
        if (!exists)
        {
            throw new JusticeException(404, "NOT_FOUND", "Запись не найдена или недоступна.");
        }
    }

    private static byte[] Canonical(JsonElement input)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
            Write(writer, input);
        return stream.ToArray();
    }

    private static void Write(Utf8JsonWriter w, JsonElement x)
    {
        if (x.ValueKind == JsonValueKind.Object)
        {
            w.WriteStartObject();
            foreach (var p in x.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal))
            {
                w.WritePropertyName(p.Name);
                Write(w, p.Value);
            }

            w.WriteEndObject();
        }
        else if (x.ValueKind == JsonValueKind.Array)
        {
            w.WriteStartArray();
            foreach (var i in x.EnumerateArray())
            {
                Write(w, i);
            }

            w.WriteEndArray();
        }
        else
        {
            x.WriteTo(w);
        }
    }
}
