namespace PoDorozi.Application;

public sealed record InboxSummaryDto(int UnreadCount, int ActionableCount);
public sealed class InboxItemDto
{
    public string Target { get; set; } = "";
    public string Kind { get; set; } = "";
    public Guid? TripId { get; set; }
    public string Title { get; set; } = "";
    public string Preview { get; set; } = "";
    public string Person { get; set; } = "";
    public string Status { get; set; } = "";
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? DepartureAt { get; set; }
    public int UnreadCount { get; set; }
    public bool Actionable { get; set; }
    public string? PhotoUrl { get; set; }
    public bool OwnMessage { get; set; }
    public bool HasSystemUpdate { get; set; }
    public DateTimeOffset? LastMessageAt { get; set; }
}
public sealed record InboxReadInput(string Target, DateTimeOffset SeenThrough);
public sealed class JourneyDto
{
    public Guid TripId { get; set; }
    public Guid? BookingId { get; set; }
    public bool IsDriver { get; set; }
    public string From { get; set; } = "";
    public string To { get; set; } = "";
    public string Person { get; set; } = "";
    public DateTimeOffset DepartureAt { get; set; }
    public string Status { get; set; } = "";
    public int Seats { get; set; }
    public bool CanMessage { get; set; }
    public Guid? ConversationId { get; set; }
}
public interface IInboxService
{
    Task<InboxSummaryDto> Summary(Guid user, CancellationToken ct);
    Task<PageDto<InboxItemDto>> List(Guid user, string filter, int page, Guid? trip, CancellationToken ct);
    Task Read(Guid user, InboxReadInput input, CancellationToken ct);
    Task<PageDto<JourneyDto>> Journeys(Guid user, string view, int page, CancellationToken ct);
    Task<JourneyDto?> NextTrip(Guid user, CancellationToken ct);
}
