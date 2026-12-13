using System.Security.Cryptography;
using System.Text;

namespace Justice.Desktop.Services;

internal sealed class SessionTokenStore
{
    private byte[]? protectedToken;
    public void Set(string token)
    {
        Clear();
        protectedToken = ProtectedData.Protect(Encoding.UTF8.GetBytes(token), null, DataProtectionScope.CurrentUser);
    }

    public string? Read()
    {
        if (protectedToken is null)
        {
            return null;
        }

        var bytes = ProtectedData.Unprotect(protectedToken, null, DataProtectionScope.CurrentUser);
        try
        {
            return Encoding.UTF8.GetString(bytes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    public void Clear()
    {
        if (protectedToken is not null)
        {
            CryptographicOperations.ZeroMemory(protectedToken);
            protectedToken = null;
        }
    }
}
