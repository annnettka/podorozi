using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using PoDorozi.Application;
using PoDorozi.Domain;

namespace PoDorozi.Infrastructure.Persistence;

public sealed class TripRepository(AppDbContext db, TimeProvider clock) : ITripRepository
{
    private Expression<Func<Trip, TripDto>> Project => t => new(t.Id,
        new(t.FromLocation.Id, t.FromLocation.Name, t.FromLocation.Area, t.FromLatitude ?? t.FromLocation.Latitude, t.FromLongitude ?? t.FromLocation.Longitude, t.FromLatitude != null ? "user" : t.FromLocation.CoordinateSource),
        new(t.ToLocation.Id, t.ToLocation.Name, t.ToLocation.Area, t.ToLatitude ?? t.ToLocation.Latitude, t.ToLongitude ?? t.ToLocation.Longitude, t.ToLatitude != null ? "user" : t.ToLocation.CoordinateSource), t.DepartureAt, t.Seats - (db.Bookings.Where(b => b.TripId == t.Id && b.Status == BookingStatus.Confirmed && b.PickupState != "DroppedOff").Sum(b => (int?)b.Seats) ?? 0),
        t.PricePerSeat, t.Driver.DeletionRequestedAt == null ? t.Notes : null, t.Status.ToString(), new(t.Driver.Id, t.Driver.DeletionRequestedAt != null ? "Профіль недоступний" : t.Driver.DisplayName, t.Driver.DeletionRequestedAt != null ? null : t.Driver.PhotoUrl),
        t.Vehicle == null || t.Driver.DeletionRequestedAt != null ? null : new(t.Vehicle.Make, t.Vehicle.Model, t.Vehicle.Color, t.Vehicle.Year));

    public async Task<IReadOnlyList<LocationDto>> Locations(CancellationToken ct) =>
        await db.Locations.AsNoTracking().OrderBy(x => x.Area).ThenBy(x => x.Name)
            .Select(x => new LocationDto(x.Id, x.Name, x.Area, x.Latitude, x.Longitude, x.CoordinateSource, x.District == null ? null : x.District.ToString())).ToListAsync(ct);
    public Task<bool> LocationExists(Guid id, CancellationToken ct) => db.Locations.AnyAsync(x => x.Id == id, ct);
    public Task<bool> VehicleBelongsTo(Guid id, Guid userId, CancellationToken ct) =>
        db.Vehicles.AnyAsync(x => x.Id == id && x.OwnerId == userId && !x.Archived, ct);
    public async Task<TripDto> Add(Trip trip, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await AccountGuard.Lock(db, [trip.DriverId], false, ct);
        if (trip.RoutePlanId is {} route) await RouteStore.Attach(db, trip, route, clock.GetUtcNow(), ct);
        if (trip.VehicleId is {} vehicleId) {
            // Serialize publication with vehicle editing/archiving.
            var vehicle = await db.Vehicles.FromSqlInterpolated($"SELECT * FROM \"Vehicles\" WHERE \"Id\" = {vehicleId} FOR UPDATE").SingleOrDefaultAsync(ct);
            if (vehicle is null || vehicle.OwnerId != trip.DriverId || vehicle.Archived || vehicle.PassengerSeats < trip.Seats)
                throw new OperationException(400, "Оберіть власне активне авто з достатньою кількістю місць.");
            db.Trips.Add(trip); await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
            return (await Find(trip.Id, ct))!;
        }
        db.Trips.Add(trip);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return (await Find(trip.Id, ct))!;
    }
    public Task<TripDto?> Find(Guid id, CancellationToken ct) =>
        db.Trips.AsNoTracking().Where(x => x.Id == id).Select(Project).SingleOrDefaultAsync(ct);
    public async Task<PageDto<TripDto>> List(TripFilter f, Guid? driverId, DateTimeOffset now, CancellationToken ct)
    {
        f.Validate();
        var q = db.Trips.AsNoTracking();
        if (driverId is { } driver)
        {
            q = q.Where(x => x.DriverId == driver);
            q = f.Period == "past" ? q.Where(x => x.Status != TripStatus.InProgress && (x.DepartureAt <= now || x.Status != TripStatus.Published))
                : q.Where(x => (x.DepartureAt > now && x.Status == TripStatus.Published) || x.Status == TripStatus.InProgress);
        }
        else q = q.Where(x => ((x.Status == TripStatus.Published && x.DepartureAt > now) || x.Status == TripStatus.InProgress) && x.Driver.DeletionRequestedAt == null && !x.Driver.IsDeleted);
        if (f.FromLocationId is { } from) q = q.Where(x => x.FromLocationId == from);
        if (f.ToLocationId is { } to) q = q.Where(x => x.ToLocationId == to);
        if (f.DepartureFrom is { } start) { var utc = start.ToUniversalTime(); q = q.Where(x => x.DepartureAt >= utc); }
        if (f.DepartureTo is { } end) { var utc = end.ToUniversalTime(); q = q.Where(x => x.DepartureAt < utc); }
        if (f.OriginDistrict is {} district) q = q.Where(x => x.FromLocation.District == district);
        if (f.CityOnly) q = q.Where(x => x.FromLocation.District != null);
        if (f.NearbyOnly) q = q.Where(x => x.FromLocation.District == null);
        if (!string.IsNullOrWhiteSpace(f.Search)) { var pattern = "%" + f.Search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            q = q.Where(x => EF.Functions.ILike(x.FromLocation.Name, pattern) || EF.Functions.ILike(x.ToLocation.Name, pattern) || EF.Functions.ILike(x.Notes ?? "", pattern) || EF.Functions.ILike(x.Driver.DisplayName, pattern)); }
        if (!(driverId.HasValue && f.IncludeFull)) q = q.Where(x => x.Seats - (db.Bookings.Where(b => b.TripId == x.Id && b.Status == BookingStatus.Confirmed && b.PickupState != "DroppedOff").Sum(b => (int?)b.Seats) ?? 0) >= f.MinSeats);
        if (f.FreeOnly) q = q.Where(x => x.PricePerSeat == 0);
        var total = await q.CountAsync(ct);
        var ordered = driverId.HasValue && f.Period == "past" ? q.OrderByDescending(x => x.DepartureAt).ThenBy(x => x.Id)
            : q.OrderBy(x => x.DepartureAt).ThenBy(x => x.Id);
        var items = await ordered.Skip((f.Page - 1) * f.PageSize).Take(f.PageSize).Select(Project).ToListAsync(ct);
        return new(items, f.Page, f.PageSize, total);
    }
}
