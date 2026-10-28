namespace PoDorozi.Application;

public sealed record DistrictDto(string Id, string Name);
public static class Districts
{
    public static readonly DistrictDto[] All = [new("Halytskyi", "Галицький"), new("Frankivskyi", "Франківський"),
        new("Sykhivskyi", "Сихівський"), new("Shevchenkivskyi", "Шевченківський"), new("Lychakivskyi", "Личаківський"), new("Zaliznychnyi", "Залізничний")];
}
public sealed record PreferencesInput(string? PreferredDistrict, bool AllowTelegramContact, bool NotificationsEnabled, string? PreferredNavigation = null);
public sealed record VehicleInput(string Make, string Model, string? Color, int? Year, string? LicensePlate, int PassengerSeats);
public sealed record OwnedVehicleDto(Guid Id, string Make, string Model, string? Color, int? Year, string? LicensePlate,
    int PassengerSeats, bool Archived, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);
public sealed record PublicProfileDto(Guid Id, string DisplayName, string? PhotoUrl, string? ContactUrl, IReadOnlyList<VehicleDto> Vehicles, bool Blocked);
public sealed record BookingInput(int Seats, string? Message, Guid SubmissionKey);
public sealed record BookingDto(Guid Id, TripDto Trip, PublicDriverDto Passenger, int Seats, string? Message, string Status, DateTimeOffset CreatedAt, DateTimeOffset? ObservedAt = null,
    GeoPointDto? Pickup = null, GeoPointDto? Dropoff = null, string PickupState = "Waiting");
public sealed record OfferInput(Guid TripId, string? Message);
public sealed record OfferDto(Guid Id, Guid RideRequestId, TripDto Trip, PublicDriverDto Passenger, int Seats, string? Message, string Status, Guid? BookingId, DateTimeOffset? ObservedAt = null);
public sealed record ConversationInput(Guid TripId, Guid PassengerId);
public sealed record ConversationDto(Guid Id, Guid? TripId, PublicDriverDto Other, DateTimeOffset CreatedAt, Guid? RideRequestId = null);
public sealed record ConversationDetailsDto(Guid Id, Guid? TripId, string From, string To, PublicDriverDto Other,
    string TripStatus, string? BookingStatus, bool CanSend, IReadOnlyList<NotificationDto> Updates, DateTimeOffset ObservedAt, Guid? BookingId = null, bool IsDriver = false,
    Guid? RideRequestId = null, string? RequestOfferStatus = null, DateTimeOffset? DepartureAt = null, int? Seats = null, decimal? PricePerSeat = null, string? RequestStatus = null);
public sealed record MessageInput(string Text, Guid SubmissionKey);
public sealed record MessageDto(Guid Id, Guid SenderId, string Text, DateTimeOffset CreatedAt);
public sealed record NotificationDto(Guid Id, string Text, string Target, DateTimeOffset CreatedAt, DateTimeOffset? ReadAt);
public interface IProfileVehicles
{
    Task<ProfileDto> Preferences(Guid userId, PreferencesInput input, CancellationToken ct);
    Task<PublicProfileDto> PublicProfile(Guid viewer, Guid target, CancellationToken ct);
    Task<IReadOnlyList<OwnedVehicleDto>> Vehicles(Guid owner, CancellationToken ct);
    Task<OwnedVehicleDto> SaveVehicle(Guid owner, Guid? id, VehicleInput input, CancellationToken ct);
    Task ArchiveVehicle(Guid owner, Guid id, CancellationToken ct);
    Task Block(Guid owner, Guid target, bool blocked, CancellationToken ct);
}
public interface IBookingService
{
    Task<BookingDto> Request(Guid user, Guid trip, BookingInput input, CancellationToken ct);
    Task<BookingDto> Transition(Guid user, Guid id, string action, CancellationToken ct);
    Task<PageDto<BookingDto>> List(Guid user, int page, CancellationToken ct, string? role = null);
    Task<BookingDto> Find(Guid user, Guid id, CancellationToken ct);
    Task<BookingDto?> ForTrip(Guid user, Guid trip, CancellationToken ct);
    Task CancelTrip(Guid user, Guid trip, CancellationToken ct);
    Task<OfferDto> Offer(Guid user, Guid request, OfferInput input, CancellationToken ct);
    Task<OfferDto> Respond(Guid user, Guid id, bool accept, CancellationToken ct);
    Task<PageDto<OfferDto>> Offers(Guid user, int page, CancellationToken ct);
    Task<OfferDto> FindOffer(Guid user, Guid id, CancellationToken ct);
}
public interface ICommunicationService
{
    Task<ConversationDetailsDto> Conversation(Guid user, Guid id, CancellationToken ct);
    Task<ConversationDto> Open(Guid user, ConversationInput input, CancellationToken ct);
    Task<ConversationDto> OpenRequest(Guid user, Guid request, CancellationToken ct);
    Task RespondToRequest(Guid user, Guid conversation, bool accept, CancellationToken ct);
    Task<PageDto<ConversationDto>> Conversations(Guid user, int page, CancellationToken ct);
    Task<PageDto<MessageDto>> Messages(Guid user, Guid conversation, int page, CancellationToken ct);
    Task<MessageDto> Send(Guid user, Guid conversation, MessageInput input, CancellationToken ct);
    Task<PageDto<NotificationDto>> Notifications(Guid user, int page, CancellationToken ct);
    Task ReadNotification(Guid user, Guid id, CancellationToken ct);
}
