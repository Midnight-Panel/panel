using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Midnight.ApiServer.Core.Database;
using Midnight.ApiServer.Core.Http;
using Midnight.ApiServer.Core.Security;
using Midnight.ApiServer.Features.Account.Entities;
using Midnight.ApiServer.Features.Account.Services;
using Midnight.Shared;

namespace Midnight.ApiServer.Features.Account.Http;

public record AddSshKeyRequest(string Name, string PublicKey);
public record SshKeyResponse(int Id, string Name, string KeyType, string Fingerprint, DateTimeOffset CreatedAt, DateTimeOffset? LastUsedAt);

/// <summary>
/// Verwalten von öffentlichen SSH-Schlüsseln des eingeloggten Nutzers.
/// </summary>
[ApiController]
[Route("api/account/ssh-keys")]
[RequirePermission(Permissions.AccountRead)]
public class UserSshKeysController : ControllerBase
{
    private readonly DataContext _context;

    public UserSshKeysController(DataContext context)
    {
        _context = context;
    }

    [HttpGet]
    public async Task<List<SshKeyResponse>> List(CancellationToken ct)
    {
        var userId = User.GetUserId();
        return await _context.UserSshKeys
            .AsNoTracking()
            .Where(k => k.UserId == userId)
            .OrderByDescending(k => k.CreatedAt)
            .Select(k => new SshKeyResponse(k.Id, k.Name, k.KeyType, k.Fingerprint, k.CreatedAt, k.LastUsedAt))
            .ToListAsync(ct);
    }

    [HttpPost]
    [RequirePermission(Permissions.AccountWrite)]
    public async Task<SshKeyResponse> Add([FromBody] AddSshKeyRequest request, CancellationToken ct)
    {
        var userId = User.GetUserId();

        if (string.IsNullOrWhiteSpace(request.Name))
            throw HttpApiException.BadRequest("Bitte einen Namen für den Schlüssel angeben.");

        ValidatedSshKey validated;
        try
        {
            validated = SshKeyValidator.Validate(request.PublicKey);
        }
        catch (ArgumentException ex)
        {
            throw HttpApiException.BadRequest(ex.Message);
        }

        var exists = await _context.UserSshKeys
            .AnyAsync(k => k.UserId == userId && k.Fingerprint == validated.Fingerprint, ct);
        if (exists)
            throw HttpApiException.Conflict("Dieser SSH-Schlüssel existiert bereits in deinem Konto.");

        var key = new UserSshKey
        {
            UserId = userId,
            Name = request.Name.Trim(),
            PublicKey = validated.CleanPublicKey,
            KeyType = validated.KeyType,
            Fingerprint = validated.Fingerprint,
            CreatedAt = DateTimeOffset.UtcNow
        };

        _context.UserSshKeys.Add(key);
        await _context.SaveChangesAsync(ct);

        return new SshKeyResponse(key.Id, key.Name, key.KeyType, key.Fingerprint, key.CreatedAt, null);
    }

    [HttpDelete("{id:int}")]
    [RequirePermission(Permissions.AccountWrite)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var userId = User.GetUserId();
        var key = await _context.UserSshKeys
            .FirstOrDefaultAsync(k => k.Id == id && k.UserId == userId, ct);

        if (key == null)
            throw HttpApiException.NotFound("Schlüssel nicht gefunden.");

        _context.UserSshKeys.Remove(key);
        await _context.SaveChangesAsync(ct);

        return NoContent();
    }
}
