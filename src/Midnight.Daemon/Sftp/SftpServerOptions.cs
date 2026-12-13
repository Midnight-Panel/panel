namespace Midnight.Daemon.Sftp;

/// <summary>
/// Konfigurationsoptionen für den integrierten SFTP-Dienst des Daemons.
/// </summary>
public class SftpServerOptions
{
    public const string SectionName = "Sftp";

    /// <summary>SFTP-Port (Standard 2022)</summary>
    public int Port { get; set; } = 2022;

    /// <summary>Pfad zur Datei des dauerhaften Host-Keys</summary>
    public string HostKeyPath { get; set; } = "/var/lib/midnight/daemon/sftp_host_ed25519";

    /// <summary>Maximale Fehlversuche vor IP-Sperre</summary>
    public int MaxFailedAttempts { get; set; } = 5;

    /// <summary>Dauer der IP-Sperre in Minuten</summary>
    public int BanDurationMinutes { get; set; } = 15;

    /// <summary>Maximale gleichzeitige Verbindungen pro Server</summary>
    public int MaxConnectionsPerServer { get; set; } = 5;

    /// <summary>Maximale gleichzeitige Verbindungen pro Benutzer</summary>
    public int MaxConnectionsPerUser { get; set; } = 5;

    /// <summary>Sitzungs-Inaktivitäts-Timeout in Minuten</summary>
    public int IdleTimeoutMinutes { get; set; } = 10;
}
