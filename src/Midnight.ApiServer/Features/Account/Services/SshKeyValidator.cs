using System.Security.Cryptography;

namespace Midnight.ApiServer.Features.Account.Services;

public record ValidatedSshKey(string KeyType, string CleanPublicKey, string Fingerprint, string? Comment);

/// <summary>
/// Parst und validiert SSH-Public-Keys im OpenSSH-Format und errechnet den SHA-256 Fingerprint.
/// </summary>
public static class SshKeyValidator
{
    private static readonly HashSet<string> AllowedTypes =
    [
        "ssh-ed25519",
        "ssh-rsa",
        "ecdsa-sha2-nistp256",
        "ecdsa-sha2-nistp384",
        "ecdsa-sha2-nistp521"
    ];

    public static ValidatedSshKey Validate(string rawInput)
    {
        if (string.IsNullOrWhiteSpace(rawInput))
            throw new ArgumentException("Der SSH-Schlüssel darf nicht leer sein.");

        var line = rawInput.Trim().Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)[0].Trim();
        var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        if (parts.Length < 2)
            throw new ArgumentException("Ungültiges OpenSSH-Schlüsselformat. Erwartet: '<typ> <base64-daten> [kommentar]'");

        var keyType = parts[0];
        if (!AllowedTypes.Contains(keyType))
            throw new ArgumentException($"Nicht unterstützter Schlüsseltyp '{keyType}'. Erlaubt: {string.Join(", ", AllowedTypes)}");

        byte[] rawBytes;
        try
        {
            rawBytes = Convert.FromBase64String(parts[1]);
        }
        catch (FormatException)
        {
            throw new ArgumentException("Der Schlüsselteil enthält kein gültiges Base64.");
        }

        if (rawBytes.Length < 32)
            throw new ArgumentException("Der Schlüssel ist zu kurz oder beschädigt.");

        var hash = SHA256.HashData(rawBytes);
        var fingerprint = "SHA256:" + Convert.ToBase64String(hash).TrimEnd('=');
        var comment = parts.Length > 2 ? string.Join(' ', parts.Skip(2)) : null;
        var cleanKey = $"{keyType} {parts[1]}";

        return new ValidatedSshKey(keyType, cleanKey, fingerprint, comment);
    }
}
