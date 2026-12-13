namespace Justice.Contracts;

public static class ApiRoutes
{
    public const string Prefix = "/api/v1";
    public const string Register = Prefix + "/auth/register", Login = Prefix + "/auth/login", Logout = Prefix + "/auth/logout", Me = Prefix + "/me", Tasks = Prefix + "/tasks", Statistics = Prefix + "/statistics", Payments = Prefix + "/payments";
    public static string Task(Guid id)
    {
        return $"{Tasks}/{id:D}";
    }

    public static string Start(Guid id)
    {
        return $"{Task(id)}/start";
    }

    public static string Stop(Guid id)
    {
        return $"{Task(id)}/stop";
    }

    public static string Report(Guid id)
    {
        return $"{Task(id)}/reports";
    }
}
