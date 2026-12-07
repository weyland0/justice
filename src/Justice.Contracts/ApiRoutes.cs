namespace Justice.Contracts;

public static class ApiRoutes
{
    public const string Register = "/api/auth/register";
    public const string Login = "/api/auth/login";
    public const string Logout = "/api/auth/logout";
    public const string Me = "/api/auth/me";
    public const string Tasks = "/api/tasks";
    public const string Statistics = "/api/statistics";
    public const string Payments = "/api/payments";

    public static string Task(Guid id) => $"{Tasks}/{id:D}";
    public static string Timer(Guid id) => $"{Task(id)}/timer";
    public static string Report(Guid id) => $"{Task(id)}/reports";
}
