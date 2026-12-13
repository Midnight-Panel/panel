using Midnight.Shared.Enums;

namespace Midnight.Shared.Http.Extensions;

// Built-in feature extensions: support tickets, coins and the AFK coin farm.
// Admins enable and configure them on the extensions page like any other extension.

/// <summary>Which built-in features the current user can use, for the navigation</summary>
public record ExtensionFeaturesResponse
{
    public TicketFeatureState Tickets { get; init; } = new();
    public CoinFeatureState Coins { get; init; } = new();
    public CoinFarmFeatureState CoinFarm { get; init; } = new();
}

public record TicketFeatureState
{
    public bool Enabled { get; init; }

    /// <summary>Whether the current user may open new tickets</summary>
    public bool CanCreate { get; init; }
}

public record CoinFeatureState
{
    public bool Enabled { get; init; }
    public string CurrencyName { get; init; } = "Coins";
}

public record CoinFarmFeatureState
{
    /// <summary>Only true while the coins extension is enabled as well</summary>
    public bool Enabled { get; init; }
    public int IntervalMinutes { get; init; }
    public long CoinsPerInterval { get; init; }

    /// <summary>0 = unlimited</summary>
    public long DailyLimit { get; init; }
}

// ─── Support tickets ────────────────────────────────────────────────

public record TicketSummaryResponse
{
    public int Id { get; init; }
    public string Subject { get; init; } = "";
    public TicketStatus Status { get; init; }
    public int UserId { get; init; }
    public string Username { get; init; } = "";
    public int MessageCount { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }
    public DateTimeOffset? ClosedAt { get; init; }
}

public record TicketDetailResponse : TicketSummaryResponse
{
    public List<TicketMessageResponse> Messages { get; init; } = [];
}

public record TicketMessageResponse
{
    public int Id { get; init; }
    public int? AuthorId { get; init; }

    /// <summary>Null once the author was deleted</summary>
    public string? AuthorName { get; init; }

    /// <summary>Written by the staff (admin.tickets.write) instead of the ticket owner</summary>
    public bool IsStaff { get; init; }
    public string Body { get; init; } = "";
    public DateTimeOffset CreatedAt { get; init; }
}

public record CreateTicketRequest
{
    public string Subject { get; init; } = "";
    public string Message { get; init; } = "";
}

public record TicketReplyRequest
{
    public string Message { get; init; } = "";
}

public record TicketStatusRequest
{
    public TicketStatus Status { get; init; }
}

// ─── Coins ──────────────────────────────────────────────────────────

public record CoinBalanceResponse
{
    public int UserId { get; init; }
    public string Username { get; init; } = "";
    public long Balance { get; init; }
    public DateTimeOffset? UpdatedAt { get; init; }
}

/// <summary>Either sets the balance (Mode = "set") or adds Amount to it (Mode = "adjust", may be negative)</summary>
public record CoinBalanceUpdateRequest
{
    public string Mode { get; init; } = "set";
    public long Amount { get; init; }
}

// ─── Coin farm ──────────────────────────────────────────────────────

public record CoinFarmStatusResponse
{
    public long Balance { get; init; }
    public string CurrencyName { get; init; } = "Coins";
    public int IntervalMinutes { get; init; }
    public long CoinsPerInterval { get; init; }

    /// <summary>0 = unlimited</summary>
    public long DailyLimit { get; init; }
    public long EarnedToday { get; init; }

    /// <summary>Coins credited by this request</summary>
    public long Credited { get; init; }

    /// <summary>When the next credit is due if the page stays open, null once the daily limit is reached</summary>
    public DateTimeOffset? NextCreditAt { get; init; }

    /// <summary>The page has to call the heartbeat at least this often, otherwise the current interval starts over</summary>
    public int HeartbeatSeconds { get; init; }
    public DateTimeOffset ServerTime { get; init; }
}
