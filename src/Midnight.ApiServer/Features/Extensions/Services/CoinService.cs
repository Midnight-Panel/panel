using Microsoft.EntityFrameworkCore;
using Midnight.ApiServer.Core.Database;
using Midnight.ApiServer.Core.Http;
using Midnight.ApiServer.Features.Extensions.Entities;
using Midnight.ApiServer.Features.Users.Entities;
using Midnight.Shared.Http;
using Midnight.Shared.Http.Extensions;

namespace Midnight.ApiServer.Features.Extensions.Services;

/// <summary>
/// Coin balances (coins extension) and the AFK coin farm (coin-farm extension).
///
/// The farm trusts nothing from the client: the open farm page only sends heartbeats. The server stores when the
/// current interval started and when the last heartbeat arrived, and credits only full intervals in which the page
/// kept sending heartbeats. All tabs of a user share one account row, which is saved with an optimistic concurrency
/// token, so parallel heartbeats can't credit the same interval twice.
/// </summary>
public class CoinService
{
    /// <summary>The farm page sends a heartbeat this often</summary>
    public const int HeartbeatSeconds = 30;

    /// <summary>
    /// Without a heartbeat for this long the page counts as closed and the current interval starts over.
    /// Generous because browsers throttle timers of background tabs to about once a minute.
    /// </summary>
    public static readonly TimeSpan HeartbeatTimeout = TimeSpan.FromMinutes(3);

    /// <summary>Upper bound for balances, far below long.MaxValue so the frontend (JS numbers) shows them exactly</summary>
    public const long MaxBalance = 1_000_000_000_000_000;

    private const int MaxAttempts = 5;

    private readonly DataContext _context;
    private readonly ExtensionFeatureService _features;
    private readonly TimeProvider _time;
    private readonly ILogger<CoinService> _logger;

    public CoinService(DataContext context, ExtensionFeatureService features, TimeProvider time, ILogger<CoinService> logger)
    {
        _context = context;
        _features = features;
        _time = time;
        _logger = logger;
    }

    // ─── Balances ───────────────────────────────────────────────────────

    public async Task<CoinBalanceResponse> GetBalanceAsync(int userId, CancellationToken cancellationToken = default)
    {
        await _features.RequireCoinsAsync(cancellationToken);
        return await ReadBalanceAsync(userId, cancellationToken) ?? throw HttpApiException.NotFound("User not found");
    }

    public async Task<PagedResult<CoinBalanceResponse>> ListBalancesAsync(PagedQuery query, CancellationToken cancellationToken = default)
    {
        await _features.RequireCoinsAsync(cancellationToken);

        var users = _context.Users.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim().ToLower();
            users = users.Where(x => x.Username.ToLower().Contains(search) || x.Email.ToLower().Contains(search));
        }

        var rows = WithBalances(users);

        rows = (query.SortBy?.ToLowerInvariant(), query.SortDescending) switch
        {
            ("username", false) => rows.OrderBy(x => x.Username),
            ("username", true) => rows.OrderByDescending(x => x.Username),
            ("balance", false) => rows.OrderBy(x => x.Balance).ThenBy(x => x.UserId),
            ("balance", true) => rows.OrderByDescending(x => x.Balance).ThenBy(x => x.UserId),
            (_, true) => rows.OrderByDescending(x => x.UserId),
            _ => rows.OrderBy(x => x.UserId)
        };

        var total = await rows.CountAsync(cancellationToken);
        var items = await rows
            .Skip((query.SafePage - 1) * query.SafePageSize)
            .Take(query.SafePageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<CoinBalanceResponse>
        {
            Items = items,
            TotalCount = total,
            Page = query.SafePage,
            PageSize = query.SafePageSize
        };
    }

    /// <summary>Sets the balance (mode "set") or adds a positive or negative amount (mode "adjust")</summary>
    public async Task<CoinBalanceResponse> UpdateBalanceAsync(int userId, CoinBalanceUpdateRequest request, int actorId, CancellationToken cancellationToken = default)
    {
        await _features.RequireCoinsAsync(cancellationToken);

        var mode = request.Mode?.Trim().ToLowerInvariant();
        if (mode is not ("set" or "adjust"))
            throw HttpApiException.BadRequest("Invalid mode", "Use \"set\" or \"adjust\".");

        if (!await _context.Users.AnyAsync(x => x.Id == userId, cancellationToken))
            throw HttpApiException.NotFound("User not found");

        long before = 0;
        await MutateAccountAsync(userId, (account, _) =>
        {
            before = account.Balance;
            var updated = mode == "set" ? request.Amount : account.Balance + request.Amount;

            if (updated < 0)
                throw HttpApiException.BadRequest("Invalid amount", "The balance can't become negative.");
            if (updated > MaxBalance)
                throw HttpApiException.BadRequest("Invalid amount", $"The balance can't be higher than {MaxBalance}.");

            account.Balance = updated;
            return true;
        }, cancellationToken);

        var result = (await ReadBalanceAsync(userId, cancellationToken))!;
        _logger.LogInformation("User {ActorId} changed the coin balance of user {UserId} from {Before} to {After}", actorId, userId, before, result.Balance);
        return result;
    }

    // ─── Coin farm ──────────────────────────────────────────────────────

    /// <summary>Current farm state without crediting anything (and without starting the timer)</summary>
    public async Task<CoinFarmStatusResponse> GetFarmStatusAsync(int userId, CancellationToken cancellationToken = default)
    {
        var (coins, farm) = await _features.RequireCoinFarmAsync(cancellationToken);
        var now = _time.GetUtcNow();

        var account = await _context.CoinAccounts.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId, cancellationToken)
                      ?? new CoinAccount { UserId = userId };

        var active = IsFarming(account, now);
        return ToFarmStatus(account, coins, farm, now, credited: 0, intervalStartedAt: active ? account.FarmIntervalStartedAt : null);
    }

    /// <summary>
    /// Called by the open farm page every <see cref="HeartbeatSeconds"/> seconds. Starts the timer on the first call
    /// and credits every full interval since then, as long as the heartbeats didn't stop in between.
    /// </summary>
    public async Task<CoinFarmStatusResponse> HeartbeatAsync(int userId, CancellationToken cancellationToken = default)
    {
        var (coins, farm) = await _features.RequireCoinFarmAsync(cancellationToken);
        var interval = TimeSpan.FromMinutes(farm.IntervalMinutes);
        var now = _time.GetUtcNow();
        long credited = 0;

        var saved = await MutateAccountAsync(userId, (account, timestamp) =>
        {
            credited = 0;

            var today = DateOnly.FromDateTime(timestamp.UtcDateTime).DayNumber;
            if (account.FarmDay != today)
            {
                account.FarmDay = today;
                account.FarmedToday = 0;
            }

            if (!IsFarming(account, timestamp))
            {
                // First heartbeat or the page was closed in between: the interval starts now
                account.FarmIntervalStartedAt = timestamp;
            }
            else
            {
                var elapsed = timestamp - account.FarmIntervalStartedAt!.Value;
                var intervals = elapsed.Ticks / interval.Ticks;

                if (intervals > 0)
                {
                    account.FarmIntervalStartedAt = account.FarmIntervalStartedAt.Value + TimeSpan.FromTicks(interval.Ticks * intervals);

                    var amount = SaturatingMultiply(intervals, farm.CoinsPerInterval);
                    if (farm.DailyLimit > 0)
                        amount = Math.Min(amount, Math.Max(0, farm.DailyLimit - account.FarmedToday));
                    amount = Math.Min(amount, MaxBalance - account.Balance);

                    if (amount > 0)
                    {
                        account.Balance += amount;
                        account.FarmedToday += amount;
                        credited = amount;
                    }
                }
            }

            account.FarmLastSeenAt = timestamp;
            return true;
        }, cancellationToken, now);

        return ToFarmStatus(saved, coins, farm, now, credited, saved.FarmIntervalStartedAt);
    }

    /// <summary>The page counts as open when a heartbeat arrived recently</summary>
    private static bool IsFarming(CoinAccount account, DateTimeOffset now) =>
        account.FarmIntervalStartedAt != null &&
        account.FarmLastSeenAt != null &&
        now >= account.FarmLastSeenAt.Value &&
        now - account.FarmLastSeenAt.Value <= HeartbeatTimeout;

    private static CoinFarmStatusResponse ToFarmStatus(CoinAccount account, CoinConfig coins, CoinFarmConfig farm, DateTimeOffset now, long credited, DateTimeOffset? intervalStartedAt)
    {
        var today = DateOnly.FromDateTime(now.UtcDateTime).DayNumber;
        var earnedToday = account.FarmDay == today ? account.FarmedToday : 0;
        var limitReached = farm.DailyLimit > 0 && earnedToday >= farm.DailyLimit;

        DateTimeOffset? nextCreditAt = null;
        if (!limitReached)
            nextCreditAt = (intervalStartedAt ?? now) + TimeSpan.FromMinutes(farm.IntervalMinutes);

        return new CoinFarmStatusResponse
        {
            Balance = account.Balance,
            CurrencyName = coins.CurrencyName,
            IntervalMinutes = farm.IntervalMinutes,
            CoinsPerInterval = farm.CoinsPerInterval,
            DailyLimit = farm.DailyLimit,
            EarnedToday = earnedToday,
            Credited = credited,
            NextCreditAt = nextCreditAt,
            HeartbeatSeconds = HeartbeatSeconds,
            ServerTime = now
        };
    }

    // ─── Shared ─────────────────────────────────────────────────────────

    private Task<CoinBalanceResponse?> ReadBalanceAsync(int userId, CancellationToken cancellationToken)
        => WithBalances(_context.Users.AsNoTracking().Where(x => x.Id == userId)).FirstOrDefaultAsync(cancellationToken);

    /// <summary>Users without an account yet have 0 coins (left join, works on Sqlite and PostgreSQL)</summary>
    private IQueryable<CoinBalanceResponse> WithBalances(IQueryable<User> users) =>
        from user in users
        join account in _context.CoinAccounts on user.Id equals account.UserId into accounts
        from account in accounts.DefaultIfEmpty()
        select new CoinBalanceResponse
        {
            UserId = user.Id,
            Username = user.Username,
            Balance = account != null ? account.Balance : 0,
            UpdatedAt = account != null ? (DateTimeOffset?)account.UpdatedAt : null
        };

    /// <summary>
    /// Loads (or creates) the account, applies the change and saves it. When another request changed the account in
    /// the meantime (another tab, an admin), the save fails on the version check and the change is applied again
    /// to the fresh values.
    /// </summary>
    private async Task<CoinAccount> MutateAccountAsync(
        int userId,
        Func<CoinAccount, DateTimeOffset, bool> mutate,
        CancellationToken cancellationToken,
        DateTimeOffset? at = null)
    {
        for (var attempt = 1; ; attempt++)
        {
            var timestamp = at ?? _time.GetUtcNow();
            var account = await _context.CoinAccounts.FirstOrDefaultAsync(x => x.UserId == userId, cancellationToken);
            var isNew = account == null;

            account ??= new CoinAccount { UserId = userId };

            if (!mutate(account, timestamp))
                return account;

            account.UpdatedAt = timestamp;
            account.Version++;

            if (isNew)
                _context.CoinAccounts.Add(account);

            try
            {
                await _context.SaveChangesAsync(cancellationToken);
                return account;
            }
            catch (DbUpdateException ex) when (attempt < MaxAttempts)
            {
                // Concurrency conflict, or another request created the account first: start over with fresh values
                _logger.LogDebug(ex, "Coin account {UserId} changed concurrently, retrying", userId);
                _context.ChangeTracker.Clear();
            }
        }
    }

    private static long SaturatingMultiply(long a, long b)
    {
        try
        {
            return checked(a * b);
        }
        catch (OverflowException)
        {
            return long.MaxValue;
        }
    }
}
