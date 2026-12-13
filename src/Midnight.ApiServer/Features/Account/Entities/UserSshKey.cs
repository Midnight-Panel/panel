using Midnight.ApiServer.Features.Users.Entities;

namespace Midnight.ApiServer.Features.Account.Entities;

/// <summary>
/// Vom Benutzer hinterlegter öffentlicher SSH-Schlüssel für den SFTP-Zugang.
/// </summary>
public class UserSshKey
{
    public int Id { get; set; }

    public int UserId { get; set; }
    public User User { get; set; } = null!;

    /// <summary>Benutzerdefinierter Anzeigename (z. B. "MacBook Pro", "Workstation")</summary>
    public string Name { get; set; } = "";

    /// <summary>Öffentlicher Schlüssel (z. B. "ssh-ed25519 AAAAC3... user@host")</summary>
    public string PublicKey { get; set; } = "";

    /// <summary>Schlüsseltyp (z. B. "ssh-ed25519", "ssh-rsa", "ecdsa-sha2-nistp256")</summary>
    public string KeyType { get; set; } = "";

    /// <summary>SHA-256 Fingerprint zur sicheren Identifikation (z. B. "SHA256:7uG9...")</summary>
    public string Fingerprint { get; set; } = "";

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? LastUsedAt { get; set; }
}
