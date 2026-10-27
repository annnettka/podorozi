using PoDorozi.Domain;

namespace PoDorozi.Application;

public sealed record RideRequestDto(Guid Id, LocationDto From, LocationDto To, DateTimeOffset DepartureAt,
    int Seats, decimal PricePerSeat, string? Comment, string Status, PublicDriverDto Passenger, DateTimeOffset CreatedAt);
public sealed record CreateRideRequestRequest(Guid FromLocationId, Guid ToLocationId, DateTimeOffset DepartureAt,
    int Seats, decimal PricePerSeat, string? Comment, GeoPointDto? FromPoint = null, GeoPointDto? ToPoint = null);
public interface IRideRequestRepository
{
    Task<RideRequestDto> Add(RideRequest request, CancellationToken ct);
    Task<RideRequestDto?> Find(Guid id, CancellationToken ct);
    Task<PageDto<RideRequestDto>> List(TripFilter filter, Guid userId, bool mine, DateTimeOffset now, CancellationToken ct);
    Task<bool> Cancel(Guid id, Guid userId, CancellationToken ct);
}
public sealed class RideRequestService(ITripRepository locations, IRideRequestRepository repository, TimeProvider clock)
{
    public async Task<RideRequestDto> Create(Guid userId, CreateRideRequestRequest input, CancellationToken ct)
    {
        var all = await locations.Locations(ct);
        var from = all.SingleOrDefault(x => x.Id == input.FromLocationId);
        var to = all.SingleOrDefault(x => x.Id == input.ToLocationId);
        if (from is null || to is null) throw new RuleViolationException(new() { ["locations"] = ["Оберіть місця із запропонованого списку."] });
        GeoPoint Resolve(GeoPointDto? supplied, LocationDto location, string field) => supplied?.ToDomain()
            ?? (location.Latitude is { } lat && location.Longitude is { } lon ? new(lat, lon)
                : throw new RuleViolationException(new() { [field] = ["Уточніть точку на карті."] }));
        var request = RideRequest.Create(userId, from.Id, to.Id, Resolve(input.FromPoint, from, "fromPoint"),
            Resolve(input.ToPoint, to, "toPoint"), input.DepartureAt, input.Seats, input.PricePerSeat, input.Comment, clock.GetUtcNow());
        return await repository.Add(request, ct);
    }
}
