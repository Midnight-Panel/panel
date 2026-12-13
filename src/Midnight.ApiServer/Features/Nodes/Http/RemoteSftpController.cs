using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Midnight.ApiServer.Core.Database;
using Midnight.ApiServer.Core.Security;
using Midnight.ApiServer.Features.Account.Entities;
using Midnight.ApiServer.Features.Nodes.Http;
using Midnight.ApiServer.Features.Servers.Entities;
using Midnight.ApiServer.Features.Servers.Services;
using Midnight.Shared;
using Midnight.Shared.Enums;
using Midnight.Shared.Http.Demon;

namespace Midnight.ApiServer.Features.Nodes.Http;

[ApiController]
[Route("api/nodes/remote/sftp")]
[Authorize(AuthenticationSchemes = NodeAuthenticationHandler.SchemeName)]
public class RemoteSftpController : ControllerBase
{
    private readonly DataContext _context;
    private readonly PasswordHasher _passwordHasher;
    private readonly ActivityService _activity;
    private readonly ILogger<RemoteSftpController> _logger;

    public RemoteSftpController(
        DataContext context,
        PasswordHasher passwordHasher,
        ActivityService activity,
        ILogger<RemoteSftpController> logger)
    {
        _context = context;
        _passwordHasher = passwordHasher;
        _activity = activity;
        _logger = logger;
    }

    private int NodeId => int.Parse(User.FindFirst(NodeAuthenticationHandler.NodeIdClaim)!.Value);

    [HttpPost("auth")]
    public async Task<ActionResult<DemonSftpAuthResponse>> Authenticate([FromBody] DemonSftpAuthRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrWhiteSpace(request.ServerShortId))
        {
            return Ok(new DemonSftpAuthResponse
            {
                Success = false,
                ErrorCode = "InvalidRequest",
                ErrorMessage = "Benutzername und Server-ID sind erforderlich."
            });
        }

        // 1. Benutzer laden
        var user = await _context.Users
            .Include(u => u.Roles)
            .FirstOrDefaultAsync(u => u.Username.ToLower() == request.Username.ToLower(), ct);

        if (user == null || user.IsLocked)
        {
            return Ok(new DemonSftpAuthResponse
            {
                Success = false,
                ErrorCode = "InvalidCredentials",
                ErrorMessage = "Ungültige Anmeldedaten oder Benutzer gesperrt."
            });
        }

        // 2. Server auflösen & Node-Zugehörigkeit prüfen
        var server = await _context.Servers
            .Include(s => s.Shard)
            .FirstOrDefaultAsync(s => s.NodeId == NodeId && s.Uuid.ToString().StartsWith(request.ServerShortId.ToLower()), ct);

        if (server == null)
        {
            return Ok(new DemonSftpAuthResponse
            {
                Success = false,
                ErrorCode = "ServerNotFound",
                ErrorMessage = "Server existiert nicht auf diesem Node."
            });
        }

        // 3. Server-Status prüfen (Suspended / Installing)
        if (server.Suspended)
        {
            return Ok(new DemonSftpAuthResponse
            {
                Success = false,
                ErrorCode = "ServerSuspended",
                ErrorMessage = "Der Zugriff ist verweigert: Server ist gesperrt."
            });
        }

        if (server.Status == ServerStatus.Installing)
        {
            return Ok(new DemonSftpAuthResponse
            {
                Success = false,
                ErrorCode = "ServerInstalling",
                ErrorMessage = "Der Zugriff ist verweigert: Server wird gerade installiert."
            });
        }

        // 4. Authentifizierung & 2FA-Regel
        if (request.AuthType == "password")
        {
            if (user.TotpEnabled)
            {
                return Ok(new DemonSftpAuthResponse
                {
                    Success = false,
                    ErrorCode = "TwoFactorRequired",
                    ErrorMessage = "Zwei-Faktor-Authentifizierung ist aktiv. Bitte verwende einen SSH-Public-Key für SFTP."
                });
            }

            if (string.IsNullOrEmpty(request.Password) || !_passwordHasher.Verify(request.Password, user.PasswordHash))
            {
                return Ok(new DemonSftpAuthResponse
                {
                    Success = false,
                    ErrorCode = "InvalidCredentials",
                    ErrorMessage = "Ungültiges Passwort."
                });
            }
        }
        else if (request.AuthType == "publickey")
        {
            if (string.IsNullOrEmpty(request.PublicKey))
            {
                return Ok(new DemonSftpAuthResponse
                {
                    Success = false,
                    ErrorCode = "InvalidKey",
                    ErrorMessage = "Kein öffentlicher Schlüssel übergeben."
                });
            }

            var cleanIncoming = request.PublicKey.Trim();
            var matchedKey = await _context.UserSshKeys
                .FirstOrDefaultAsync(k => k.UserId == user.Id && k.PublicKey == cleanIncoming, ct);

            if (matchedKey == null)
            {
                return Ok(new DemonSftpAuthResponse
                {
                    Success = false,
                    ErrorCode = "KeyNotRegistered",
                    ErrorMessage = "Dieser SSH-Schlüssel ist nicht für dein Konto registriert."
                });
            }

            matchedKey.LastUsedAt = DateTimeOffset.UtcNow;
            await _context.SaveChangesAsync(ct);
        }
        else
        {
            return Ok(new DemonSftpAuthResponse
            {
                Success = false,
                ErrorCode = "UnsupportedAuth",
                ErrorMessage = "Nicht unterstützte Authentifizierungsmethode."
            });
        }

        // 5. Rechte-Mapping ermitteln
        var claims = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity([
            new(System.Security.Claims.ClaimTypes.NameIdentifier, user.Id.ToString()),
            ..user.Roles.Select(r => new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Role, r.Name))
        ]));

        var subuser = await _context.Subusers.FirstOrDefaultAsync(su => su.ServerId == server.Id && su.UserId == user.Id, ct);
        var permissions = ServerAccess.GetPermissions(claims, server, subuser?.GetPermissions()) ?? [];

        // Prüfen, ob der Nutzer überhaupt Dateizugriff hat
        if (!permissions.Contains(ServerPermissions.All) && !permissions.Contains(ServerPermissions.FileRead))
        {
            return Ok(new DemonSftpAuthResponse
            {
                Success = false,
                ErrorCode = "NoFileAccess",
                ErrorMessage = "Keine Berechtigung zum Lesen von Dateien auf diesem Server."
            });
        }

        var canWrite = permissions.Contains(ServerPermissions.All) ||
                       permissions.Contains(ServerPermissions.FileCreate) ||
                       permissions.Contains(ServerPermissions.FileUpdate);

        var deniedExtensions = new List<string> { ".sh", ".bash", ".exe", ".bat" };

        await _activity.LogAsync(server.Id, "server:sftp.login", new Dictionary<string, string?>
        {
            ["method"] = "SFTP",
            ["authType"] = request.AuthType,
            ["ip"] = request.ClientIp
        }, new ActivityActor(user.Id, request.ClientIp));

        return Ok(new DemonSftpAuthResponse
        {
            Success = true,
            UserId = user.Id,
            ServerUuid = server.Uuid,
            ServerName = server.Name,
            Permissions = permissions.ToList(),
            ReadOnly = !canWrite,
            DiskLimitBytes = (long)server.DiskSpaceMb * 1024 * 1024,
            DeniedFileExtensions = deniedExtensions
        });
    }

    [HttpPost("activity")]
    public async Task<IActionResult> LogBatchedActivity([FromBody] DemonSftpActivityBatchRequest request, CancellationToken ct)
    {
        var server = await _context.Servers.FirstOrDefaultAsync(s => s.NodeId == NodeId && s.Uuid == request.ServerUuid, ct);
        if (server == null)
            return NotFound();

        var details = new Dictionary<string, string?>
        {
            ["uploaded"] = request.FilesUploaded.ToString(),
            ["deleted"] = request.FilesDeleted.ToString(),
            ["samples"] = string.Join(", ", request.SummaryFiles.Take(5))
        };

        await _activity.LogAsync(
            server.Id,
            "server:sftp.activity",
            details,
            new ActivityActor(request.UserId, request.ClientIp));

        return NoContent();
    }
}
