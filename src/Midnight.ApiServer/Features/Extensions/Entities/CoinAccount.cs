using Midnight.ApiServer.Features.Users.Entities;

namespace Midnight.ApiServer.Features.Extensions.Entities;

/// <summary>
/// Coin balance of a user (coins extension) and the server side state of the AFK coin farm.
/// Created on first use, deleted together with the user.
/// </summary>
public class CoinAccount
{
    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public long Balance { get; set; }

    /// <summary>Start of the farm interval that has not been credited yet, null while the farm page is closed</summary>
    public DateTimeOffset? FarmIntervalStartedAt { get; set; }

    /// <summary>Last heartbeat of an open farm page (any tab)</summary>
    public DateTimeOffset? FarmLastSeenAt { get; set; }

    /// <summary>UTC day (DateOnly.DayNumber) that <see cref="FarmedToday"/> belongs to</summary>
    public int FarmDay { get; set; }

    public long FarmedToday { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>
    /// Optimistic concurrency token, incremented on every change. Two parallel heartbeats (several tabs)
    /// can't both credit the same interval: the second save fails and is retried with fresh values.
    /// </summary>
    public int Version { get; set; }
}
