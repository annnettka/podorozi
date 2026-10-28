using Microsoft.EntityFrameworkCore;
using PoDorozi.Application;
using PoDorozi.Domain;
namespace PoDorozi.Infrastructure.Persistence;

public sealed class CommunicationService(AppDbContext db, TimeProvider clock) : ICommunicationService
{
    private IQueryable<Conversation> Visible(Guid user) => db.Conversations.Where(c =>
        (c.PassengerId == user && c.RequestOfferStatus != RequestOfferStatus.Draft) || c.DriverId == user || (c.Trip != null && c.Trip.DriverId == user));
    private IQueryable<Conversation> Loaded(Guid user) => Visible(user).Include(c => c.Passenger).Include(c => c.Driver)
        .Include(c => c.Trip).ThenInclude(t => t!.Driver).Include(c => c.Trip).ThenInclude(t => t!.FromLocation)
        .Include(c => c.Trip).ThenInclude(t => t!.ToLocation).Include(c => c.RideRequest).ThenInclude(r => r!.FromLocation)
        .Include(c => c.RideRequest).ThenInclude(r => r!.ToLocation);
    private async Task<Conversation> Allowed(Guid user, Guid id, CancellationToken ct) =>
        await Loaded(user).SingleOrDefaultAsync(c => c.Id == id, ct) ?? throw new OperationException(404, "Розмову не знайдено.");
    private static Guid Driver(Conversation c) => c.DriverId ?? c.Trip!.DriverId;
    private static PublicDriverDto Public(User u) => new(u.Id, u.DeletionRequestedAt != null ? "Профіль недоступний" : u.DisplayName, u.DeletionRequestedAt != null ? null : u.PhotoUrl);
    private static ConversationDto Dto(Conversation c, Guid user) => new(c.Id, c.TripId,
        Public(c.PassengerId == user ? c.Driver ?? c.Trip!.Driver : c.Passenger), c.CreatedAt, c.RideRequestId);
    private void Active(RideRequest r) {
        if (r.Status != RideRequestStatus.Open || r.DepartureAt <= clock.GetUtcNow()) throw new OperationException(409, "Запит уже неактивний. Нову пропозицію надіслати не можна.");
    }
    private Task<RideRequest> LockRequest(Guid id, CancellationToken ct) => db.RideRequests.FromSqlInterpolated($"SELECT * FROM \"RideRequests\" WHERE \"Id\" = {id} FOR UPDATE").SingleAsync(ct);
    public async Task<ConversationDetailsDto> Conversation(Guid user, Guid id, CancellationToken ct)
    {
        var observedAt = clock.GetUtcNow(); var c = await Allowed(user, id, ct); var driver = Driver(c);
        var blocked = await db.UserBlocks.AnyAsync(b => (b.UserId == c.PassengerId && b.TargetId == driver) || (b.UserId == driver && b.TargetId == c.PassengerId), ct);
        var other = c.Driver ?? c.Trip!.Driver;
        var canSend = !blocked && !c.Passenger.IsDeleted && !other.IsDeleted;
        if (c.RideRequest is {} r) {
            canSend &= r.Status == RideRequestStatus.Open && r.DepartureAt > observedAt && c.RequestOfferStatus != RequestOfferStatus.Rejected
                && c.Passenger.DeletionRequestedAt == null && other.DeletionRequestedAt == null;
            return new(c.Id, null, r.FromLocation.Name, r.ToLocation.Name, Dto(c, user).Other, "", null, canSend, [], observedAt,
                IsDriver: driver == user, RideRequestId: r.Id, RequestOfferStatus: c.RequestOfferStatus.ToString(), DepartureAt: r.DepartureAt,
                Seats: r.Seats, PricePerSeat: r.PricePerSeat, RequestStatus: r.Status.ToString());
        }
        var booking = await db.Bookings.Where(b => b.TripId == c.TripId && b.PassengerId == c.PassengerId).Select(b => new { b.Id, Status = b.Status.ToString() }).SingleOrDefaultAsync(ct);
        var targets = InboxService.ConversationTargets(db, user, id, observedAt);
        var updates = await db.Notifications.Where(n => n.UserId == user && targets.Contains(n.Target) && n.Target != $"conversation_{id}")
            .OrderByDescending(n => n.CreatedAt).ThenBy(n => n.Id).Take(3).Select(n => new NotificationDto(n.Id, n.Text, n.Target, n.CreatedAt, n.ReadAt)).ToListAsync(ct);
        return new(c.Id, c.TripId, c.Trip!.FromLocation.Name, c.Trip.ToLocation.Name, Dto(c, user).Other, c.Trip.Status.ToString(), booking?.Status, canSend, updates, observedAt, booking?.Id, driver == user);
    }
    public async Task<ConversationDto> Open(Guid user, ConversationInput input, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var driver = await db.Trips.Where(t => t.Id == input.TripId).Select(t => (Guid?)t.DriverId).SingleOrDefaultAsync(ct) ?? throw new OperationException(404, "Поїздку не знайдено.");
        await AccountGuard.Lock(db, [user, driver, input.PassengerId], true, ct);
        var t = await db.Trips.FromSqlInterpolated($"SELECT * FROM \"Trips\" WHERE \"Id\" = {input.TripId} FOR UPDATE").Include(t => t.Driver).SingleOrDefaultAsync(ct)
            ?? throw new OperationException(404, "Поїздку не знайдено.");
        if (input.PassengerId == t.DriverId || (user != input.PassengerId && user != t.DriverId)) throw new OperationException(403, "Оберіть учасника своєї поїздки.");
        if (!await db.Bookings.AnyAsync(b => b.TripId == t.Id && b.PassengerId == input.PassengerId, ct) &&
            !await db.TripOffers.AnyAsync(o => o.TripId == t.Id && o.RideRequest.PassengerId == input.PassengerId, ct))
            throw new OperationException(403, "Спочатку надішліть запит на місця або пропозицію поїздки.");
        await MobilityRules.Unblocked(db, input.PassengerId, t.DriverId, ct);
        var c = await db.Conversations.Include(c => c.Passenger).SingleOrDefaultAsync(c => c.TripId == t.Id && c.PassengerId == input.PassengerId, ct);
        if (c is null) { c = new Conversation { TripId = t.Id, Trip = t, PassengerId = input.PassengerId, Passenger = await db.Users.SingleAsync(u => u.Id == input.PassengerId, ct), CreatedAt = clock.GetUtcNow() }; db.Conversations.Add(c); await db.SaveChangesAsync(ct); }
        await tx.CommitAsync(ct); return Dto(c, user);
    }
    public async Task<ConversationDto> OpenRequest(Guid user, Guid request, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var passenger = await db.RideRequests.Where(r => r.Id == request).Select(r => (Guid?)r.PassengerId).SingleOrDefaultAsync(ct) ?? throw new OperationException(404, "Запит не знайдено.");
        if (passenger == user) throw new OperationException(403, "Не можна запропонувати підвезти самому собі.");
        await AccountGuard.Lock(db, [user, passenger], false, ct);
        var r = await LockRequest(request, ct); Active(r); await MobilityRules.Unblocked(db, user, passenger, ct);
        var c = await db.Conversations.SingleOrDefaultAsync(c => c.RideRequestId == request && c.DriverId == user, ct);
        if (c is null) {
            c = new Conversation { RideRequestId = request, DriverId = user, PassengerId = passenger, RequestOfferStatus = RequestOfferStatus.Draft, CreatedAt = clock.GetUtcNow() };
            db.Conversations.Add(c); await db.SaveChangesAsync(ct);
        }
        await tx.CommitAsync(ct); return Dto(await Allowed(user, c.Id, ct), user);
    }
    public async Task RespondToRequest(Guid user, Guid conversation, bool accept, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var reference = await Visible(user).AsNoTracking().Where(c => c.Id == conversation && c.PassengerId == user && c.RideRequestId != null)
            .Select(c => new { c.DriverId, c.RideRequestId }).SingleOrDefaultAsync(ct) ?? throw new OperationException(404, "Пропозицію не знайдено.");
        await AccountGuard.Lock(db, [user, reference.DriverId!.Value], false, ct);
        var r = await LockRequest(reference.RideRequestId!.Value, ct);
        var c = await db.Conversations.SingleAsync(c => c.Id == conversation, ct);
        var next = accept ? RequestOfferStatus.Accepted : RequestOfferStatus.Rejected;
        if (c.RequestOfferStatus == next) return;
        Active(r); await MobilityRules.Unblocked(db, user, reference.DriverId.Value, ct);
        if (c.RequestOfferStatus != RequestOfferStatus.Pending) throw new OperationException(409, "Пропозиція вже має інший статус.");
        c.RequestOfferStatus = next;
        MobilityRules.Notify(db, reference.DriverId.Value, accept ? "Пасажир готовий обговорити поїздку. Місця ще не заброньовано." : "Пасажир відхилив пропозицію підвезти.", $"conversation_{conversation}", clock.GetUtcNow());
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
    public async Task<PageDto<ConversationDto>> Conversations(Guid user, int page, CancellationToken ct)
    {
        MobilityRules.Page(page); var count = await Visible(user).CountAsync(ct);
        var rows = await Loaded(user).AsNoTracking().OrderByDescending(c => c.CreatedAt).ThenBy(c => c.Id).Skip((page - 1) * 12).Take(12).ToListAsync(ct);
        return new(rows.Select(c => Dto(c, user)).ToList(), page, 12, count);
    }
    public async Task<PageDto<MessageDto>> Messages(Guid user, Guid conversation, int page, CancellationToken ct)
    {
        var observedAt = clock.GetUtcNow(); MobilityRules.Page(page); await Allowed(user, conversation, ct);
        var q = db.Messages.AsNoTracking().Where(m => m.ConversationId == conversation); var count = await q.CountAsync(ct);
        return new(await q.OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Id).Skip((page - 1) * 30).Take(30).Select(m => new MessageDto(m.Id, m.SenderId, m.Text, m.CreatedAt)).ToListAsync(ct), page, 30, count, observedAt);
    }
    public async Task<MessageDto> Send(Guid user, Guid conversation, MessageInput input, CancellationToken ct)
    {
        var text = MobilityRules.Text(input.Text, 1000); if (text is null || input.SubmissionKey == Guid.Empty) throw new OperationException(400, "Введіть повідомлення (до 1000 символів).");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var reference = await Visible(user).AsNoTracking().Where(c => c.Id == conversation)
            .Select(c => new { c.PassengerId, DriverId = c.DriverId ?? c.Trip!.DriverId, c.RideRequestId }).SingleOrDefaultAsync(ct) ?? throw new OperationException(404, "Розмову не знайдено.");
        await AccountGuard.Lock(db, [user, reference.PassengerId, reference.DriverId], reference.RideRequestId == null, ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({user.ToString()}, 0))", ct);
        if (reference.RideRequestId is {} request) await LockRequest(request, ct);
        var c = await Allowed(user, conversation, ct); await MobilityRules.Unblocked(db, c.PassengerId, Driver(c), ct);
        var previous = await db.Messages.SingleOrDefaultAsync(m => m.SenderId == user && m.SubmissionKey == input.SubmissionKey, ct);
        if (previous is not null) {
            if (previous.ConversationId != conversation || previous.Text != text) throw new OperationException(409, "Ключ повідомлення вже використано.");
            return new(previous.Id, user, previous.Text, previous.CreatedAt);
        }
        var firstOffer = c.RequestOfferStatus == RequestOfferStatus.Draft;
        if (c.RideRequest is {} r) {
            Active(r);
            if (c.RequestOfferStatus == RequestOfferStatus.Rejected) throw new OperationException(409, "Пропозицію відхилено. Історія доступна для перегляду.");
            if (firstOffer) c.RequestOfferStatus = RequestOfferStatus.Pending;
        }
        var since = clock.GetUtcNow().AddMinutes(-1);
        if (await db.Messages.CountAsync(m => m.SenderId == user && m.CreatedAt >= since, ct) >= 10) throw new OperationException(429, "До 10 повідомлень за хвилину. Зачекайте трохи.");
        var message = new Message { ConversationId = conversation, SenderId = user, Text = text, SubmissionKey = input.SubmissionKey, CreatedAt = clock.GetUtcNow() };
        db.Messages.Add(message);
        MobilityRules.Notify(db, user == c.PassengerId ? Driver(c) : c.PassengerId, firstOffer ? "Вам пропонують підвезти. Перегляньте повідомлення водія." : "Нове повідомлення про вашу поїздку.", $"conversation_{conversation}", clock.GetUtcNow());
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return new(message.Id, user, message.Text, message.CreatedAt);
    }
    public async Task<PageDto<NotificationDto>> Notifications(Guid user, int page, CancellationToken ct)
    {
        MobilityRules.Page(page); var q = db.Notifications.AsNoTracking().Where(n => n.UserId == user); var count = await q.CountAsync(ct);
        return new(await q.OrderByDescending(n => n.CreatedAt).ThenBy(n => n.Id).Skip((page - 1) * 20).Take(20)
            .Select(n => new NotificationDto(n.Id, n.Text, n.Target, n.CreatedAt, n.ReadAt)).ToListAsync(ct), page, 20, count);
    }
    public async Task ReadNotification(Guid user, Guid id, CancellationToken ct) => await db.Notifications.Where(n => n.Id == id && n.UserId == user && n.ReadAt == null)
        .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, clock.GetUtcNow()), ct);
}
