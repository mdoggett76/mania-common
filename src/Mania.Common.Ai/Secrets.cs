using System.Security.Cryptography;
using System.Text;

namespace Mania.Common.Ai;

/// <summary>
/// Encrypts passwords and API keys with Windows DPAPI for the current user, so that a stored copy can't be read on
/// another account or another PC. The purpose is part of the encryption: what is stored for one can't be read with
/// another.
/// </summary>
public sealed class Secrets(string purpose)
{
    private const string Prefix = "dpapi:";
    private readonly byte[] _entropy = Encoding.UTF8.GetBytes(purpose);

    /// <summary>For the keys in the suite's ai.json, which every Mania program reads.</summary>
    public static Secrets Suite { get; } = new("Mania secrets v1");

    public string? Protect(string? plain)
    {
        if (string.IsNullOrEmpty(plain))
            return null;
        if (!OperatingSystem.IsWindows())
            return plain;
        var data = ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), _entropy, DataProtectionScope.CurrentUser);
        return Prefix + Convert.ToBase64String(data);
    }

    public string? Unprotect(string? stored)
    {
        if (string.IsNullOrEmpty(stored))
            return null;
        if (!stored.StartsWith(Prefix, StringComparison.Ordinal) || !OperatingSystem.IsWindows())
            return stored;
        try
        {
            var data = ProtectedData.Unprotect(Convert.FromBase64String(stored[Prefix.Length..]), _entropy, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(data);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            return null; // made on another account or PC: the user enters it again
        }
    }
}
