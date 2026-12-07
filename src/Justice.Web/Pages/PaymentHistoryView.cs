using Justice.Contracts;

namespace Justice.Web.Pages;

public sealed record PaymentHistoryView(IReadOnlyList<PaymentDto> Payments, CompanyClock Clock);
