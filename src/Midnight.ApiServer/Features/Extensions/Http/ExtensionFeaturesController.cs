using Microsoft.AspNetCore.Mvc;
using Midnight.ApiServer.Core.Http;
using Midnight.ApiServer.Core.Security;
using Midnight.ApiServer.Features.Extensions.Services;
using Midnight.Shared;
using Midnight.Shared.Enums;
using Midnight.Shared.Http;
using Midnight.Shared.Http.Extensions;

namespace Midnight.ApiServer.Features.Extensions.Http;

// User facing apis of the built-in feature extensions. While an extension is disabled its endpoints answer 404.

[ApiController]
[Route("api/extensions/features")]
[RequirePermission(Permissions.AccountRead)]
public class ExtensionFeaturesController : ControllerBase
{
    private readonly ExtensionFeatureService _features;

    public ExtensionFeaturesController(ExtensionFeatureService features)
    {
        _features = features;
    }

    /// <summary>Which built-in features are enabled, used by the navigation</summary>
    [HttpGet]
    public Task<ExtensionFeaturesResponse> Get(CancellationToken cancellationToken)
        => _features.GetFeaturesAsync(User, cancellationToken);
}

[ApiController]
[Route("api/tickets")]
[RequirePermission(Permissions.AccountRead)]
public class TicketsController : ControllerBase
{
    private readonly TicketService _tickets;
    private readonly ExtensionFeatureService _features;

    public TicketsController(TicketService tickets, ExtensionFeatureService features)
    {
        _tickets = tickets;
        _features = features;
    }

    /// <summary>The own tickets</summary>
    [HttpGet]
    public Task<PagedResult<TicketSummaryResponse>> List([FromQuery] PagedQuery query, [FromQuery] TicketStatus? status, CancellationToken cancellationToken)
        => _tickets.ListAsync(User.GetUserId(), query, status, cancellationToken);

    [HttpGet("{id:int}")]
    public Task<TicketDetailResponse> Get(int id, CancellationToken cancellationToken)
        => _tickets.GetAsync(id, TicketActor.From(User), cancellationToken);

    [HttpPost]
    [RequirePermission(Permissions.AccountWrite)]
    public async Task<TicketDetailResponse> Create([FromBody] CreateTicketRequest request, CancellationToken cancellationToken)
    {
        var config = await _features.RequireTicketsAsync(cancellationToken);
        return await _tickets.CreateAsync(TicketActor.From(User), ExtensionFeatureService.CanCreateTicket(User, config), request, cancellationToken);
    }

    [HttpPost("{id:int}/messages")]
    [RequirePermission(Permissions.AccountWrite)]
    public Task<TicketDetailResponse> Reply(int id, [FromBody] TicketReplyRequest request, CancellationToken cancellationToken)
        => _tickets.ReplyAsync(id, TicketActor.From(User), request, cancellationToken);

    /// <summary>Close the own ticket</summary>
    [HttpPost("{id:int}/close")]
    [RequirePermission(Permissions.AccountWrite)]
    public Task<TicketDetailResponse> Close(int id, CancellationToken cancellationToken)
        => _tickets.SetStatusAsync(id, TicketActor.From(User), TicketStatus.Closed, cancellationToken);
}

[ApiController]
[Route("api/admin/tickets")]
[RequirePermission(Permissions.AdminTicketsRead)]
public class AdminTicketsController : ControllerBase
{
    private readonly TicketService _tickets;

    public AdminTicketsController(TicketService tickets)
    {
        _tickets = tickets;
    }

    /// <summary>Tickets of every user</summary>
    [HttpGet]
    public Task<PagedResult<TicketSummaryResponse>> List([FromQuery] PagedQuery query, [FromQuery] TicketStatus? status, CancellationToken cancellationToken)
        => _tickets.ListAsync(null, query, status, cancellationToken);

    [HttpGet("{id:int}")]
    public Task<TicketDetailResponse> Get(int id, CancellationToken cancellationToken)
        => _tickets.GetAsync(id, TicketActor.From(User), cancellationToken);

    [HttpPost("{id:int}/messages")]
    [RequirePermission(Permissions.AdminTicketsWrite)]
    public Task<TicketDetailResponse> Reply(int id, [FromBody] TicketReplyRequest request, CancellationToken cancellationToken)
        => _tickets.ReplyAsync(id, TicketActor.From(User), request, cancellationToken);

    /// <summary>Close or reopen</summary>
    [HttpPut("{id:int}/status")]
    [RequirePermission(Permissions.AdminTicketsWrite)]
    public Task<TicketDetailResponse> SetStatus(int id, [FromBody] TicketStatusRequest request, CancellationToken cancellationToken)
        => _tickets.SetStatusAsync(id, TicketActor.From(User), request.Status, cancellationToken);

    [HttpDelete("{id:int}")]
    [RequirePermission(Permissions.AdminTicketsWrite)]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        await _tickets.DeleteAsync(id, TicketActor.From(User), cancellationToken);
        return NoContent();
    }
}

[ApiController]
[Route("api/coins")]
[RequirePermission(Permissions.AccountRead)]
public class CoinsController : ControllerBase
{
    private readonly CoinService _coins;

    public CoinsController(CoinService coins)
    {
        _coins = coins;
    }

    /// <summary>The own balance</summary>
    [HttpGet]
    public Task<CoinBalanceResponse> Get(CancellationToken cancellationToken)
        => _coins.GetBalanceAsync(User.GetUserId(), cancellationToken);
}

[ApiController]
[Route("api/admin/coins")]
[RequirePermission(Permissions.AdminCoinsRead)]
public class AdminCoinsController : ControllerBase
{
    private readonly CoinService _coins;

    public AdminCoinsController(CoinService coins)
    {
        _coins = coins;
    }

    [HttpGet]
    public Task<PagedResult<CoinBalanceResponse>> List([FromQuery] PagedQuery query, CancellationToken cancellationToken)
        => _coins.ListBalancesAsync(query, cancellationToken);

    [HttpGet("{userId:int}")]
    public Task<CoinBalanceResponse> Get(int userId, CancellationToken cancellationToken)
        => _coins.GetBalanceAsync(userId, cancellationToken);

    [HttpPut("{userId:int}")]
    [RequirePermission(Permissions.AdminCoinsWrite)]
    public Task<CoinBalanceResponse> Update(int userId, [FromBody] CoinBalanceUpdateRequest request, CancellationToken cancellationToken)
        => _coins.UpdateBalanceAsync(userId, request, User.GetUserId(), cancellationToken);
}

[ApiController]
[Route("api/coin-farm")]
[RequirePermission(Permissions.AccountRead)]
public class CoinFarmController : ControllerBase
{
    private readonly CoinService _coins;

    public CoinFarmController(CoinService coins)
    {
        _coins = coins;
    }

    [HttpGet]
    public Task<CoinFarmStatusResponse> Get(CancellationToken cancellationToken)
        => _coins.GetFarmStatusAsync(User.GetUserId(), cancellationToken);

    /// <summary>Sent by the open farm page, credits every full interval. Only with a login session, not with api keys.</summary>
    [HttpPost("heartbeat")]
    [RequirePermission(Permissions.AccountWrite)]
    public Task<CoinFarmStatusResponse> Heartbeat(CancellationToken cancellationToken)
    {
        if (User.IsApiKey())
            throw HttpApiException.Forbidden("Not available with api keys", "The coin farm only works in the panel.");

        return _coins.HeartbeatAsync(User.GetUserId(), cancellationToken);
    }
}
