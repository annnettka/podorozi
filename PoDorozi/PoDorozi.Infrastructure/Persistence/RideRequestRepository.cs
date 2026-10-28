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
        r.DepartureAt, r.Seats, r.PricePerSeat, r.Passenger.DeletionRequestedAt == null ? r.Comment : null, r.Status.ToString(),
        new(r.Passenger.Id, r.Passenger.DeletionRequestedAt != null ? "Профіль недоступний" : r.Passenger.DisplayName, r.Passenger.DeletionRequestedAt != null ? null : r.Passenger.PhotoUrl), r.CreatedAt);
    public async Task<RideRequestDto> Add(RideRequest request, CancellationToken ct)
    { await using var tx = await db.Database.BeginTransactionAsync(ct); await AccountGuard.Lock(db, [request.PassengerId], false, ct);
        db.RideRequests.Add(request); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return (await Find(request.Id, ct))!; }
    public Task<RideRequestDto?> Find(Guid id, CancellationToken ct) => db.RideRequests.AsNoTracking().Where(x => x.Id == id).Select(Project).SingleOrDefaultAsync(ct);
    public async Task<PageDto<RideRequestDto>> List(TripFilter f, Guid userId, bool mine, DateTimeOffset now, CancellationToken ct)
    {
        f.Validate(); var q = db.RideRequests.AsNoTracking();
        if (mine) q = q.Where(x => x.PassengerId == userId);
        else q = q.Where(x => x.PassengerId != userId && x.Passenger.DeletionRequestedAt == null && !x.Passenger.IsDeleted);
        q = mine && f.Period == "past" ? q.Where(x => x.DepartureAt <= now || x.Status != RideRequestStatus.Open)
            : q.Where(x => x.DepartureAt > now && x.Status == RideRequestStatus.Open);
        if (f.FromLocationId is { } from) q = q.Where(x => x.FromLocationId == from);
        if (f.ToLocationId is { } to) q = q.Where(x => x.ToLocationId == to);
        if (f.DepartureFrom is { } start) { var utc = start.ToUniversalTime(); q = q.Where(x => x.DepartureAt >= utc); }
        if (f.DepartureTo is { } end) { var utc = end.ToUniversalTime(); q = q.Where(x => x.DepartureAt < utc); }
        if (f.OriginDistrict is {} district) q = q.Where(x => x.FromLocation.District == district);
        if (f.CityOnly) q = q.Where(x => x.FromLocation.District != null);
        if (f.NearbyOnly) q = q.Where(x => x.FromLocation.District == null);
        if (!string.IsNullOrWhiteSpace(f.Search)) { var pattern = "%" + f.Search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            q = q.Where(x => EF.Functions.ILike(x.FromLocation.Name, pattern) || EF.Functions.ILike(x.ToLocation.Name, pattern) || EF.Functions.ILike(x.Comment ?? "", pattern) || EF.Functions.ILike(x.Passenger.DisplayName, pattern)); }
        if (f.FreeOnly) q = q.Where(x => x.PricePerSeat == 0);
        q = q.Where(x => x.Seats >= f.MinSeats);
        var count = await q.CountAsync(ct);
        var ordered = mine && f.Period == "past" ? q.OrderByDescending(x => x.DepartureAt).ThenBy(x => x.Id) : q.OrderBy(x => x.DepartureAt).ThenBy(x => x.Id);
        return new(await ordered.Skip((f.Page - 1) * f.PageSize).Take(f.PageSize).Select(Project).ToListAsync(ct), f.Page, f.PageSize, count);
    }
    public async Task<bool> Cancel(Guid id, Guid userId, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var drivers = await db.TripOffers.Where(o => o.RideRequestId == id && o.Status == OfferStatus.Pending).Select(o => o.Trip.DriverId).ToListAsync(ct);
        var interested = await db.Conversations.Where(c => c.RideRequestId == id && c.RequestOfferStatus != RequestOfferStatus.Draft).Select(c => c.DriverId!.Value).ToListAsync(ct);
        await AccountGuard.Lock(db, drivers.Concat(interested).Append(userId), true, ct);
        var request = await db.RideRequests.FromSqlInterpolated($"SELECT * FROM \"RideRequests\" WHERE \"Id\" = {id} AND \"PassengerId\" = {userId} FOR UPDATE").SingleOrDefaultAsync(ct);
        if (request is null) return false;
        if (request.Status == RideRequestStatus.Open) {
            await db.RideRequests.Where(x => x.Id == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, RideRequestStatus.Cancelled), ct);
            var offers = await db.TripOffers.Include(o => o.Trip).Where(o => o.RideRequestId == id && o.Status == OfferStatus.Pending).ToListAsync(ct);
            foreach (var offer in offers) { offer.Status = OfferStatus.Cancelled; offer.UpdatedAt = DateTimeOffset.UtcNow;
                MobilityRules.Notify(db, offer.Trip.DriverId, "Пасажир закрив запит на попутку.", $"offer_{offer.Id}", DateTimeOffset.UtcNow); }
            foreach (var thread in await db.Conversations.Where(c => c.RideRequestId == id && c.RequestOfferStatus != RequestOfferStatus.Draft && c.RequestOfferStatus != RequestOfferStatus.Rejected).ToListAsync(ct))
                MobilityRules.Notify(db, thread.DriverId!.Value, "Пасажир закрив запит на попутку.", $"conversation_{thread.Id}", DateTimeOffset.UtcNow);
            await db.SaveChangesAsync(ct);
        }
        await tx.CommitAsync(ct);
        return true;
    }
}
