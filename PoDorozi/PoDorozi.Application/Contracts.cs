using PoDorozi.Domain;

namespace PoDorozi.Application;

public sealed record LocationDto(Guid Id, string Name, string Area, double? Latitude = null, double? Longitude = null, string? CoordinateSource = null, string? District = null);
public sealed record GeoPointDto(double Latitude, double Longitude)
{
    public GeoPoint ToDomain() => new(Latitude, Longitude);
}
public sealed record PublicDriverDto(Guid Id, string DisplayName, string? PhotoUrl);
public sealed record VehicleDto(string Make, string Model, string? Color, int? Year = null);
public sealed record ProfileDto(Guid Id, string DisplayName, string? Username, string? PhotoUrl,
    DateTimeOffset CreatedAt, bool TelegramLinked, string? TelegramUserId = null, string? PreferredDistrict = null, bool AllowTelegramContact = false, bool NotificationsEnabled = false, string PreferredNavigation = "GoogleMaps");
public sealed record TripDto(Guid Id, LocationDto From, LocationDto To, DateTimeOffset DepartureAt,
    int Seats, decimal PricePerSeat, string? Notes, string Status, PublicDriverDto Driver, VehicleDto? Vehicle);
public sealed record PageDto<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount, DateTimeOffset? ObservedAt = null);
public sealed record CreateTripRequest(Guid FromLocationId, Guid ToLocationId, DateTimeOffset DepartureAt,
    int Seats, decimal PricePerSeat, string? Notes, Guid? VehicleId, GeoPointDto? FromPoint = null, GeoPointDto? ToPoint = null,
    Guid? RoutePlanId = null, bool AllowJoiningInProgress = false, bool WithoutRoadRoute = false);
public sealed record TripFilter(Guid? FromLocationId = null, Guid? ToLocationId = null,
    DateTimeOffset? DepartureFrom = null, DateTimeOffset? DepartureTo = null,
    int MinSeats = 1, bool FreeOnly = false, int Page = 1, int PageSize = 12, string Period = "active", District? OriginDistrict = null, string? Search = null, bool CityOnly = false, bool NearbyOnly = false, bool IncludeFull = false)
{
    public void Validate()
    {
        if (Page < 1 || Page > 10000 || PageSize is < 1 or > 50 || MinSeats is < 1 or > 8 ||
            (DepartureFrom.HasValue && DepartureTo.HasValue && DepartureFrom >= DepartureTo) ||
            Period is not ("active" or "past") || Search?.Length > 120 || (OriginDistrict.HasValue && !Enum.IsDefined(OriginDistrict.Value)))
            throw new RuleViolationException(new() { ["filters"] = ["Некоректні параметри пошуку або сторінки."] });
    }
}

public interface ITripRepository
{
    Task<IReadOnlyList<LocationDto>> Locations(CancellationToken ct);
    Task<bool> LocationExists(Guid id, CancellationToken ct);
    Task<bool> VehicleBelongsTo(Guid id, Guid userId, CancellationToken ct);
    Task<TripDto> Add(Trip trip, CancellationToken ct);
    Task<TripDto?> Find(Guid id, CancellationToken ct);
    Task<PageDto<TripDto>> List(TripFilter filter, Guid? driverId, DateTimeOffset now, CancellationToken ct);
}

public sealed class TripService(ITripRepository repository, TimeProvider clock, IRoutingProvider routing)
{
    public async Task<TripDto> Create(Guid driverId, CreateTripRequest input, CancellationToken ct)
    {
        if (routing.Capabilities.Configured && input.RoutePlanId == null && !input.WithoutRoadRoute)
            throw new OperationException(409, "Оберіть розрахований маршрут або явно підтвердьте публікацію лише напрямку.");
        var trip = Trip.Create(driverId, input.FromLocationId, input.ToLocationId, input.DepartureAt,
            input.Seats, input.PricePerSeat, input.Notes, input.VehicleId, clock.GetUtcNow(), input.FromPoint?.ToDomain(), input.ToPoint?.ToDomain());
        trip.SetRoute(input.RoutePlanId, input.AllowJoiningInProgress);
        if (!await repository.LocationExists(input.FromLocationId, ct) || !await repository.LocationExists(input.ToLocationId, ct))
            throw new RuleViolationException(new() { ["locations"] = ["Оберіть пункт із запропонованого списку."] });
        if (input.VehicleId is { } vehicle && !await repository.VehicleBelongsTo(vehicle, driverId, ct))
            throw new RuleViolationException(new() { ["vehicleId"] = ["Автомобіль не належить вашому обліковому запису."] });
        return await repository.Add(trip, ct);
    }
}

public sealed record VerifiedIdentity(string Provider, string ProviderUserId, string DisplayName, string? Username, string? PhotoUrl);
public interface IExternalIdentityValidator { VerifiedIdentity Validate(string initData); }
public interface IIdentityService
{
    Task<ProfileDto> SignIn(string initData, CancellationToken ct);
    Task<ProfileDto?> Profile(Guid userId, CancellationToken ct);
}
public sealed record SessionTicket(string Token, Guid UserId, DateTimeOffset ExpiresAt);
public interface ISessionService
{
    Task<SessionTicket> Create(Guid userId, CancellationToken ct);
    Task<Guid?> Authenticate(string token, CancellationToken ct);
    Task<SessionTicket?> Refresh(string token, CancellationToken ct);
    Task Revoke(string token, CancellationToken ct);
}
public sealed class IdentityRejectedException(string code = "telegram_data_invalid", string stage = "signature")
    : Exception(code == "telegram_data_expired" ? "Дані входу застаріли. Закрийте й знову відкрийте міні-застосунок через меню бота."
        : "Не вдалося підтвердити дані Telegram. Відкрийте застосунок знову.")
{
    public string Code { get; } = code;
    public string Stage { get; } = stage;
    public string DiagnosticCode => Stage.StartsWith("auth_date", StringComparison.Ordinal) ? "TELEGRAM_AUTH_EXPIRED" : Stage == "init_data" ? "TELEGRAM_INIT_DATA_MISSING" : "TELEGRAM_SIGNATURE_INVALID";
}
public sealed class TelegramConfigurationException() : Exception("Telegram authentication is temporarily unavailable.");
