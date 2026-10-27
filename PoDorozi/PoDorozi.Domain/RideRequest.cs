namespace PoDorozi.Domain;

public sealed record GeoPoint(double Latitude, double Longitude)
{
    public void Validate(string field)
    {
        if (!double.IsFinite(Latitude) || !double.IsFinite(Longitude) || Latitude is < 49.55 or > 50.15 || Longitude is < 23.55 or > 24.4)
            throw new RuleViolationException(new() { [field] = ["Оберіть точку у Львові або найближчих громадах."] });
    }
}

public enum RideRequestStatus { Open, Cancelled, Fulfilled }

public sealed class RideRequest
{
    private RideRequest() { }
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid PassengerId { get; private set; }
    public User Passenger { get; private set; } = null!;
    public Guid FromLocationId { get; private set; }
    public Location FromLocation { get; private set; } = null!;
    public Guid ToLocationId { get; private set; }
    public Location ToLocation { get; private set; } = null!;
    public double FromLatitude { get; private set; }
    public double FromLongitude { get; private set; }
    public double ToLatitude { get; private set; }
    public double ToLongitude { get; private set; }
    public DateTimeOffset DepartureAt { get; private set; }
    public int Seats { get; private set; }
    public decimal PricePerSeat { get; private set; }
    public string? Comment { get; private set; }
    public RideRequestStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public void Fulfill() => Status = RideRequestStatus.Fulfilled;

    public static RideRequest Create(Guid passenger, Guid from, Guid to, GeoPoint fromPoint, GeoPoint toPoint,
        DateTimeOffset departure, int seats, decimal price, string? comment, DateTimeOffset now)
    {
        var errors = new Dictionary<string, string[]>();
        if (passenger == Guid.Empty) errors["passengerId"] = ["Увійдіть, щоб опублікувати запит."];
        if (from == Guid.Empty || to == Guid.Empty || from == to) errors["toLocationId"] = ["Оберіть різні пункти маршруту."];
        if (departure <= now || departure > now.AddDays(90)) errors["departureAt"] = ["Оберіть майбутній час у межах 90 днів."];
        if (seats is < 1 or > 8) errors["seats"] = ["Вкажіть від 1 до 8 місць."];
        if (price is < 0 or > 5000 || decimal.Round(price, 2) != price) errors["pricePerSeat"] = ["Внесок: 0–5000 грн, не більше двох знаків після коми."];
        var trimmed = comment?.Trim();
        if (trimmed?.Length > 300) errors["comment"] = ["Коментар має містити не більше 300 символів."];
        if (fromPoint == toPoint) errors["toPoint"] = ["Точки відправлення та прибуття мають відрізнятися."];
        fromPoint.Validate("fromPoint"); toPoint.Validate("toPoint");
        if (errors.Count > 0) throw new RuleViolationException(errors);
        return new() { PassengerId = passenger, FromLocationId = from, ToLocationId = to,
            FromLatitude = fromPoint.Latitude, FromLongitude = fromPoint.Longitude,
            ToLatitude = toPoint.Latitude, ToLongitude = toPoint.Longitude,
            DepartureAt = departure.ToUniversalTime(), Seats = seats, PricePerSeat = price,
            Comment = string.IsNullOrWhiteSpace(trimmed) ? null : trimmed, Status = RideRequestStatus.Open, CreatedAt = now.ToUniversalTime() };
    }
}
