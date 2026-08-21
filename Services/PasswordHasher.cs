using System.Security.Cryptography;

namespace PgDataViewer.Api.Services;

/// <summary>
/// Einfacher, abhängigkeitsfreier PBKDF2-Passwort-Hasher (SHA-256, salted).
/// Gespeichertes Format: "PBKDF2.{Iterationen}.{Salt-Base64}.{Hash-Base64}".
/// Es gibt genau einen Benutzeraccount in dieser Anwendung; das Passwort wird
/// niemals im Klartext gespeichert oder geloggt.
/// </summary>
public static class PasswordHasher
{
    private const int SaltSize = 16;   // 128 bit
    private const int HashSize = 32;   // 256 bit
    private const int DefaultIterations = 210_000;

    public static string HashPassword(string password, int iterations = DefaultIterations)
    {
        if (string.IsNullOrEmpty(password))
        {
            throw new ArgumentException("Passwort darf nicht leer sein.", nameof(password));
        }

        byte[] salt = RandomNumberGenerator.GetBytes(SaltSize);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, HashSize);

        return $"PBKDF2.{iterations}.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(hash)}";
    }

    /// <summary>
    /// Prüft ein eingegebenes Passwort gegen den gespeicherten Hash.
    /// Gibt bei fehlender/ungültiger Konfiguration immer false zurück (fail closed).
    /// </summary>
    public static bool Verify(string password, string? storedHash)
    {
        if (string.IsNullOrEmpty(password) || string.IsNullOrWhiteSpace(storedHash))
        {
            return false;
        }

        string[] parts = storedHash.Split('.', StringSplitOptions.None);
        if (parts.Length != 4 || parts[0] != "PBKDF2")
        {
            return false;
        }

        if (!int.TryParse(parts[1], out int iterations) || iterations <= 0)
        {
            return false;
        }

        byte[] salt, expectedHash;
        try
        {
            salt = Convert.FromBase64String(parts[2]);
            expectedHash = Convert.FromBase64String(parts[3]);
        }
        catch (FormatException)
        {
            return false;
        }

        byte[] actualHash = Rfc2898DeriveBytes.Pbkdf2(
            password, salt, iterations, HashAlgorithmName.SHA256, expectedHash.Length);

        return CryptographicOperations.FixedTimeEquals(actualHash, expectedHash);
    }
}
