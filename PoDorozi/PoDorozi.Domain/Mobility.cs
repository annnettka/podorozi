namespace PoDorozi.Domain;

public enum District { Halytskyi, Frankivskyi, Sykhivskyi, Shevchenkivskyi, Lychakivskyi, Zaliznychnyi }
public enum BookingStatus { Pending, Confirmed, Rejected, Cancelled }
public enum OfferStatus { Pending, Accepted, Rejected, Cancelled }
public sealed class Booking
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TripId { get; set; }
    public Trip Trip { get; set; } = null!;
    public Guid PassengerId { get; set; }
    public User Passenger { get; set; } = null!;
    public int Seats { get; set; }
    public string? Message { get; set; }
    public BookingStatus Status { get; set; }
    public Guid SubmissionKey { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public double? PickupLatitude { get; set; }
    public double? PickupLongitude { get; set; }
    public double? DropoffLatitude { get; set; }
    public double? DropoffLongitude { get; set; }
    public double? PickupProgressMeters { get; set; }
    public double? DropoffProgressMeters { get; set; }
    public string PickupState { get; set; } = "Waiting";
    public bool ApproachAlerts { get; set; }
    public double? DetourSeconds { get; set; }
}
public sealed class TripOffer
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RideRequestId { get; set; }
    public RideRequest RideRequest { get; set; } = null!;
    public Guid TripId { get; set; }
    public Trip Trip { get; set; } = null!;
    public string? Message { get; set; }
    public OfferStatus Status { get; set; }
    public Guid? BookingId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
public sealed class Conversation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? TripId { get; set; }
    public Trip? Trip { get; set; }
    // A request proposal uses the same private thread and messages, before a trip exists.
    public Guid? RideRequestId { get; set; }
    public RideRequest? RideRequest { get; set; }
    public Guid? DriverId { get; set; }
    public User? Driver { get; set; }
    public RequestOfferStatus? RequestOfferStatus { get; set; }
    public Guid PassengerId { get; set; }
    public User Passenger { get; set; } = null!;
    public DateTimeOffset CreatedAt { get; set; }
}
// Acceptance permits discussion only. TripOffer remains the formal, capacity-checked booking offer.
public enum RequestOfferStatus { Draft, Pending, Accepted, Rejected }
public sealed class Message
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ConversationId { get; set; }
    public Conversation Conversation { get; set; } = null!;
    public Guid SenderId { get; set; }
    public User Sender { get; set; } = null!;
    public Guid SubmissionKey { get; set; }
    public string Text { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}
public sealed class Notification
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public string Text { get; set; } = "";
    public string Target { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ReadAt { get; set; }
    public string? DedupKey { get; set; }
}
public sealed class NotificationOutbox
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid NotificationId { get; set; }
    public Notification Notification { get; set; } = null!;
    public int Attempts { get; set; }
    public DateTimeOffset AvailableAt { get; set; }
    public DateTimeOffset? DeliveredAt { get; set; }
    public string? PermanentError { get; set; }
}
public sealed class UserBlock
{
    public Guid UserId { get; set; }
    public Guid TargetId { get; set; }
}
public sealed class OperationException(int status, string message) : Exception(message)
{
    public int Status { get; } = status;
}
