namespace Justice.Contracts;

public sealed record PasswordRequest(string OldPassword, string NewPassword, string PasswordConfirmation);
