using System.Text.RegularExpressions;
using Justice.Contracts;

namespace Justice.Web.Application.Common;

internal static class InputValidation
{
    internal static string RequiredText(string? value, int maxLength, string field, string label)
    {
        var text = (value ?? "").Trim();
        if (text.Length < 1 || text.Length > maxLength || text.Contains('\0'))
        {
            throw Error(field, $"Укажите {label} длиной от 1 до {maxLength} символов.");
        }

        return text;
    }

    internal static string NormalizeLogin(string? value)
    {
        var login = (value ?? "").Trim().ToLowerInvariant();
        if (!Regex.IsMatch(login, @"\A[a-z0-9._-]{3,64}\z"))
        {
            throw Error("login", "Логин: 3–64 латинских буквы, цифры, точка, дефис или подчёркивание.");
        }

        return login;
    }

    internal static void Password(string? value)
    {
        if (value is not { Length: >= 12 and <= 128 })
        {
            throw Error("password", "Пароль должен содержать от 12 до 128 символов.");
        }
    }

    internal static JusticeException Error(string field, string message)
    {
        return new(400, "VALIDATION", message, field);
    }
}
