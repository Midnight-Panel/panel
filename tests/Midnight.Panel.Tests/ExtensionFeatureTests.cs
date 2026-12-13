using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Midnight.ApiServer.Core.Configuration;
using Midnight.ApiServer.Core.Database;
using Midnight.ApiServer.Core.Http;
using Midnight.ApiServer.Features.Extensions.Services;
using Midnight.ApiServer.Features.Users.Entities;
using Midnight.Shared;
using Midnight.Shared.Enums;
using Midnight.Shared.Http;
using Midnight.Shared.Http.Extensions;

namespace Midnight.Panel.Tests;

/// <summary>Built-in feature extensions: support tickets, coins and the AFK coin farm</summary>
public sealed class ExtensionFeatureTests : IAsyncLifetime
{
    private sealed class ManualTime : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 13, 10, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
        public void Advance(TimeSpan by) => Now += by;
    }

    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly ManualTime _time = new();
    private readonly string _storage = Path.Combine(Path.GetTempPath(), "midnight-tests-" + Guid.NewGuid().ToString("N"));
    private ServiceProvider _services = null!;
    private int _userId;
    private int _otherUserId;
    private int _staffId;

    private TicketActor UserActor => new(_userId, false, false);
    private TicketActor OtherActor => new(_otherUserId, false, false);
    private TicketActor StaffActor => new(_staffId, true, true);

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpClient();
        services.AddSingleton<TimeProvider>(_time);
        services.AddSingleton(new StoragePaths(_storage));
        services.AddDbContext<SqliteDataContext>(options => options.UseSqlite(_connection));
        services.AddScoped<DataContext>(provider => provider.GetRequiredService<SqliteDataContext>());
        services.AddScoped<IExtensionService, ExtensionService>();
        services.AddScoped<ExtensionFeatureService>();
        services.AddScoped<TicketService>();
        services.AddScoped<CoinService>();
        _services = services.BuildServiceProvider();

        await RunAsync(async provider =>
        {
            var context = provider.GetRequiredService<DataContext>();
            await context.Database.EnsureCreatedAsync();

            var now = DateTimeOffset.UtcNow;
            var user = new User { Username = "user", Email = "user@example.com", SecurityStamp = "a", CreatedAt = now };
            var other = new User { Username = "other", Email = "other@example.com", SecurityStamp = "b", CreatedAt = now };
            var staff = new User { Username = "staff", Email = "staff@example.com", SecurityStamp = "c", CreatedAt = now };
            context.Users.AddRange(user, other, staff);
            await context.SaveChangesAsync();

            _userId = user.Id;
            _otherUserId = other.Id;
            _staffId = staff.Id;
            return 0;
        });
    }

    public async Task DisposeAsync()
    {
        await _services.DisposeAsync();
        await _connection.DisposeAsync();
        if (Directory.Exists(_storage))
            Directory.Delete(_storage, recursive: true);
    }

    private async Task<T> RunAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = _services.CreateAsyncScope();
        return await action(scope.ServiceProvider);
    }

    private Task<T> Tickets<T>(Func<TicketService, Task<T>> action) => RunAsync(p => action(p.GetRequiredService<TicketService>()));
    private Task<T> Coins<T>(Func<CoinService, Task<T>> action) => RunAsync(p => action(p.GetRequiredService<CoinService>()));

    /// <summary>Seeds the built-in extensions (like opening the extensions page) and returns their ids</summary>
    private Task<Dictionary<string, int>> SeedAsync() => RunAsync(async provider =>
    {
        var list = await provider.GetRequiredService<IExtensionService>().ListAsync(new PagedQuery { PageSize = 100 });
        return list.Items.Where(x => x.IsCore).ToDictionary(x => x.Identifier, x => x.Id);
    });

    private async Task EnableAsync(string identifier, string? configJson = null, bool enabled = true)
    {
        var ids = await SeedAsync();
        await RunAsync(async provider =>
        {
            var extensions = provider.GetRequiredService<IExtensionService>();
            await extensions.ToggleAsync(ids[identifier], enabled);
            if (configJson != null)
                await extensions.UpdateConfigAsync(ids[identifier], configJson);
            return 0;
        });
    }

    private static async Task<int> StatusOf(Func<Task> action)
    {
        var exception = await Assert.ThrowsAsync<HttpApiException>(action);
        return exception.StatusCode;
    }

    // ─── Extensions ─────────────────────────────────────────────────────

    [Fact]
    public async Task BuiltinExtensionsAreSeededDisabledAndCantBeUninstalled()
    {
        var ids = await SeedAsync();
        Assert.Equal(BuiltinExtensions.Identifiers.OrderBy(x => x), ids.Keys.OrderBy(x => x));

        await RunAsync(async provider =>
        {
            var extensions = provider.GetRequiredService<IExtensionService>();

            foreach (var id in ids.Values)
            {
                var detail = await extensions.GetByIdAsync(id);
                Assert.False(detail.IsEnabled);
                Assert.True(detail.IsCore);
                Assert.Equal(400, await StatusOf(() => extensions.DeleteAsync(id)));
            }

            // Seeding again doesn't duplicate them, the example extensions are still added on a fresh panel
            var all = await extensions.ListAsync(new PagedQuery { PageSize = 100 });
            Assert.Equal(3, all.Items.Count(x => x.IsCore));
            Assert.Contains(all.Items, x => x.Identifier == "discord-webhook");

            Assert.Equal(400, await StatusOf(() => extensions.InstallAsync(new ExtensionInstallRequest { Identifier = "coins", Name = "Fake" })));
            return 0;
        });
    }

    [Fact]
    public async Task BuiltinConfigurationIsValidatedAndNormalized()
    {
        var ids = await SeedAsync();

        await RunAsync(async provider =>
        {
            var extensions = provider.GetRequiredService<IExtensionService>();
            var farm = ids[BuiltinExtensions.CoinFarm];

            Assert.Equal(400, await StatusOf(() => extensions.UpdateConfigAsync(farm, """{"intervalMinutes": 0}""")));
            Assert.Equal(400, await StatusOf(() => extensions.UpdateConfigAsync(farm, """{"coinsPerInterval": 1.5}""")));
            Assert.Equal(400, await StatusOf(() => extensions.UpdateConfigAsync(farm, """{"dailyLimit": -1}""")));
            Assert.Equal(400, await StatusOf(() => extensions.UpdateConfigAsync(farm, "[]")));
            Assert.Equal(400, await StatusOf(() => extensions.UpdateConfigAsync(ids[BuiltinExtensions.Tickets], """{"allowUserTickets": "yes"}""")));

            var saved = await extensions.UpdateConfigAsync(farm, """{"intervalMinutes": 2.0, "coinsPerInterval": 10, "unknown": true}""");
            var config = BuiltinExtensions.ReadCoinFarmConfig(saved.ConfigValuesJson);
            Assert.Equal(new CoinFarmConfig(2, 10, 0), config);
            Assert.DoesNotContain("unknown", saved.ConfigValuesJson);
            return 0;
        });
    }

    [Fact]
    public async Task DisabledExtensionsAnswerNotFound()
    {
        await SeedAsync();

        Assert.Equal(404, await StatusOf(() => Tickets(s => s.ListAsync(_userId, new PagedQuery(), null))));
        Assert.Equal(404, await StatusOf(() => Tickets(s => s.CreateAsync(UserActor, true, new CreateTicketRequest { Subject = "Help me", Message = "Hi" }))));
        Assert.Equal(404, await StatusOf(() => Coins(s => s.GetBalanceAsync(_userId))));
        Assert.Equal(404, await StatusOf(() => Coins(s => s.HeartbeatAsync(_userId))));

        // The farm also needs the coins extension
        await EnableAsync(BuiltinExtensions.CoinFarm);
        Assert.Equal(404, await StatusOf(() => Coins(s => s.HeartbeatAsync(_userId))));

        var features = await RunAsync(p => p.GetRequiredService<ExtensionFeatureService>()
            .GetFeaturesAsync(ServerAccessTests.CreatePrincipal(_userId, [])));
        Assert.False(features.Tickets.Enabled);
        Assert.False(features.Coins.Enabled);
        Assert.False(features.CoinFarm.Enabled);
    }

    // ─── Tickets ────────────────────────────────────────────────────────

    [Fact]
    public async Task TicketConversationBetweenUserAndStaff()
    {
        await EnableAsync(BuiltinExtensions.Tickets);

        var ticket = await Tickets(s => s.CreateAsync(UserActor, true, new CreateTicketRequest { Subject = "  Server down  ", Message = "It crashes" }));
        Assert.Equal("Server down", ticket.Subject);
        Assert.Equal(TicketStatus.Open, ticket.Status);
        Assert.Single(ticket.Messages);

        // Other users neither see nor answer it
        Assert.Equal(404, await StatusOf(() => Tickets(s => s.GetAsync(ticket.Id, OtherActor))));
        Assert.Equal(404, await StatusOf(() => Tickets(s => s.ReplyAsync(ticket.Id, OtherActor, new TicketReplyRequest { Message = "x" }))));
        Assert.Empty((await Tickets(s => s.ListAsync(_otherUserId, new PagedQuery(), null))).Items);

        // Read only staff may look but not answer
        var reader = new TicketActor(_staffId, true, false);
        Assert.Equal(ticket.Id, (await Tickets(s => s.GetAsync(ticket.Id, reader))).Id);
        Assert.Equal(403, await StatusOf(() => Tickets(s => s.ReplyAsync(ticket.Id, reader, new TicketReplyRequest { Message = "x" }))));

        var answered = await Tickets(s => s.ReplyAsync(ticket.Id, StaffActor, new TicketReplyRequest { Message = "Restarted it" }));
        Assert.Equal(TicketStatus.Answered, answered.Status);
        Assert.True(answered.Messages[^1].IsStaff);
        Assert.Equal("staff", answered.Messages[^1].AuthorName);

        var open = await Tickets(s => s.ReplyAsync(ticket.Id, UserActor, new TicketReplyRequest { Message = "Thanks" }));
        Assert.Equal(TicketStatus.Open, open.Status);
        Assert.False(open.Messages[^1].IsStaff);

        var all = await Tickets(s => s.ListAsync(null, new PagedQuery(), TicketStatus.Open));
        Assert.Equal(3, Assert.Single(all.Items).MessageCount);

        // The owner closes, can't reopen and can't answer anymore, the staff can reopen
        var closed = await Tickets(s => s.SetStatusAsync(ticket.Id, UserActor, TicketStatus.Closed));
        Assert.Equal(TicketStatus.Closed, closed.Status);
        Assert.NotNull(closed.ClosedAt);
        Assert.Equal(409, await StatusOf(() => Tickets(s => s.ReplyAsync(ticket.Id, UserActor, new TicketReplyRequest { Message = "Again" }))));
        Assert.Equal(403, await StatusOf(() => Tickets(s => s.SetStatusAsync(ticket.Id, UserActor, TicketStatus.Open))));

        var reopened = await Tickets(s => s.SetStatusAsync(ticket.Id, StaffActor, TicketStatus.Open));
        Assert.Null(reopened.ClosedAt);

        // Only the staff deletes
        Assert.Equal(403, await StatusOf(() => Tickets(s => Run(() => s.DeleteAsync(ticket.Id, UserActor)))));
        await Tickets(s => Run(() => s.DeleteAsync(ticket.Id, StaffActor)));
        Assert.Equal(404, await StatusOf(() => Tickets(s => s.GetAsync(ticket.Id, StaffActor))));
        Assert.Equal(0, await RunAsync(p => p.GetRequiredService<DataContext>().SupportTicketMessages.CountAsync()));
    }

    private static async Task<int> Run(Func<Task> action)
    {
        await action();
        return 0;
    }

    [Fact]
    public async Task TicketCreationCanBeTurnedOffForUsers()
    {
        await EnableAsync(BuiltinExtensions.Tickets, """{"allowUserTickets": false}""");

        var config = await RunAsync(p => p.GetRequiredService<ExtensionFeatureService>().RequireTicketsAsync());
        Assert.False(ExtensionFeatureService.CanCreateTicket(ServerAccessTests.CreatePrincipal(_userId, Permissions.UserDefaults), config));
        Assert.True(ExtensionFeatureService.CanCreateTicket(ServerAccessTests.CreatePrincipal(_staffId, [Permissions.AdminTicketsWrite]), config));

        Assert.Equal(403, await StatusOf(() => Tickets(s => s.CreateAsync(UserActor, false, new CreateTicketRequest { Subject = "Hello", Message = "Hi" }))));
        Assert.Equal(400, await StatusOf(() => Tickets(s => s.CreateAsync(UserActor, true, new CreateTicketRequest { Subject = "Hi", Message = "Hi" }))));
        Assert.Equal(400, await StatusOf(() => Tickets(s => s.CreateAsync(UserActor, true, new CreateTicketRequest { Subject = "Hello", Message = "   " }))));
    }

    // ─── Coins ──────────────────────────────────────────────────────────

    [Fact]
    public async Task AdminsSetAndAdjustBalances()
    {
        await EnableAsync(BuiltinExtensions.Coins);

        Assert.Equal(0, (await Coins(s => s.GetBalanceAsync(_userId))).Balance);

        Assert.Equal(100, (await Coins(s => s.UpdateBalanceAsync(_userId, new CoinBalanceUpdateRequest { Mode = "set", Amount = 100 }, _staffId))).Balance);
        Assert.Equal(75, (await Coins(s => s.UpdateBalanceAsync(_userId, new CoinBalanceUpdateRequest { Mode = "adjust", Amount = -25 }, _staffId))).Balance);

        Assert.Equal(400, await StatusOf(() => Coins(s => s.UpdateBalanceAsync(_userId, new CoinBalanceUpdateRequest { Mode = "adjust", Amount = -76 }, _staffId))));
        Assert.Equal(400, await StatusOf(() => Coins(s => s.UpdateBalanceAsync(_userId, new CoinBalanceUpdateRequest { Mode = "set", Amount = -1 }, _staffId))));
        Assert.Equal(400, await StatusOf(() => Coins(s => s.UpdateBalanceAsync(_userId, new CoinBalanceUpdateRequest { Mode = "multiply", Amount = 2 }, _staffId))));
        Assert.Equal(404, await StatusOf(() => Coins(s => s.UpdateBalanceAsync(999, new CoinBalanceUpdateRequest { Mode = "set", Amount = 1 }, _staffId))));

        var list = await Coins(s => s.ListBalancesAsync(new PagedQuery { SortBy = "balance", SortDescending = true }));
        Assert.Equal(3, list.TotalCount);
        Assert.Equal(_userId, list.Items[0].UserId);
        Assert.Equal(75, list.Items[0].Balance);
        Assert.All(list.Items.Skip(1), x => Assert.Equal(0, x.Balance));
    }

    // ─── Coin farm ──────────────────────────────────────────────────────

    private async Task<CoinFarmStatusResponse> HeartbeatAsync() => await Coins(s => s.HeartbeatAsync(_userId));

    /// <summary>Heartbeats every 30 seconds for the given time, returns the coins credited</summary>
    private async Task<long> FarmAsync(TimeSpan duration)
    {
        long credited = 0;
        for (var elapsed = TimeSpan.Zero; elapsed < duration; elapsed += TimeSpan.FromSeconds(30))
        {
            _time.Advance(TimeSpan.FromSeconds(30));
            credited += (await HeartbeatAsync()).Credited;
        }

        return credited;
    }

    [Fact]
    public async Task FarmCreditsOnlyFullIntervalsWhileThePageIsOpen()
    {
        await EnableAsync(BuiltinExtensions.Coins);
        await EnableAsync(BuiltinExtensions.CoinFarm, """{"intervalMinutes": 5, "coinsPerInterval": 3, "dailyLimit": 0}""");

        var first = await HeartbeatAsync();
        Assert.Equal(0, first.Credited);
        Assert.Equal(_time.Now.AddMinutes(5), first.NextCreditAt);

        Assert.Equal(0, await FarmAsync(TimeSpan.FromMinutes(4.5)));
        Assert.Equal(3, await FarmAsync(TimeSpan.FromSeconds(30)));

        // A second tab sending a heartbeat at the same time gets nothing extra
        Assert.Equal(0, (await HeartbeatAsync()).Credited);
        Assert.Equal(0, (await HeartbeatAsync()).Credited);

        Assert.Equal(6, await FarmAsync(TimeSpan.FromMinutes(10)));
        Assert.Equal(9, (await Coins(s => s.GetBalanceAsync(_userId))).Balance);
    }

    [Fact]
    public async Task FarmStartsOverAfterThePageWasClosed()
    {
        await EnableAsync(BuiltinExtensions.Coins);
        await EnableAsync(BuiltinExtensions.CoinFarm, """{"intervalMinutes": 5, "coinsPerInterval": 1}""");

        await HeartbeatAsync();
        await FarmAsync(TimeSpan.FromMinutes(4));

        // Page closed for an hour: no coins for that time, the interval starts again
        _time.Advance(TimeSpan.FromHours(1));
        var back = await HeartbeatAsync();
        Assert.Equal(0, back.Credited);
        Assert.Equal(_time.Now.AddMinutes(5), back.NextCreditAt);

        Assert.Equal(0, await FarmAsync(TimeSpan.FromMinutes(4.5)));
        Assert.Equal(1, await FarmAsync(TimeSpan.FromSeconds(30)));

        // Reading the status never credits anything
        _time.Advance(TimeSpan.FromMinutes(2));
        var status = await Coins(s => s.GetFarmStatusAsync(_userId));
        Assert.Equal(1, status.Balance);
    }

    [Fact]
    public async Task FarmStopsAtTheDailyLimit()
    {
        await EnableAsync(BuiltinExtensions.Coins);
        await EnableAsync(BuiltinExtensions.CoinFarm, """{"intervalMinutes": 1, "coinsPerInterval": 4, "dailyLimit": 10}""");

        await HeartbeatAsync();
        Assert.Equal(10, await FarmAsync(TimeSpan.FromMinutes(5)));

        var status = await HeartbeatAsync();
        Assert.Equal(10, status.EarnedToday);
        Assert.Null(status.NextCreditAt);

        // The next UTC day starts with a fresh limit
        _time.Now = new DateTimeOffset(2026, 12, 14, 0, 0, 0, TimeSpan.Zero);
        await HeartbeatAsync();
        Assert.Equal(4, await FarmAsync(TimeSpan.FromMinutes(1)));
        Assert.Equal(14, (await Coins(s => s.GetBalanceAsync(_userId))).Balance);
    }

    [Fact]
    public async Task StaleAccountVersionIsRejected()
    {
        await EnableAsync(BuiltinExtensions.Coins);
        await Coins(s => s.UpdateBalanceAsync(_userId, new CoinBalanceUpdateRequest { Mode = "set", Amount = 10 }, _staffId));

        // Two requests (tabs) loaded the account before either saved: the second save must fail, the service then retries
        await RunAsync(async provider =>
        {
            await using var other = _services.CreateAsyncScope();
            var first = provider.GetRequiredService<DataContext>();
            var second = other.ServiceProvider.GetRequiredService<DataContext>();

            var a = await first.CoinAccounts.SingleAsync(x => x.UserId == _userId);
            var b = await second.CoinAccounts.SingleAsync(x => x.UserId == _userId);

            a.Balance += 5;
            a.Version++;
            await first.SaveChangesAsync();

            b.Balance += 5;
            b.Version++;
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
            return 0;
        });

        Assert.Equal(15, (await Coins(s => s.GetBalanceAsync(_userId))).Balance);
    }
}
