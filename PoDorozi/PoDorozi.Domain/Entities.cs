namespace PoDorozi.Domain;

public sealed class User
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string DisplayName { get; set; } = "";
    public string? Username { get; set; }
    public string? PhotoUrl { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public District? PreferredDistrict { get; set; }
    public bool AllowTelegramContact { get; set; }
    public bool NotificationsEnabled { get; set; }
    public DateTimeOffset? DeletionRequestedAt { get; set; }
    // Structural history placeholders have no login or personal profile.
    public bool IsDeleted { get; set; }
    public string PreferredNavigation { get; set; } = "GoogleMaps";
}

public sealed class ExternalLogin
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public string Provider { get; set; } = "";
    public string ProviderUserId { get; set; } = "";
}

public sealed class Vehicle
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OwnerId { get; set; }
    public User Owner { get; set; } = null!;
    public string Make { get; set; } = "";
    public string Model { get; set; } = "";
    public string? Color { get; set; }
    public int? Year { get; set; }
    public string? LicensePlate { get; set; }
    public int PassengerSeats { get; set; } = 8;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public bool Archived { get; set; }
}

public sealed class Location
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string Area { get; set; } = "";
    public District? District { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string? CoordinateSource { get; set; }
}

public enum TripStatus { Published, Completed, Cancelled, InProgress }

public sealed class Trip
{
    private Trip() { }
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid DriverId { get; private set; }
    public User Driver { get; private set; } = null!;
    public Guid FromLocationId { get; private set; }
    public Location FromLocation { get; private set; } = null!;
    public Guid ToLocationId { get; private set; }
    public Location ToLocation { get; private set; } = null!;
    public Guid? VehicleId { get; private set; }
    public Vehicle? Vehicle { get; private set; }
    public DateTimeOffset DepartureAt { get; private set; }
    public int Seats { get; private set; }
    public decimal PricePerSeat { get; private set; }
    public string? Notes { get; private set; }
    public TripStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public Guid? RoutePlanId { get; private set; }
    public RoutePlan? RoutePlan { get; private set; }
    public bool AllowJoiningInProgress { get; private set; }
    public bool LocationSharingEnabled { get; private set; }
    public DateTimeOffset? StartedAt { get; private set; }
    public DateTimeOffset? EndedAt { get; private set; }
    public double? FromLatitude { get; private set; }
    public double? FromLongitude { get; private set; }
    public double? ToLatitude { get; private set; }
    public double? ToLongitude { get; private set; }
    public void Cancel(DateTimeOffset? now = null)
    {
        if (Status == TripStatus.Completed) throw new OperationException(409, "Завершену поїздку не можна скасувати.");
        Status = TripStatus.Cancelled; LocationSharingEnabled = false; EndedAt = now;
    }
    public void Start(DateTimeOffset now)
    {
        if (Status == TripStatus.InProgress) return;
        if (Status != TripStatus.Published || RoutePlanId == null || now < DepartureAt.AddMinutes(-30) || now > DepartureAt.AddHours(6))
            throw new OperationException(409, "Старт доступний із розрахованим маршрутом від 30 хв до виїзду до 6 год після нього.");
        Status = TripStatus.InProgress; StartedAt = now;
    }
    public void Finish(DateTimeOffset now)
    {
        if (Status == TripStatus.Completed) return;
        if (Status != TripStatus.InProgress) throw new OperationException(409, "Завершити можна лише розпочату поїздку.");
        Status = TripStatus.Completed; EndedAt = now; LocationSharingEnabled = false;
    }
    public void ShareLocation(bool enabled)
    {
        if (Status != TripStatus.InProgress) throw new OperationException(409, "Геолокація доступна лише під час поїздки.");
        LocationSharingEnabled = enabled;
    }
    public void SetRoute(Guid? route, bool allowJoining) { RoutePlanId = route; AllowJoiningInProgress = allowJoining && route != null; }

    public static Trip Create(Guid driverId, Guid from, Guid to, DateTimeOffset departure,
        int seats, decimal price, string? notes, Guid? vehicleId, DateTimeOffset now, GeoPoint? fromPoint = null, GeoPoint? toPoint = null)
    {
        var errors = new Dictionary<string, string[]>();
        if (driverId == Guid.Empty) errors["driverId"] = ["Потрібно увійти в обліковий запис."];
        if (from == Guid.Empty || to == Guid.Empty || from == to)
            errors["toLocationId"] = ["Оберіть різні пункти відправлення та прибуття."];
        if (departure <= now || departure > now.AddDays(90))
            errors["departureAt"] = ["Виїзд має бути в майбутньому, у межах 90 днів."];
        if (seats is < 1 or > 8) errors["seats"] = ["Оберіть від 1 до 8 пасажирських місць."];
        if (price is < 0 or > 5000 || decimal.Round(price, 2) != price)
            errors["pricePerSeat"] = ["Внесок має бути від 0 до 5000 грн, до двох знаків після коми."];
        if (notes?.Length > 1000) errors["notes"] = ["Примітка має містити не більше 1000 символів."];
        fromPoint?.Validate("fromPoint"); toPoint?.Validate("toPoint");
        if (errors.Count > 0) throw new RuleViolationException(errors);
        return new Trip { DriverId = driverId, FromLocationId = from, ToLocationId = to,
            DepartureAt = departure.ToUniversalTime(), Seats = seats, PricePerSeat = price,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(), VehicleId = vehicleId,
            Status = TripStatus.Published, CreatedAt = now.ToUniversalTime(), FromLatitude = fromPoint?.Latitude,
            FromLongitude = fromPoint?.Longitude, ToLatitude = toPoint?.Latitude, ToLongitude = toPoint?.Longitude };
    }
}

public sealed class RuleViolationException(Dictionary<string, string[]> errors)
    : Exception("Перевірте введені дані.")
{
    public Dictionary<string, string[]> Errors { get; } = errors;
}
