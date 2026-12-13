using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Midnight.Daemon.Sftp;

/// <summary>
/// Verwaltet aktive Sitzungen, Verbindungslimits, Rate-Limiting und IP-Bans für SFTP.
/// </summary>
public class SftpSessionManager
{
    private readonly ConcurrentDictionary<string, int> _failedAttempts = new();
    private readonly ConcurrentDictionary<string, DateTimeOffset> _bannedIps = new();
    private readonly ConcurrentDictionary<string, int> _activeUserConnections = new();
    private readonly ConcurrentDictionary<Guid, int> _activeServerConnections = new();
    private readonly ILogger<SftpSessionManager> _logger;

    public SftpSessionManager(ILogger<SftpSessionManager> logger)
    {
        _logger = logger;
    }

    public bool IsIpBanned(string ip)
    {
        if (_bannedIps.TryGetValue(ip, out var until))
        {
            if (DateTimeOffset.UtcNow < until)
                return true;

            _bannedIps.TryRemove(ip, out _);
            _failedAttempts.TryRemove(ip, out _);
        }
        return false;
    }

    public void RegisterFailedLogin(string ip, int maxAttempts, int banMinutes)
    {
        var count = _failedAttempts.AddOrUpdate(ip, 1, (_, current) => current + 1);
        if (count >= maxAttempts)
        {
            var banUntil = DateTimeOffset.UtcNow.AddMinutes(banMinutes);
            _bannedIps[ip] = banUntil;
            _logger.LogWarning("SFTP-IP {Ip} gesperrt bis {Until} nach {Attempts} Fehlversuchen", ip, banUntil, count);
        }
    }

    public void ResetFailedLogins(string ip)
    {
        _failedAttempts.TryRemove(ip, out _);
    }

    public bool TryAcquireSlot(string user, Guid serverUuid, int maxPerUser, int maxPerServer, out string? reason)
    {
        reason = null;
        var userCount = _activeUserConnections.AddOrUpdate(user, 1, (_, c) => c + 1);
        if (userCount > maxPerUser)
        {
            _activeUserConnections.AddOrUpdate(user, 0, (_, c) => Math.Max(0, c - 1));
            reason = $"Maximale Verbindungsanzahl pro Benutzer erreicht ({maxPerUser})";
            return false;
        }

        var srvCount = _activeServerConnections.AddOrUpdate(serverUuid, 1, (_, c) => c + 1);
        if (srvCount > maxPerServer)
        {
            _activeUserConnections.AddOrUpdate(user, 0, (_, c) => Math.Max(0, c - 1));
            _activeServerConnections.AddOrUpdate(serverUuid, 0, (_, c) => Math.Max(0, c - 1));
            reason = $"Maximale Verbindungsanzahl für diesen Server erreicht ({maxPerServer})";
            return false;
        }

        return true;
    }

    public void ReleaseSlot(string user, Guid serverUuid)
    {
        _activeUserConnections.AddOrUpdate(user, 0, (_, c) => Math.Max(0, c - 1));
        _activeServerConnections.AddOrUpdate(serverUuid, 0, (_, c) => Math.Max(0, c - 1));
    }
}
