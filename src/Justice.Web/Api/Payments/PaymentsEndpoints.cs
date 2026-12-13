using Justice.Contracts;
using Justice.Web.Application.Common;
using Justice.Web.Application.Payments;
using Justice.Web.Data;
using Microsoft.EntityFrameworkCore;
using static Justice.Web.Api.ApiRequest;

namespace Justice.Web.Api.Payments;

internal static class PaymentsEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/payments", ListAsync);
        api.MapGet("/payments/{id}", GetAsync);
        api.MapPost("/payments", CreateAsync);
        api.MapPut("/payments/{id}", UpdateAsync);
    }

    private static async Task<PageResult<V1Payment>> ListAsync(HttpContext httpContext, PaymentQueries queries, CancellationToken cancellationToken)
    {
        return Paginate(httpContext.Request, await queries.PaymentsAsync(
                CurrentUserId(httpContext),
                OptionalId(httpContext, "employeeId"),
                OptionalDate(httpContext, "startDate"),
                OptionalDate(httpContext, "endDate"),
                cancellationToken));
    }

    private static async Task<V1Payment> GetAsync(
        Guid id,
        HttpContext httpContext,
        PaymentQueries queries,
        CancellationToken cancellationToken)
    {
        return await queries.PaymentAsync(
            CurrentUserId(httpContext),
            id,
            httpContext.Request.Query.ContainsKey("revision") ? long.TryParse(httpContext.Request.Query["revision"], out var v) ? v : throw V1Mapping.Invalid("revision") : null,
            cancellationToken);
    }

    private static async Task<IResult> CreateAsync(
        V1PaymentCreate input,
        HttpContext httpContext,
        MutationExecutor mutations,
        PaymentService payments,
        PaymentQueries queries,
        JusticeDb db,
        CancellationToken cancellationToken)
    {
        async Task<V1Payment> ApplyChangeAsync()
        {
            if (await db.Set<Payment>()
                .AnyAsync(p => p.EmployeeId == input.EmployeeId && p.From == input.StartDate && p.To == input.EndDate, cancellationToken))
            {
                throw new JusticeException(409, "PAYMENT_EXISTS", "Решение уже существует.");
            }

            var p = await payments.SavePaymentAsync(
                CurrentUserId(httpContext),
                new(
                    input.EmployeeId,
                    input.StartDate,
                    input.EndDate,
                    input.Salary,
                    input.Bonus,
                    input.Reason,
                    null,
                    IdempotencyKey(httpContext))
                {
                    StatisticsRevision = input.StatisticsRevision
                },
                cancellationToken);
            return await queries.PaymentAsync(CurrentUserId(httpContext), p.Id, null, cancellationToken);
        }

        var outcome = await mutations.RunAsync(
            CurrentUserId(httpContext),
            IdempotencyKey(httpContext),
            "v1.payments.create",
            input,
            UserRole.Manager,
            "employee",
            input.EmployeeId,
            ApplyChangeAsync,
            201,
            cancellationToken);
        return ToHttpResponse(outcome);
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        V1PaymentEdit input,
        HttpContext httpContext,
        MutationExecutor mutations,
        PaymentService payments,
        PaymentQueries queries,
        JusticeDb db,
        CancellationToken cancellationToken)
    {
        async Task<V1Payment> ApplyChangeAsync()
        {
            var p = await db.Set<Payment>().AsNoTracking().SingleAsync(x => x.Id == id, cancellationToken);
            await payments.SavePaymentAsync(
                CurrentUserId(httpContext),
                new(
                    p.EmployeeId,
                    p.From,
                    p.To,
                    input.Salary,
                    input.Bonus,
                    input.Reason,
                    input.Version,
                    IdempotencyKey(httpContext))
                {
                    StatisticsRevision = input.StatisticsRevision
                },
                cancellationToken);
            return await queries.PaymentAsync(CurrentUserId(httpContext), id, null, cancellationToken);
        }

        var outcome = await mutations.RunAsync(
            CurrentUserId(httpContext),
            IdempotencyKey(httpContext),
            "v1.payments.edit",
            new
            {
                id,
                input = input
            },
            UserRole.Manager,
            "payment",
            id,
            ApplyChangeAsync,
            cancellationToken: cancellationToken);
        return ToHttpResponse(outcome);
    }
}
