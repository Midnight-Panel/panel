using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Midnight.ApiServer.Core.Database;
using Midnight.ApiServer.Core.Http;
using Midnight.ApiServer.Core.Security;
using Midnight.Shared;
using Midnight.Shared.Http.Extensions;

namespace Midnight.ApiServer.Features.Extensions.Services;

/// <summary>
/// Reads whether the built-in feature extensions are enabled and how they are configured.
/// Every api of a feature asks this first: a disabled extension answers 404, as if the endpoint didn't exist.
/// </summary>
public class ExtensionFeatureService
{
    private readonly DataContext _context;

    public ExtensionFeatureService(DataContext context)
    {
        _context = context;
    }

    /// <summary>Null when the extension is disabled or not seeded yet</summary>
    private async Task<string?> GetEnabledConfigAsync(string identifier, CancellationToken cancellationToken)
    {
        var extension = await _context.Extensions
            .AsNoTracking()
            .Where(x => x.Identifier == identifier)
            .Select(x => new { x.IsEnabled, x.ConfigValuesJson })
            .FirstOrDefaultAsync(cancellationToken);

        return extension is { IsEnabled: true } ? extension.ConfigValuesJson ?? "{}" : null;
    }

    public async Task<TicketConfig?> GetTicketsAsync(CancellationToken cancellationToken = default)
    {
        var json = await GetEnabledConfigAsync(BuiltinExtensions.Tickets, cancellationToken);
        return json == null ? null : BuiltinExtensions.ReadTicketConfig(json);
    }

    public async Task<CoinConfig?> GetCoinsAsync(CancellationToken cancellationToken = default)
    {
        var json = await GetEnabledConfigAsync(BuiltinExtensions.Coins, cancellationToken);
        return json == null ? null : BuiltinExtensions.ReadCoinConfig(json);
    }

    /// <summary>The coin farm only works while the coins extension is enabled as well</summary>
    public async Task<(CoinConfig Coins, CoinFarmConfig Farm)?> GetCoinFarmAsync(CancellationToken cancellationToken = default)
    {
        var coins = await GetCoinsAsync(cancellationToken);
        if (coins == null)
            return null;

        var json = await GetEnabledConfigAsync(BuiltinExtensions.CoinFarm, cancellationToken);
        return json == null ? null : (coins, BuiltinExtensions.ReadCoinFarmConfig(json));
    }

    public async Task<TicketConfig> RequireTicketsAsync(CancellationToken cancellationToken = default)
        => await GetTicketsAsync(cancellationToken) ?? throw Disabled();

    public async Task<CoinConfig> RequireCoinsAsync(CancellationToken cancellationToken = default)
        => await GetCoinsAsync(cancellationToken) ?? throw Disabled();

    public async Task<(CoinConfig Coins, CoinFarmConfig Farm)> RequireCoinFarmAsync(CancellationToken cancellationToken = default)
        => await GetCoinFarmAsync(cancellationToken) ?? throw Disabled();

    public async Task<ExtensionFeaturesResponse> GetFeaturesAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        var tickets = await GetTicketsAsync(cancellationToken);
        var coins = await GetCoinsAsync(cancellationToken);
        var farm = await GetCoinFarmAsync(cancellationToken);

        return new ExtensionFeaturesResponse
        {
            Tickets = new TicketFeatureState
            {
                Enabled = tickets != null,
                CanCreate = tickets != null && CanCreateTicket(user, tickets)
            },
            Coins = new CoinFeatureState
            {
                Enabled = coins != null,
                CurrencyName = coins?.CurrencyName ?? BuiltinExtensions.DefaultCoinConfig.CurrencyName
            },
            CoinFarm = farm is { } enabledFarm
                ? new CoinFarmFeatureState
                {
                    Enabled = true,
                    IntervalMinutes = enabledFarm.Farm.IntervalMinutes,
                    CoinsPerInterval = enabledFarm.Farm.CoinsPerInterval,
                    DailyLimit = enabledFarm.Farm.DailyLimit
                }
                : new CoinFarmFeatureState()
        };
    }

    /// <summary>Normal users only while "Allow users to create tickets" is on, the staff always</summary>
    public static bool CanCreateTicket(ClaimsPrincipal user, TicketConfig config)
        => config.AllowUserTickets || user.HasPermission(Permissions.AdminTicketsWrite);

    public static HttpApiException Disabled() => HttpApiException.NotFound("Not found", "This feature is not enabled.");
}
