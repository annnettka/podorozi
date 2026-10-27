using Microsoft.EntityFrameworkCore;
using PoDorozi.Application;
using PoDorozi.Domain;
namespace PoDorozi.Infrastructure.Persistence;

public sealed class BookingService(AppDbContext db, ITripRepository trips, TimeProvider clock, RoadFeasibility roads) : IBookingService
{
    private DateTimeOffset Now => clock.GetUtcNow();
    private async Task LockAccounts(Guid trip, Guid user, Guid? passenger, bool allowPending, CancellationToken ct)
    {
        var driver = await db.Trips.Where(t => t.Id == trip).Select(t => (Guid?)t.DriverId).SingleOrDefaultAsync(ct) ?? throw new OperationException(404, "Поїздку не знайдено.");
        await AccountGuard.Lock(db, passenger is {} p ? [user, driver, p] : [user, driver], allowPending, ct);
    }
    // Every seat-changing operation takes the same trip lock, then (if needed) request lock.
    private async Task<Trip> LockTrip(Guid id, CancellationToken ct) =>
        await db.Trips.FromSqlInterpolated($"SELECT * FROM \"Trips\" WHERE \"Id\" = {id} FOR UPDATE").SingleOrDefaultAsync(ct)
        ?? throw new OperationException(404, "Поїздку не знайдено.");
    private void Active(Trip t) { if (t.Status != TripStatus.InProgress && (t.Status != TripStatus.Published || t.DepartureAt <= Now)) throw new OperationException(409, "Поїздка вже не активна."); }
    private async Task Capacity(Trip t, int seats, CancellationToken ct, Guid? excluding = null)
    {
        var used = await db.Bookings.Where(b => b.TripId == t.Id && b.Status == BookingStatus.Confirmed && b.PickupState != "DroppedOff" && b.Id != excluding).SumAsync(b => (int?)b.Seats, ct) ?? 0;
        if (seats > t.Seats - used) throw new OperationException(409, "У поїздці вже недостатньо вільних місць.");
    }
    private async Task<BookingDto> Dto(Booking b, CancellationToken ct)
    {
        var p = await db.Users.AsNoTracking().SingleAsync(u => u.Id == b.PassengerId, ct);
        return new(b.Id, (await trips.Find(b.TripId, ct))!, new(p.Id, p.DeletionRequestedAt != null ? "Профіль недоступний" : p.DisplayName, p.DeletionRequestedAt != null ? null : p.PhotoUrl), b.Seats, p.DeletionRequestedAt != null ? null : b.Message, b.Status.ToString(), b.CreatedAt,
            Pickup:b.PickupLatitude==null?null:new(b.PickupLatitude.Value,b.PickupLongitude!.Value),Dropoff:b.DropoffLatitude==null?null:new(b.DropoffLatitude.Value,b.DropoffLongitude!.Value),PickupState:b.PickupState);
    }
    public async Task<BookingDto> Request(Guid user, Guid trip, BookingInput input, CancellationToken ct)
    {
        var message = MobilityRules.Text(input.Message, 500);
        if (input.Seats is < 1 or > 8 || input.SubmissionKey == Guid.Empty) throw new OperationException(400, "Вкажіть 1–8 місць і ключ запиту.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockAccounts(trip, user, null, false, ct);
        var t = await LockTrip(trip, ct);
        if(t.Status==TripStatus.InProgress) throw new OperationException(409,"Для посадки під час руху скористайтеся «Хочу з вами» й оберіть безпечну точку попереду.");
        if (t.DriverId == user) throw new OperationException(400, "Не можна бронювати власну поїздку.");
        var b = await db.Bookings.SingleOrDefaultAsync(b => b.PassengerId == user && b.SubmissionKey == input.SubmissionKey, ct)
            ?? await db.Bookings.SingleOrDefaultAsync(b => b.TripId == trip && b.PassengerId == user, ct);
        if (b is not null)
        {
            if (b.TripId != trip || b.Seats != input.Seats || b.Message != message) throw new OperationException(409, "Запит уже існує з іншими параметрами.");
            return await Dto(b, ct);
        }
        Active(t); await MobilityRules.Unblocked(db, user, t.DriverId, ct); await Capacity(t, input.Seats, ct);
        if(await db.Bookings.CountAsync(b=>b.TripId==trip && b.Status==BookingStatus.Pending,ct)>=20) throw new OperationException(409,"У водія вже багато нерозглянутих запитів. Спробуйте іншу поїздку.");
        b = new Booking { TripId = trip, PassengerId = user, Seats = input.Seats, Message = message, SubmissionKey = input.SubmissionKey, Status = BookingStatus.Pending, CreatedAt = Now, UpdatedAt = Now };
        db.Bookings.Add(b); MobilityRules.Notify(db, t.DriverId, "Новий запит на місця у вашій поїздці.", $"booking_{b.Id}", Now);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return await Dto(b, ct);
    }
    public async Task<BookingDto> Find(Guid user, Guid id, CancellationToken ct)
    {
        var observedAt = Now;
        var b = await db.Bookings.AsNoTracking().SingleOrDefaultAsync(b => b.Id == id && (b.PassengerId == user || b.Trip.DriverId == user), ct)
            ?? throw new OperationException(404, "Бронювання не знайдено.");
        return (await Dto(b, ct)) with { ObservedAt = observedAt };
    }
    public async Task<BookingDto?> ForTrip(Guid user, Guid trip, CancellationToken ct)
    {
        var b = await db.Bookings.AsNoTracking().SingleOrDefaultAsync(b => b.TripId == trip && b.PassengerId == user, ct);
        return b is null ? null : await Dto(b, ct);
    }
    public async Task<PageDto<BookingDto>> List(Guid user, int page, CancellationToken ct, string? role = null)
    {
        MobilityRules.Page(page); var q = db.Bookings.AsNoTracking().Where(b => b.PassengerId == user || b.Trip.DriverId == user);
        if (role is not (null or "passenger" or "driver")) throw new OperationException(400, "Некоректний контекст бронювань.");
        if (role == "passenger") q = q.Where(b => b.PassengerId == user);
        if (role == "driver") q = q.Where(b => b.Trip.DriverId == user);
        var count = await q.CountAsync(ct); var rows = await q.OrderByDescending(b => b.CreatedAt).ThenBy(b => b.Id).Skip((page - 1) * 12).Take(12).ToListAsync(ct);
        var result = new List<BookingDto>(); foreach (var b in rows) result.Add(await Dto(b, ct)); return new(result, page, 12, count);
    }
    public async Task<BookingDto> Transition(Guid user, Guid id, string action, CancellationToken ct)
    {
        var reference = await db.Bookings.AsNoTracking().SingleOrDefaultAsync(b => b.Id == id && (b.PassengerId == user || b.Trip.DriverId == user), ct)
            ?? throw new OperationException(404, "Бронювання не знайдено.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockAccounts(reference.TripId, user, reference.PassengerId, action != "confirm", ct);
        var t = await LockTrip(reference.TripId, ct);
        var b = await db.Bookings.SingleAsync(b => b.Id == id, ct);
        var next = action switch { "confirm" when user == t.DriverId => BookingStatus.Confirmed, "reject" when user == t.DriverId => BookingStatus.Rejected,
            "cancel" => BookingStatus.Cancelled, _ => throw new OperationException(403, "Ця дія недоступна.") };
        if (b.Status == next) return await Dto(b, ct);
        Active(t);
        if (b.Status is BookingStatus.Rejected or BookingStatus.Cancelled || (next != BookingStatus.Cancelled && b.Status != BookingStatus.Pending))
            throw new OperationException(409, "Статус бронювання вже змінився.");
        if (next == BookingStatus.Confirmed) {
            await MobilityRules.Unblocked(db, user, b.PassengerId, ct); await Capacity(t, b.Seats, ct, b.Id);
            if(b.PickupLatitude!=null && b.DropoffLatitude!=null) { var f=await roads.Check(t,new(b.PickupLatitude.Value,b.PickupLongitude!.Value),new(b.DropoffLatitude.Value,b.DropoffLongitude!.Value),ct);b.DetourSeconds=f.DetourSeconds; }
            else if(t.Status==TripStatus.InProgress) throw new OperationException(409,"Для посадки під час руху потрібна перевірена точка попереду.");
        }
        b.Status = next; b.UpdatedAt = Now;
        if(next is BookingStatus.Cancelled or BookingStatus.Rejected) ClearPickup(b);
        var text = next switch { BookingStatus.Confirmed => "Водій підтвердив ваші місця.", BookingStatus.Rejected => "Водій відхилив запит на місця.", _ => "Бронювання скасовано." };
        MobilityRules.Notify(db, user == t.DriverId ? b.PassengerId : t.DriverId, text, $"booking_{b.Id}", Now);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return await Dto(b, ct);
    }
    public async Task CancelTrip(Guid user, Guid trip, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var participants = await db.Bookings.Where(b => b.TripId == trip && (b.Status == BookingStatus.Pending || b.Status == BookingStatus.Confirmed)).Select(b => b.PassengerId)
            .Union(db.TripOffers.Where(o => o.TripId == trip && (o.Status == OfferStatus.Pending || o.Status == OfferStatus.Accepted)).Select(o => o.RideRequest.PassengerId)).ToListAsync(ct);
        await AccountGuard.Lock(db, participants.Append(user), true, ct); var t = await LockTrip(trip, ct);
        if (t.DriverId != user) throw new OperationException(404, "Поїздку не знайдено.");
        if (t.Status == TripStatus.Cancelled) return; Active(t); t.Cancel(Now);
        await db.TripPositions.Where(p=>p.TripId==trip).ExecuteDeleteAsync(ct);
        var bookings = await db.Bookings.Where(b => b.TripId == trip && (b.Status == BookingStatus.Pending || b.Status == BookingStatus.Confirmed)).ToListAsync(ct);
        foreach (var b in bookings) { b.Status = BookingStatus.Cancelled; b.UpdatedAt = Now; ClearPickup(b); MobilityRules.Notify(db, b.PassengerId, "Водій скасував поїздку.", $"booking_{b.Id}", Now); }
        var offers = await db.TripOffers.Include(o => o.RideRequest).Where(o => o.TripId == trip && (o.Status == OfferStatus.Pending || o.Status == OfferStatus.Accepted)).ToListAsync(ct);
        foreach (var o in offers) { o.Status = OfferStatus.Cancelled; o.UpdatedAt = Now; MobilityRules.Notify(db, o.RideRequest.PassengerId, "Поїздку у пропозиції скасовано.", $"offer_{o.Id}", Now); }
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
    private async Task<OfferDto> Dto(TripOffer o, CancellationToken ct)
    {
        var r = await db.RideRequests.Include(x => x.Passenger).AsNoTracking().SingleAsync(x => x.Id == o.RideRequestId, ct);
        return new(o.Id, r.Id, (await trips.Find(o.TripId, ct))!, new(r.PassengerId, r.Passenger.DeletionRequestedAt != null ? "Профіль недоступний" : r.Passenger.DisplayName, r.Passenger.DeletionRequestedAt != null ? null : r.Passenger.PhotoUrl), r.Seats, r.Passenger.DeletionRequestedAt != null ? null : o.Message, o.Status.ToString(), o.BookingId);
    }
    public async Task<OfferDto> Offer(Guid user, Guid request, OfferInput input, CancellationToken ct)
    {
        var message = MobilityRules.Text(input.Message, 500);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var passenger = await db.RideRequests.Where(r => r.Id == request).Select(r => (Guid?)r.PassengerId).SingleOrDefaultAsync(ct) ?? throw new OperationException(404, "Запит не знайдено.");
        await LockAccounts(input.TripId, user, passenger, false, ct); var t = await LockTrip(input.TripId, ct);
        if (t.DriverId != user) throw new OperationException(404, "Власну поїздку не знайдено.");
        var r = await db.RideRequests.FromSqlInterpolated($"SELECT * FROM \"RideRequests\" WHERE \"Id\" = {request} FOR UPDATE").SingleOrDefaultAsync(ct)
            ?? throw new OperationException(404, "Запит не знайдено.");
        var existing = await db.TripOffers.SingleOrDefaultAsync(o => o.TripId == t.Id && o.RideRequestId == request, ct);
        if (existing is not null) return await Dto(existing, ct);
        Active(t);
        if(t.Status==TripStatus.InProgress) throw new OperationException(409,"Пропозиції на запити створюються до старту. Для поїздки в русі доступний перевірений підбір.");
        if (r.PassengerId == user || r.Status != RideRequestStatus.Open || r.DepartureAt <= Now) throw new OperationException(409, "Запит уже неактивний або належить вам.");
        if (r.FromLocationId != t.FromLocationId || r.ToLocationId != t.ToLocationId || Math.Abs((r.DepartureAt - t.DepartureAt).TotalHours) > 2)
            throw new OperationException(400, "Оберіть той самий напрямок і час у межах двох годин від запиту.");
        await MobilityRules.Unblocked(db, user, r.PassengerId, ct); await Capacity(t, r.Seats, ct);
        var o = new TripOffer { TripId = t.Id, RideRequestId = request, Message = message, CreatedAt = Now, UpdatedAt = Now };
        db.TripOffers.Add(o); MobilityRules.Notify(db, r.PassengerId, "Водій запропонував поїздку на ваш запит.", $"offer_{o.Id}", Now);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return await Dto(o, ct);
    }
    public async Task<OfferDto> Respond(Guid user, Guid id, bool accept, CancellationToken ct)
    {
        var reference = await db.TripOffers.AsNoTracking().SingleOrDefaultAsync(o => o.Id == id && o.RideRequest.PassengerId == user, ct)
            ?? throw new OperationException(404, "Пропозицію не знайдено.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockAccounts(reference.TripId, user, null, !accept, ct); var t = await LockTrip(reference.TripId, ct);
        var r = await db.RideRequests.FromSqlInterpolated($"SELECT * FROM \"RideRequests\" WHERE \"Id\" = {reference.RideRequestId} FOR UPDATE").SingleAsync(ct);
        var o = await db.TripOffers.SingleAsync(o => o.Id == id, ct); var next = accept ? OfferStatus.Accepted : OfferStatus.Rejected;
        if (o.Status == next) return await Dto(o, ct);
        if (o.Status != OfferStatus.Pending) throw new OperationException(409, "Пропозиція вже має інший статус.");
        if (accept)
        {
            Active(t); if(t.Status==TripStatus.InProgress) throw new OperationException(409,"Після старту потрібен новий перевірений запит на посадку."); if (r.Status != RideRequestStatus.Open || r.DepartureAt <= Now) throw new OperationException(409, "Запит уже неактивний.");
            await MobilityRules.Unblocked(db, user, t.DriverId, ct);
            var b = await db.Bookings.SingleOrDefaultAsync(b => b.TripId == t.Id && b.PassengerId == user, ct);
            if (b is not null && (b.Status is BookingStatus.Cancelled or BookingStatus.Rejected || b.Seats != r.Seats)) throw new OperationException(409, "У вас уже є інше бронювання цієї поїздки.");
            await Capacity(t, r.Seats, ct, b?.Id);
            if (b is null) { b = new Booking { TripId = t.Id, PassengerId = user, Seats = r.Seats, SubmissionKey = Guid.NewGuid(), CreatedAt = Now, Message = o.Message }; db.Bookings.Add(b); }
            b.Status = BookingStatus.Confirmed; b.UpdatedAt = Now; o.BookingId = b.Id; r.Fulfill();
            MobilityRules.Notify(db, user, "Місця за пропозицією водія підтверджено.", $"booking_{b.Id}", Now);
            // The request is fulfilled only now, after capacity was checked under the trip lock.
            var others = await db.TripOffers.Include(x => x.Trip).Where(x => x.RideRequestId == r.Id && x.Id != id && x.Status == OfferStatus.Pending).ToListAsync(ct);
            foreach (var other in others) { other.Status = OfferStatus.Cancelled; other.UpdatedAt = Now; MobilityRules.Notify(db, other.Trip.DriverId, "Пасажир уже обрав іншу пропозицію.", $"offer_{other.Id}", Now); }
        }
        o.Status = next; o.UpdatedAt = Now;
        MobilityRules.Notify(db, t.DriverId, accept ? "Пасажир прийняв вашу пропозицію." : "Пасажир відхилив вашу пропозицію.", $"offer_{o.Id}", Now);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return await Dto(o, ct);
    }
    public async Task<PageDto<OfferDto>> Offers(Guid user, int page, CancellationToken ct)
    {
        MobilityRules.Page(page); var q = db.TripOffers.AsNoTracking().Where(o => o.Trip.DriverId == user || o.RideRequest.PassengerId == user);
        var count = await q.CountAsync(ct); var result = new List<OfferDto>();
        foreach (var o in await q.OrderByDescending(o => o.CreatedAt).ThenBy(o => o.Id).Skip((page - 1) * 12).Take(12).ToListAsync(ct)) result.Add(await Dto(o, ct));
        return new(result, page, 12, count);
    }
    public async Task<OfferDto> FindOffer(Guid user, Guid id, CancellationToken ct)
    {
        var observedAt = Now;
        var offer = await db.TripOffers.AsNoTracking().SingleOrDefaultAsync(o => o.Id == id && (o.Trip.DriverId == user || o.RideRequest.PassengerId == user), ct)
            ?? throw new OperationException(404, "Пропозицію не знайдено.");
        return (await Dto(offer, ct)) with { ObservedAt = observedAt };
    }
    internal static void ClearPickup(Booking b)
    {
        b.PickupLatitude=null;b.PickupLongitude=null;b.DropoffLatitude=null;b.DropoffLongitude=null;
        b.PickupProgressMeters=null;b.DropoffProgressMeters=null;b.DetourSeconds=null;b.ApproachAlerts=false;
    }
}
