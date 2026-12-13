using Midnight.ApiServer.Features.Users.Entities;
using Midnight.Shared.Enums;

namespace Midnight.ApiServer.Features.Extensions.Entities;

public static class TicketLimits
{
    public const int SubjectLength = 128;
    public const int MessageLength = 8000;
}

/// <summary>Support ticket of the support-tickets extension, deleted together with its owner</summary>
public class SupportTicket
{
    public int Id { get; set; }

    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public string Subject { get; set; } = "";

    public TicketStatus Status { get; set; } = TicketStatus.Open;

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Last reply or status change, used for sorting</summary>
    public DateTimeOffset UpdatedAt { get; set; }

    public DateTimeOffset? ClosedAt { get; set; }

    public List<SupportTicketMessage> Messages { get; set; } = [];
}

public class SupportTicketMessage
{
    public int Id { get; set; }

    public int TicketId { get; set; }
    public SupportTicket Ticket { get; set; } = null!;

    /// <summary>Null once the author was deleted, the message stays</summary>
    public int? AuthorId { get; set; }
    public User? Author { get; set; }

    /// <summary>Written as staff (admin.tickets.write) and not as the ticket owner</summary>
    public bool IsStaff { get; set; }

    public string Body { get; set; } = "";

    public DateTimeOffset CreatedAt { get; set; }
}
