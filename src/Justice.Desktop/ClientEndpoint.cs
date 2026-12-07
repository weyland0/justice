namespace Justice.Desktop;

internal static class ClientEndpoint
{
    public const string DefaultAddress = "https://localhost:7146";

    public static Uri From(string[] arguments)
    {
        var address = arguments switch
        {
            [] => Environment.GetEnvironmentVariable("JUSTICE_SERVER_URL") ?? DefaultAddress,
            ["--server", var server] => server,
            _ => throw new ArgumentException("Укажите URL сервера командой Justice.Desktop.exe --server https://адрес.")
        };

        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
            uri.UserInfo.Length != 0 || uri.AbsolutePath != "/" || uri.Query.Length != 0 || uri.Fragment.Length != 0)
        {
            throw new ArgumentException("Укажите адрес HTTPS-сервера без имени пользователя, пути и параметров.");
        }

        return uri;
    }
}
