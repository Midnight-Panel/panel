using System.Text.Json;
using System.Text.Json.Nodes;
using Midnight.ApiServer.Core.Http;
using Midnight.ApiServer.Features.Extensions.Entities;
using Midnight.Shared;
using Midnight.Shared.Http;

namespace Midnight.ApiServer.Features.Extensions.Services;

public record TicketConfig(bool AllowUserTickets);

public record CoinConfig(string CurrencyName);

/// <param name="DailyLimit">0 = unlimited</param>
public record CoinFarmConfig(int IntervalMinutes, long CoinsPerInterval, long DailyLimit);

/// <summary>
/// Feature extensions that ship with the panel (support tickets, coins, coin farm). They are rows in the
/// extensions table like every other extension, so admins enable and configure them on the extensions page,
/// but they can't be uninstalled or replaced by a package. They start disabled.
/// </summary>
public static class BuiltinExtensions
{
    public const string Tickets = "support-tickets";
    public const string Coins = "coins";
    public const string CoinFarm = "coin-farm";

    public static readonly string[] Identifiers = [Tickets, Coins, CoinFarm];

    public const int MaxIntervalMinutes = 1440;
    public const long MaxCoinsPerInterval = 1_000_000;
    public const long MaxDailyLimit = 1_000_000_000;
    public const int MaxCurrencyNameLength = 32;

    public static readonly TicketConfig DefaultTicketConfig = new(AllowUserTickets: true);
    public static readonly CoinConfig DefaultCoinConfig = new(CurrencyName: "Coins");
    public static readonly CoinFarmConfig DefaultCoinFarmConfig = new(IntervalMinutes: 5, CoinsPerInterval: 1, DailyLimit: 0);

    public static bool IsBuiltin(string? identifier) =>
        identifier != null && Identifiers.Contains(identifier, StringComparer.OrdinalIgnoreCase);

    /// <summary>Permissions for the admin side of the extension, shown on the extension's detail page</summary>
    public static List<string> GetRequiredPermissions(string identifier) => identifier switch
    {
        Tickets => [Permissions.AdminTicketsRead, Permissions.AdminTicketsWrite],
        Coins => [Permissions.AdminCoinsRead, Permissions.AdminCoinsWrite],
        CoinFarm => [Permissions.AdminCoinsRead, Permissions.AdminCoinsWrite],
        _ => []
    };

    public static IEnumerable<ExtensionEntity> CreateEntities(DateTimeOffset now)
    {
        yield return new ExtensionEntity
        {
            Identifier = Tickets,
            Name = "Support Tickets",
            Description = "Users open support tickets and talk to the staff, admins answer, close and delete them.",
            Category = "Support",
            Version = "1.0.0",
            Author = "Midnightpanel Team",
            Icon = "ticket",
            InstallSource = "builtin",
            IsEnabled = false,
            ConfigSchemaJson = """
            {
              "type": "object",
              "properties": {
                "allowUserTickets": { "type": "boolean", "title": "Allow users to create tickets", "default": true }
              }
            }
            """,
            ConfigValuesJson = Serialize(DefaultTicketConfig),
            ReadmeMarkdown = """
            # Support Tickets

            Adds a **Support** page for every user and a **Tickets** page for admins.

            - Users see and answer only their own tickets.
            - Admins with `admin.tickets.read` see every ticket, `admin.tickets.write` allows answering, closing, reopening and deleting.
            - *Allow users to create tickets* turns off opening new tickets for normal users. Existing tickets can still be answered.
            """,
            InstalledAt = now,
            UpdatedAt = now
        };

        yield return new ExtensionEntity
        {
            Identifier = Coins,
            Name = "Coins",
            Description = "Every user gets a coin balance that admins can set or adjust.",
            Category = "Economy",
            Version = "1.0.0",
            Author = "Midnightpanel Team",
            Icon = "dollar",
            InstallSource = "builtin",
            IsEnabled = false,
            ConfigSchemaJson = """
            {
              "type": "object",
              "properties": {
                "currencyName": { "type": "string", "title": "Currency name", "default": "Coins", "maxLength": 32 }
              }
            }
            """,
            ConfigValuesJson = Serialize(DefaultCoinConfig),
            ReadmeMarkdown = """
            # Coins

            Every user has a coin balance, shown in the navigation.
            Admins with `admin.coins.read` see all balances, `admin.coins.write` allows setting or adjusting them.
            Required by the *Coin Farm* extension.
            """,
            InstalledAt = now,
            UpdatedAt = now
        };

        yield return new ExtensionEntity
        {
            Identifier = CoinFarm,
            Name = "Coin Farm (AFK)",
            Description = "Users earn coins while the coin farm page is open. Requires the Coins extension.",
            Category = "Economy",
            Version = "1.0.0",
            Author = "Midnightpanel Team",
            Icon = "hourglass",
            InstallSource = "builtin",
            IsEnabled = false,
            ConfigSchemaJson = $$"""
            {
              "type": "object",
              "properties": {
                "intervalMinutes": { "type": "number", "title": "Credit interval (minutes)", "default": 5, "minimum": 1, "maximum": {{MaxIntervalMinutes}} },
                "coinsPerInterval": { "type": "number", "title": "Coins per interval", "default": 1, "minimum": 1, "maximum": {{MaxCoinsPerInterval}} },
                "dailyLimit": { "type": "number", "title": "Daily limit per user (0 = unlimited)", "default": 0, "minimum": 0, "maximum": {{MaxDailyLimit}} }
              }
            }
            """,
            ConfigValuesJson = Serialize(DefaultCoinFarmConfig),
            ReadmeMarkdown = """
            # Coin Farm (AFK)

            While a user keeps the **Coin Farm** page open, they get *coins per interval* coins every *interval* minutes.

            - The server decides about every credit: it stores when the current interval started and only credits full intervals.
            - The page sends a heartbeat every 30 seconds. If no heartbeat arrives for 3 minutes (page closed, computer asleep),
              the current interval starts over.
            - Several open tabs share the same timer, so they don't earn more.
            - The optional daily limit resets at 00:00 UTC.
            """,
            InstalledAt = now,
            UpdatedAt = now
        };
    }

    // ─── Reading the stored configuration (lenient: invalid values fall back to the defaults) ───

    public static TicketConfig ReadTicketConfig(string? json)
    {
        var values = ParseObject(json);
        return new TicketConfig(ReadBool(values, "allowUserTickets") ?? DefaultTicketConfig.AllowUserTickets);
    }

    public static CoinConfig ReadCoinConfig(string? json)
    {
        var values = ParseObject(json);
        var name = ReadString(values, "currencyName")?.Trim();
        return new CoinConfig(string.IsNullOrEmpty(name) || name.Length > MaxCurrencyNameLength ? DefaultCoinConfig.CurrencyName : name);
    }

    public static CoinFarmConfig ReadCoinFarmConfig(string? json)
    {
        var values = ParseObject(json);
        var interval = ReadLong(values, "intervalMinutes");
        var coins = ReadLong(values, "coinsPerInterval");
        var limit = ReadLong(values, "dailyLimit");

        return new CoinFarmConfig(
            interval is >= 1 and <= MaxIntervalMinutes ? (int)interval.Value : DefaultCoinFarmConfig.IntervalMinutes,
            coins is >= 1 and <= MaxCoinsPerInterval ? coins.Value : DefaultCoinFarmConfig.CoinsPerInterval,
            limit is >= 0 and <= MaxDailyLimit ? limit.Value : DefaultCoinFarmConfig.DailyLimit);
    }

    // ─── Saving a new configuration (strict: invalid values are rejected) ───

    /// <summary>Validates the configuration of a built-in extension and returns it normalized (known keys only)</summary>
    public static string ValidateConfig(string identifier, string json)
    {
        JsonObject values;
        try
        {
            values = JsonNode.Parse(json) as JsonObject
                     ?? throw HttpApiException.BadRequest("Invalid configuration", "The configuration must be a JSON object.");
        }
        catch (JsonException ex)
        {
            throw HttpApiException.BadRequest("Invalid configuration", ex.Message);
        }

        switch (identifier)
        {
            case Tickets:
            {
                var allow = RequireBool(values, "allowUserTickets") ?? DefaultTicketConfig.AllowUserTickets;
                return Serialize(new TicketConfig(allow));
            }
            case Coins:
            {
                string name;
                if (values["currencyName"] is null)
                    name = DefaultCoinConfig.CurrencyName;
                else if (ReadString(values, "currencyName")?.Trim() is { Length: > 0 and <= MaxCurrencyNameLength } trimmed)
                    name = trimmed;
                else
                    throw Invalid("currencyName", $"Use a text with 1 to {MaxCurrencyNameLength} characters.");

                return Serialize(new CoinConfig(name));
            }
            case CoinFarm:
            {
                var interval = RequireLong(values, "intervalMinutes", 1, MaxIntervalMinutes) ?? DefaultCoinFarmConfig.IntervalMinutes;
                var coins = RequireLong(values, "coinsPerInterval", 1, MaxCoinsPerInterval) ?? DefaultCoinFarmConfig.CoinsPerInterval;
                var limit = RequireLong(values, "dailyLimit", 0, MaxDailyLimit) ?? DefaultCoinFarmConfig.DailyLimit;
                return Serialize(new CoinFarmConfig((int)interval, coins, limit));
            }
            default:
                return json;
        }
    }

    private static string Serialize<T>(T config) => JsonSerializer.Serialize(config, JsonDefaults.Options);

    private static JsonObject? ParseObject(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        try
        {
            return JsonNode.Parse(json) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool? ReadBool(JsonObject? values, string key) =>
        values?[key] is JsonValue value && value.TryGetValue<bool>(out var result) ? result : null;

    private static string? ReadString(JsonObject? values, string key) =>
        values?[key] is JsonValue value && value.TryGetValue<string>(out var result) ? result : null;

    private static long? ReadLong(JsonObject? values, string key)
    {
        if (values?[key] is not JsonValue value)
            return null;

        if (value.TryGetValue<long>(out var integer))
            return integer;

        // The config form sends numbers as doubles, only whole numbers are accepted
        if (value.TryGetValue<double>(out var number) && Math.Abs(number % 1) < double.Epsilon && Math.Abs(number) <= 9e15)
            return (long)number;

        return null;
    }

    private static bool? RequireBool(JsonObject values, string key)
    {
        if (values[key] is null)
            return null;

        return ReadBool(values, key) ?? throw Invalid(key, "Use true or false.");
    }

    private static long? RequireLong(JsonObject values, string key, long min, long max)
    {
        if (values[key] is null)
            return null;

        var value = ReadLong(values, key);
        if (value == null || value < min || value > max)
            throw Invalid(key, $"Use a whole number from {min} to {max}.");

        return value;
    }

    private static HttpApiException Invalid(string key, string message) =>
        new(StatusCodes.Status400BadRequest, "Invalid configuration", $"{key}: {message}")
        {
            Errors = new Dictionary<string, string> { [key] = message }
        };
}
