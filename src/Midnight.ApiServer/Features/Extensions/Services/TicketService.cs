using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Midnight.ApiServer.Core.Database;
using Midnight.ApiServer.Core.Http;
using Midnight.ApiServer.Core.Security;
using Midnight.ApiServer.Features.Extensions.Entities;
using Midnight.Shared;
using Midnight.Shared.Enums;
using Midnight.Shared.Http;
using Midnight.Shared.Http.Extensions;

namespace Midnight.ApiServer.Features.Extensions.Services;

/// <summary>Who works on a ticket: the user and whether they are staff (admin.tickets.read / admin.tickets.write)</summary>
public record TicketActor(int UserId, bool StaffRead, bool StaffWrite)
{
    public static TicketActor From(ClaimsPrincipal principal) => new(
        principal.GetUserId(),
        principal.HasPermission(Permissions.AdminTicketsRead),
        principal.HasPermission(Permissions.AdminTicketsWrite));
}

/// <summary>Support tickets (support-tickets extension). Every method answers 404 while the extension is disabled.</summary>
public class TicketService
{
    private readonly DataContext _context;
    private readonly ExtensionFeatureService _features;
    private readonly TimeProvider _time;
    private readonly ILogger<TicketService> _logger;

    public TicketService(DataContext context, ExtensionFeatureService features, TimeProvider time, ILogger<TicketService> logger)
    {
        _context = context;
        _features = features;
        _time = time;
        _logger = logger;
    }

    /// <summary>Tickets of the user (Mine) or of everyone (staff list)</summary>
    public async Task<PagedResult<TicketSummaryResponse>> ListAsync(int? ownerId, PagedQuery query, TicketStatus? status, CancellationToken cancellationToken = default)
    {
        await _features.RequireTicketsAsync(cancellationToken);

        var tickets = _context.SupportTickets.AsNoTracking();

        if (ownerId != null)
            tickets = tickets.Where(x => x.UserId == ownerId);

        if (status != null)
            tickets = tickets.Where(x => x.Status == status);

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim().ToLower();
            tickets = tickets.Where(x => x.Subject.ToLower().Contains(search) || x.User.Username.ToLower().Contains(search));
        }

        tickets = (query.SortBy?.ToLowerInvariant(), query.SortDescending) switch
        {
            ("subject", false) => tickets.OrderBy(x => x.Subject),
            ("subject", true) => tickets.OrderByDescending(x => x.Subject),
            ("createdat", false) => tickets.OrderBy(x => x.CreatedAt),
            ("createdat", true) => tickets.OrderByDescending(x => x.CreatedAt),
            ("updatedat", false) => tickets.OrderBy(x => x.UpdatedAt),
            // Newest activity first by default
            _ => tickets.OrderByDescending(x => x.UpdatedAt).ThenByDescending(x => x.Id)
        };

        var total = await tickets.CountAsync(cancellationToken);
        var items = await tickets
            .Skip((query.SafePage - 1) * query.SafePageSize)
            .Take(query.SafePageSize)
            .Select(x => new TicketSummaryResponse
            {
                Id = x.Id,
                Subject = x.Subject,
                Status = x.Status,
                UserId = x.UserId,
                Username = x.User.Username,
                MessageCount = x.Messages.Count,
                CreatedAt = x.CreatedAt,
                UpdatedAt = x.UpdatedAt,
                ClosedAt = x.ClosedAt
            })
            .ToListAsync(cancellationToken);

        return new PagedResult<TicketSummaryResponse>
        {
            Items = items,
            TotalCount = total,
            Page = query.SafePage,
            PageSize = query.SafePageSize
        };
    }

    public async Task<TicketDetailResponse> GetAsync(int ticketId, TicketActor actor, CancellationToken cancellationToken = default)
    {
        await _features.RequireTicketsAsync(cancellationToken);
        var ticket = await FindVisibleAsync(ticketId, actor, tracking: false, cancellationToken);
        return await ToDetailAsync(ticket, cancellationToken);
    }

    public async Task<TicketDetailResponse> CreateAsync(TicketActor actor, bool canCreate, CreateTicketRequest request, CancellationToken cancellationToken = default)
    {
        await _features.RequireTicketsAsync(cancellationToken);

        if (!canCreate)
            throw HttpApiException.Forbidden("Ticket creation disabled", "Opening new tickets is currently disabled.");

        var subject = ValidateSubject(request.Subject);
        var body = ValidateMessage(request.Message);
        var now = _time.GetUtcNow();

        var ticket = new SupportTicket
        {
            UserId = actor.UserId,
            Subject = subject,
            Status = TicketStatus.Open,
            CreatedAt = now,
            UpdatedAt = now,
            Messages =
            [
                new SupportTicketMessage { AuthorId = actor.UserId, IsStaff = false, Body = body, CreatedAt = now }
            ]
        };

        _context.SupportTickets.Add(ticket);
        await _context.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("User {UserId} opened support ticket {TicketId}", actor.UserId, ticket.Id);
        return await ToDetailAsync(ticket, cancellationToken);
    }

    public async Task<TicketDetailResponse> ReplyAsync(int ticketId, TicketActor actor, TicketReplyRequest request, CancellationToken cancellationToken = default)
    {
        await _features.RequireTicketsAsync(cancellationToken);

        var ticket = await FindVisibleAsync(ticketId, actor, tracking: true, cancellationToken);
        var isOwner = ticket.UserId == actor.UserId;

        // Staff with read access only may look, not answer
        if (!isOwner && !actor.StaffWrite)
            throw HttpApiException.Forbidden("Forbidden", "You are not allowed to answer tickets.");

        if (ticket.Status == TicketStatus.Closed)
            throw HttpApiException.Conflict("Ticket closed", "The ticket is closed. Reopen it to answer.");

        var body = ValidateMessage(request.Message);
        var now = _time.GetUtcNow();
        var asStaff = !isOwner;

        _context.SupportTicketMessages.Add(new SupportTicketMessage
        {
            TicketId = ticket.Id,
            AuthorId = actor.UserId,
            IsStaff = asStaff,
            Body = body,
            CreatedAt = now
        });

        ticket.Status = asStaff ? TicketStatus.Answered : TicketStatus.Open;
        ticket.UpdatedAt = now;
        await _context.SaveChangesAsync(cancellationToken);

        return await ToDetailAsync(ticket, cancellationToken);
    }

    /// <summary>Owners may only close their ticket, the staff (admin.tickets.write) may also reopen it</summary>
    public async Task<TicketDetailResponse> SetStatusAsync(int ticketId, TicketActor actor, TicketStatus status, CancellationToken cancellationToken = default)
    {
        await _features.RequireTicketsAsync(cancellationToken);

        if (!Enum.IsDefined(status))
            throw HttpApiException.BadRequest("Invalid status");

        var ticket = await FindVisibleAsync(ticketId, actor, tracking: true, cancellationToken);
        var isOwner = ticket.UserId == actor.UserId;

        if (!actor.StaffWrite && !(isOwner && status == TicketStatus.Closed))
            throw HttpApiException.Forbidden("Forbidden", "You can only close your own tickets.");

        if (ticket.Status != status)
        {
            var now = _time.GetUtcNow();
            ticket.Status = status;
            ticket.ClosedAt = status == TicketStatus.Closed ? now : null;
            ticket.UpdatedAt = now;
            await _context.SaveChangesAsync(cancellationToken);

            _logger.LogInformation("User {UserId} set support ticket {TicketId} to {Status}", actor.UserId, ticket.Id, status);
        }

        return await ToDetailAsync(ticket, cancellationToken);
    }

    public async Task DeleteAsync(int ticketId, TicketActor actor, CancellationToken cancellationToken = default)
    {
        await _features.RequireTicketsAsync(cancellationToken);

        if (!actor.StaffWrite)
            throw HttpApiException.Forbidden("Forbidden", "Only the staff can delete tickets.");

        var ticket = await _context.SupportTickets.FirstOrDefaultAsync(x => x.Id == ticketId, cancellationToken)
                     ?? throw HttpApiException.NotFound("Ticket not found");

        _context.SupportTickets.Remove(ticket);
        await _context.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("User {UserId} deleted support ticket {TicketId}", actor.UserId, ticketId);
    }

    /// <summary>Other users' tickets are reported as not found unless the actor is staff</summary>
    private async Task<SupportTicket> FindVisibleAsync(int ticketId, TicketActor actor, bool tracking, CancellationToken cancellationToken)
    {
        var tickets = tracking ? _context.SupportTickets : _context.SupportTickets.AsNoTracking();

        var ticket = await tickets.FirstOrDefaultAsync(x => x.Id == ticketId, cancellationToken);
        if (ticket == null || (ticket.UserId != actor.UserId && !actor.StaffRead && !actor.StaffWrite))
            throw HttpApiException.NotFound("Ticket not found");

        return ticket;
    }

    private async Task<TicketDetailResponse> ToDetailAsync(SupportTicket ticket, CancellationToken cancellationToken)
    {
        var username = await _context.Users
            .Where(x => x.Id == ticket.UserId)
            .Select(x => x.Username)
            .FirstOrDefaultAsync(cancellationToken) ?? "";

        var messages = await _context.SupportTicketMessages
            .AsNoTracking()
            .Where(x => x.TicketId == ticket.Id)
            .OrderBy(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .Select(x => new TicketMessageResponse
            {
                Id = x.Id,
                AuthorId = x.AuthorId,
                AuthorName = x.Author != null ? x.Author.Username : null,
                IsStaff = x.IsStaff,
                Body = x.Body,
                CreatedAt = x.CreatedAt
            })
            .ToListAsync(cancellationToken);

        return new TicketDetailResponse
        {
            Id = ticket.Id,
            Subject = ticket.Subject,
            Status = ticket.Status,
            UserId = ticket.UserId,
            Username = username,
            MessageCount = messages.Count,
            CreatedAt = ticket.CreatedAt,
            UpdatedAt = ticket.UpdatedAt,
            ClosedAt = ticket.ClosedAt,
            Messages = messages
        };
    }

    private static string ValidateSubject(string? subject)
    {
        var value = subject?.Trim() ?? "";
        if (value.Length is < 3 or > TicketLimits.SubjectLength)
            throw Invalid("subject", $"The subject must have 3 to {TicketLimits.SubjectLength} characters.");

        return value;
    }

    private static string ValidateMessage(string? message)
    {
        var value = message?.Trim() ?? "";
        if (value.Length is < 1 or > TicketLimits.MessageLength)
            throw Invalid("message", $"The message must have 1 to {TicketLimits.MessageLength} characters.");

        return value;
    }

    private static HttpApiException Invalid(string field, string message) =>
        new(StatusCodes.Status400BadRequest, "Validation failed", message)
        {
            Errors = new Dictionary<string, string> { [field] = message }
        };
}
