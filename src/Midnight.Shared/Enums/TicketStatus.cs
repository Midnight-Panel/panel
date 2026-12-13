namespace Midnight.Shared.Enums;

/// <summary>State of a support ticket (support-tickets extension)</summary>
public enum TicketStatus
{
    /// <summary>Waiting for an answer of the staff</summary>
    Open = 0,

    /// <summary>The staff answered last, waiting for the user</summary>
    Answered = 1,

    /// <summary>Closed, no more replies until it is reopened</summary>
    Closed = 2
}
