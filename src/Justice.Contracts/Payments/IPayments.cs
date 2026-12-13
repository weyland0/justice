namespace Justice.Contracts;

public interface IPayments
{
    Task<IReadOnlyList<PaymentDto>> ListPaymentsAsync(Guid actor, PeriodQuery input, CancellationToken cancellationToken = default);
    Task<PaymentDto> SavePaymentAsync(Guid actor, SavePaymentRequest input, CancellationToken cancellationToken = default);
}
