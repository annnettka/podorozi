using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using PoDorozi.Application;
using PoDorozi.Domain;

namespace PoDorozi.Infrastructure.Persistence;

public sealed class RideRequestRepository(AppDbContext db) : IRideRequestRepository
{
    private static readonly Expression<Func<RideRequest, RideRequestDto>> Project = r => new(r.Id,
        new(r.FromLocation.Id, r.FromLocation.Name, r.FromLocation.Area, r.FromLatitude, r.FromLongitude, "request"),
        new(r.ToLocation.Id, r.ToLocation.Name, r.ToLocation.Area, r.ToLatitude, r.ToLongitude, "request"),
        r.DepartureAt, r.Seats, r.PricePerSeat, r.Comment, r.Status.ToString(),
        new(r.Passenger.Id, r.Passenger.DisplayName, r.Passenger.PhotoUrl), r.CreatedAt);
    public async Task<RideRequestDto> Add(RideRequest request, CancellationToken ct)
    { db.RideRequests.Add(request); await db.SaveChangesAsync(ct); return (await Find(request.Id, ct))!; }
    public Task<RideRequestDto?> Find(Guid id, CancellationToken ct) => db.RideRequests.AsNoTracking().Where(x => x.Id == id).Select(Project).SingleOrDefaultAsync(ct);
    public async Task<PageDto<RideRequestDto>> List(TripFilter f, Guid userId, bool mine, DateTimeOffset now, CancellationToken ct)
    {
        f.Validate(); var q = db.RideRequests.AsNoTracking();
        if (mine) q = q.Where(x => x.PassengerId == userId);
        else q = q.Where(x => x.PassengerId != userId);
        q = mine && f.Period == "past" ? q.Where(x => x.DepartureAt <= now || x.Status == RideRequestStatus.Cancelled)
            : q.Where(x => x.DepartureAt > now && x.Status == RideRequestStatus.Open);
        if (f.FromLocationId is { } from) q = q.Where(x => x.FromLocationId == from);
        if (f.ToLocationId is { } to) q = q.Where(x => x.ToLocationId == to);
        if (f.DepartureFrom is { } start) { var utc = start.ToUniversalTime(); q = q.Where(x => x.DepartureAt >= utc); }
        if (f.DepartureTo is { } end) { var utc = end.ToUniversalTime(); q = q.Where(x => x.DepartureAt < utc); }
        if (f.FreeOnly) q = q.Where(x => x.PricePerSeat == 0);
        q = q.Where(x => x.Seats >= f.MinSeats);
        var count = await q.CountAsync(ct);
        var ordered = mine && f.Period == "past" ? q.OrderByDescending(x => x.DepartureAt).ThenBy(x => x.Id) : q.OrderBy(x => x.DepartureAt).ThenBy(x => x.Id);
        return new(await ordered.Skip((f.Page - 1) * f.PageSize).Take(f.PageSize).Select(Project).ToListAsync(ct), f.Page, f.PageSize, count);
    }
    public async Task<bool> Cancel(Guid id, Guid userId, CancellationToken ct)
    {
        if (!await db.RideRequests.AnyAsync(x => x.Id == id && x.PassengerId == userId, ct)) return false;
        await db.RideRequests.Where(x => x.Id == id && x.PassengerId == userId && x.Status == RideRequestStatus.Open)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, RideRequestStatus.Cancelled), ct);
        return true;
    }
}
