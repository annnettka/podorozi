using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using PoDorozi.Application;
using PoDorozi.Domain;

namespace PoDorozi.Infrastructure.Persistence;

public sealed class TripRepository(AppDbContext db) : ITripRepository
{
    private static readonly Expression<Func<Trip, TripDto>> Project = t => new(t.Id,
        new(t.FromLocation.Id, t.FromLocation.Name, t.FromLocation.Area, t.FromLatitude ?? t.FromLocation.Latitude, t.FromLongitude ?? t.FromLocation.Longitude, t.FromLatitude != null ? "user" : t.FromLocation.CoordinateSource),
        new(t.ToLocation.Id, t.ToLocation.Name, t.ToLocation.Area, t.ToLatitude ?? t.ToLocation.Latitude, t.ToLongitude ?? t.ToLocation.Longitude, t.ToLatitude != null ? "user" : t.ToLocation.CoordinateSource), t.DepartureAt, t.Seats,
        t.PricePerSeat, t.Notes, t.Status.ToString(), new(t.Driver.Id, t.Driver.DisplayName, t.Driver.PhotoUrl),
        t.Vehicle == null ? null : new(t.Vehicle.Make, t.Vehicle.Model, t.Vehicle.Color));

    public async Task<IReadOnlyList<LocationDto>> Locations(CancellationToken ct) =>
        await db.Locations.AsNoTracking().OrderBy(x => x.Area).ThenBy(x => x.Name)
            .Select(x => new LocationDto(x.Id, x.Name, x.Area, x.Latitude, x.Longitude, x.CoordinateSource)).ToListAsync(ct);
    public Task<bool> LocationExists(Guid id, CancellationToken ct) => db.Locations.AnyAsync(x => x.Id == id, ct);
    public Task<bool> VehicleBelongsTo(Guid id, Guid userId, CancellationToken ct) =>
        db.Vehicles.AnyAsync(x => x.Id == id && x.OwnerId == userId, ct);
    public async Task<TripDto> Add(Trip trip, CancellationToken ct)
    {
        db.Trips.Add(trip);
        await db.SaveChangesAsync(ct);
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
            q = f.Period == "past" ? q.Where(x => x.DepartureAt <= now || x.Status != TripStatus.Published)
                : q.Where(x => x.DepartureAt > now && x.Status == TripStatus.Published);
        }
        else q = q.Where(x => x.Status == TripStatus.Published && x.DepartureAt > now);
        if (f.FromLocationId is { } from) q = q.Where(x => x.FromLocationId == from);
        if (f.ToLocationId is { } to) q = q.Where(x => x.ToLocationId == to);
        if (f.DepartureFrom is { } start) { var utc = start.ToUniversalTime(); q = q.Where(x => x.DepartureAt >= utc); }
        if (f.DepartureTo is { } end) { var utc = end.ToUniversalTime(); q = q.Where(x => x.DepartureAt < utc); }
        q = q.Where(x => x.Seats >= f.MinSeats);
        if (f.FreeOnly) q = q.Where(x => x.PricePerSeat == 0);
        var total = await q.CountAsync(ct);
        var ordered = driverId.HasValue && f.Period == "past" ? q.OrderByDescending(x => x.DepartureAt).ThenBy(x => x.Id)
            : q.OrderBy(x => x.DepartureAt).ThenBy(x => x.Id);
        var items = await ordered.Skip((f.Page - 1) * f.PageSize).Take(f.PageSize).Select(Project).ToListAsync(ct);
        return new(items, f.Page, f.PageSize, total);
    }
}
