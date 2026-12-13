namespace Justice.Contracts;

public sealed record PeriodQuery(DateOnly From, DateOnly To, Guid? EmployeeId = null, Guid? DepartmentId = null);
