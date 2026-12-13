namespace Justice.Contracts;

public sealed record PaymentDto(
    Guid Id,
    Guid EmployeeId,
    string EmployeeName,
    DateOnly From,
    DateOnly To,
    PaymentRevisionDto Current,
    IReadOnlyList<PaymentRevisionDto> History);
