using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Midnight.ApiServer.Core.Database;
using Midnight.ApiServer.Core.Http;
using Midnight.ApiServer.Core.Security;
using Midnight.ApiServer.Features.Servers.Entities;
using Midnight.ApiServer.Features.Servers.Services;
using Midnight.Shared;
using Midnight.Shared.Http.Demon;

namespace Midnight.ApiServer.Features.Nodes.Services;

/// <summary>
/// Checks SFTP logins for the demons. The username is "{panel username}.{first 8 characters of the server uuid}",
/// the password is the panel password. Only servers of the calling node can be opened, the user needs file.sftp
/// on the server. Two factor authentication can't be asked over SFTP and is not checked (like other panels).
/// Failed attempts are limited per client ip and per username.
/// </summary>
public class SftpAuthService
{
    public const int MaxFailures = 10;
    public static readonly TimeSpan FailureWindow = TimeSpan.FromMinutes(5);

    private const int ServerPrefixLength = 8;

    // Used to spend the same time on unknown users as on wrong passwords
    private static string? _dummyHash;

    private readonly DataContext _context;
    private readonly PasswordHasher _passwordHasher;
    private readonly UserAuthCache _authCache;
    private readonly ServerAccessService _access;
    private readonly ActivityService _activity;
    private readonly IMemoryCache _cache;
    private readonly ILogger<SftpAuthService> _logger;

    public SftpAuthService(DataContext context, PasswordHasher passwordHasher, UserAuthCache authCache, ServerAccessService access,
        ActivityService activity, IMemoryCache cache, ILogger<SftpAuthService> logger)
    {
        _context = context;
        _passwordHasher = passwordHasher;
        _authCache = authCache;
        _access = access;
        _activity = activity;
        _cache = cache;
        _logger = logger;
    }

    public async Task<DemonSftpAuthResponse> AuthenticateAsync(int nodeId, DemonSftpAuthRequest request, CancellationToken cancellationToken)
    {
        var ip = string.IsNullOrWhiteSpace(request.IpAddress) ? "unknown" : request.IpAddress.Trim();
        var login = request.Username.Trim();

        if (IsBlocked($"ip:{ip}") || IsBlocked($"user:{login.ToLowerInvariant()}"))
            throw new HttpApiException(StatusCodes.Status429TooManyRequests, "Too many failed SFTP logins", "Try again in a few minutes");

        var separator = login.LastIndexOf('.');
        var username = separator > 0 ? login[..separator] : "";
        var prefix = separator > 0 ? login[(separator + 1)..].ToLowerInvariant() : "";

        var user = username.Length == 0 || prefix.Length != ServerPrefixLength || !prefix.All(Uri.IsHexDigit)
            ? null
            : await _context.Users.AsNoTracking().FirstOrDefaultAsync(x => x.Username == username, cancellationToken);

        if (user == null)
        {
            _dummyHash ??= _passwordHasher.Hash(SecureTokens.Generate());
            _passwordHasher.Verify(request.Password, _dummyHash);
            throw Fail(ip, login);
        }

        if (!_passwordHasher.Verify(request.Password, user.PasswordHash))
        {
            _logger.LogInformation("Failed SFTP login for user {UserId} from {Ip}", user.Id, ip);
            throw Fail(ip, login);
        }

        var info = await _authCache.GetAsync(user.Id, cancellationToken);

        if (info == null || info.IsLocked)
            throw HttpApiException.Forbidden("Account locked", "This account has been locked by an administrator");

        // Uuids are stored as Guid, so the prefix is compared in memory (a node has few servers)
        var candidates = await _context.Servers
            .Where(x => x.NodeId == nodeId)
            .ToListAsync(cancellationToken);

        var principal = CreatePrincipal(info);

        foreach (var server in candidates.Where(x => x.Uuid.ToString("N").StartsWith(prefix, StringComparison.Ordinal)))
        {
            var permissions = await _access.GetPermissionsAsync(principal, server, cancellationToken);

            if (permissions == null)
                continue;

            if (!ServerPermissions.Has(permissions, ServerPermissions.FileSftp))
                throw HttpApiException.Forbidden("Missing permission", $"You need the permission '{ServerPermissions.FileSftp}' on this server");

            EnsureUsable(server);

            await _activity.LogAsync(server.Id, ActivityEvents.SftpLogin, null, new ActivityActor(user.Id, request.IpAddress));
            _logger.LogInformation("SFTP login of user {UserId} on server {ServerUuid} from {Ip}", user.Id, server.Uuid, ip);

            return new DemonSftpAuthResponse { ServerUuid = server.Uuid, UserId = user.Id, Permissions = permissions.ToList() };
        }

        // Right password but no such server (or no access): same answer as a wrong password, nothing is leaked
        throw Fail(ip, login);
    }

    /// <summary>The same claims a browser session of the user has, so ServerAccess applies unchanged</summary>
    private static ClaimsPrincipal CreatePrincipal(UserAuthInfo info)
    {
        var claims = new List<Claim>
        {
            new(MidnightClaims.UserId, info.Id.ToString()),
            new(MidnightClaims.AuthType, MidnightClaims.AuthTypeSession)
        };

        claims.AddRange(info.Permissions.Select(x => new Claim(MidnightClaims.Permission, x)));

        return new ClaimsPrincipal(new ClaimsIdentity(claims, "sftp"));
    }

    private static void EnsureUsable(Server server)
    {
        if (server.Suspended)
            throw HttpApiException.Conflict("The server is suspended");

        if (server.Status == Shared.Enums.ServerStatus.Installing)
            throw HttpApiException.Conflict("The server is being installed");
    }

    private bool IsBlocked(string key)
        => _cache.TryGetValue(CacheKey(key), out int failures) && failures >= MaxFailures;

    private HttpApiException Fail(string ip, string login)
    {
        Count($"ip:{ip}");
        Count($"user:{login.ToLowerInvariant()}");

        return HttpApiException.Unauthorized("Invalid username or password");
    }

    private void Count(string key)
    {
        var cacheKey = CacheKey(key);
        var failures = _cache.TryGetValue(cacheKey, out int current) ? current + 1 : 1;

        _cache.Set(cacheKey, failures, FailureWindow);
    }

    private static string CacheKey(string key) => $"sftp:fail:{key}";
}
