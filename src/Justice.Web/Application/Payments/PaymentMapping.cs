using System.Text.Json;
using Justice.Contracts;
using Justice.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Justice.Web.Application.Payments;

internal static class PaymentMapping
{
    public static PaymentDto ToDto(Payment payment)
    {
        var revisions = payment.Revisions.OrderByDescending(revision => revision.Version)
        .Select(revision => new PaymentRevisionDto(
                revision.Version,
                revision.Salary,
                revision.Bonus,
                revision.Reason,
                revision.SavedAt,
                revision.AuthorName,
                JsonSerializer.Deserialize<StatisticsDto>(revision.StatisticsJson)!)).ToArray();
        return new PaymentDto(
            payment.Id,
            payment.EmployeeId,
            payment.Employee.DisplayName,
            payment.From,
            payment.To,
            revisions[0],
            revisions);
    }
}
