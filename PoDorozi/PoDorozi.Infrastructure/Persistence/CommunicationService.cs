using Microsoft.EntityFrameworkCore;
using PoDorozi.Application;
using PoDorozi.Domain;
namespace PoDorozi.Infrastructure.Persistence;

public sealed class CommunicationService(AppDbContext db, TimeProvider clock) : ICommunicationService
{
    public async Task<ConversationDetailsDto> Conversation(Guid user, Guid id, CancellationToken ct)
    {
        var observedAt = clock.GetUtcNow();
        var c = await db.Conversations.AsNoTracking().Where(c => c.Id == id && (c.PassengerId == user || c.Trip.DriverId == user))
            .Select(c => new { c.Id, c.TripId, c.PassengerId, c.Trip.DriverId, From = c.Trip.FromLocation.Name, To = c.Trip.ToLocation.Name,
                Status = c.Trip.Status.ToString(), Deleted = c.Passenger.IsDeleted || c.Trip.Driver.IsDeleted,
                Other = c.PassengerId == user ? new PublicDriverDto(c.Trip.DriverId, c.Trip.Driver.DeletionRequestedAt != null ? "Профіль недоступний" : c.Trip.Driver.DisplayName, c.Trip.Driver.DeletionRequestedAt != null ? null : c.Trip.Driver.PhotoUrl) : new PublicDriverDto(c.PassengerId, c.Passenger.DeletionRequestedAt != null ? "Профіль недоступний" : c.Passenger.DisplayName, c.Passenger.DeletionRequestedAt != null ? null : c.Passenger.PhotoUrl) }).SingleOrDefaultAsync(ct)
            ?? throw new OperationException(404, "Розмову не знайдено.");
        var blocked = await db.UserBlocks.AnyAsync(b => (b.UserId == c.PassengerId && b.TargetId == c.DriverId) || (b.UserId == c.DriverId && b.TargetId == c.PassengerId), ct);
        var booking = await db.Bookings.Where(b => b.TripId == c.TripId && b.PassengerId == c.PassengerId).Select(b => new { b.Id, Status = b.Status.ToString() }).SingleOrDefaultAsync(ct);
        var targets = InboxService.ConversationTargets(db, user, id, observedAt);
        var updates = await db.Notifications.Where(n => n.UserId == user && targets.Contains(n.Target) && n.Target != $"conversation_{id}")
            .OrderByDescending(n => n.CreatedAt).ThenBy(n => n.Id).Take(3).Select(n => new NotificationDto(n.Id, n.Text, n.Target, n.CreatedAt, n.ReadAt)).ToListAsync(ct);
        return new(c.Id, c.TripId, c.From, c.To, c.Other, c.Status, booking?.Status, !blocked && !c.Deleted, updates, observedAt, booking?.Id, c.DriverId == user);
    }
    private async Task<Conversation> Allowed(Guid user, Guid id, CancellationToken ct) =>
        await db.Conversations.Include(c => c.Trip).Include(c => c.Passenger).SingleOrDefaultAsync(c => c.Id == id && (c.PassengerId == user || c.Trip.DriverId == user), ct)
        ?? throw new OperationException(404, "Розмову не знайдено.");
    private static ConversationDto Dto(Conversation c, Guid user) => new(c.Id, c.TripId,
        user == c.PassengerId ? new(c.Trip.DriverId, c.Trip.Driver.DeletionRequestedAt != null ? "Профіль недоступний" : c.Trip.Driver.DisplayName, c.Trip.Driver.DeletionRequestedAt != null ? null : c.Trip.Driver.PhotoUrl) : new(c.PassengerId, c.Passenger.DeletionRequestedAt != null ? "Профіль недоступний" : c.Passenger.DisplayName, c.Passenger.DeletionRequestedAt != null ? null : c.Passenger.PhotoUrl), c.CreatedAt);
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
    public async Task<PageDto<ConversationDto>> Conversations(Guid user, int page, CancellationToken ct)
    {
        MobilityRules.Page(page); var q = db.Conversations.AsNoTracking().Where(c => c.PassengerId == user || c.Trip.DriverId == user);
        var count = await q.CountAsync(ct); var rows = await q.Include(c => c.Trip).ThenInclude(t => t.Driver).Include(c => c.Passenger)
            .OrderByDescending(c => c.CreatedAt).ThenBy(c => c.Id).Skip((page - 1) * 12).Take(12).ToListAsync(ct);
        return new(rows.Select(c => Dto(c, user)).ToList(), page, 12, count);
    }
    public async Task<PageDto<MessageDto>> Messages(Guid user, Guid conversation, int page, CancellationToken ct)
    {
        var observedAt = clock.GetUtcNow();
        MobilityRules.Page(page); await Allowed(user, conversation, ct); var q = db.Messages.AsNoTracking().Where(m => m.ConversationId == conversation);
        var count = await q.CountAsync(ct);
        return new(await q.OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Id).Skip((page - 1) * 30).Take(30).Select(m => new MessageDto(m.Id, m.SenderId, m.Text, m.CreatedAt)).ToListAsync(ct), page, 30, count, observedAt);
    }
    public async Task<MessageDto> Send(Guid user, Guid conversation, MessageInput input, CancellationToken ct)
    {
        var text = MobilityRules.Text(input.Text, 1000); if (text is null || input.SubmissionKey == Guid.Empty) throw new OperationException(400, "Введіть повідомлення (до 1000 символів).");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var reference = await db.Conversations.AsNoTracking().Where(c => c.Id == conversation && (c.PassengerId == user || c.Trip.DriverId == user))
            .Select(c => new { c.PassengerId, c.Trip.DriverId }).SingleOrDefaultAsync(ct) ?? throw new OperationException(404, "Розмову не знайдено.");
        await AccountGuard.Lock(db, [user, reference.PassengerId, reference.DriverId], true, ct);
        // Per-sender lock makes the persisted spam limit and idempotency check atomic across instances.
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({user.ToString()}, 0))", ct);
        var c = await Allowed(user, conversation, ct); await MobilityRules.Unblocked(db, c.PassengerId, c.Trip.DriverId, ct);
        var previous = await db.Messages.SingleOrDefaultAsync(m => m.SenderId == user && m.SubmissionKey == input.SubmissionKey, ct);
        if (previous is not null) {
            if (previous.ConversationId != conversation || previous.Text != text) throw new OperationException(409, "Ключ повідомлення вже використано.");
            return new(previous.Id, user, previous.Text, previous.CreatedAt);
        }
        var since = clock.GetUtcNow().AddMinutes(-1);
        if (await db.Messages.CountAsync(m => m.SenderId == user && m.CreatedAt >= since, ct) >= 10) throw new OperationException(429, "До 10 повідомлень за хвилину. Зачекайте трохи.");
        var message = new Message { ConversationId = conversation, SenderId = user, Text = text, SubmissionKey = input.SubmissionKey, CreatedAt = clock.GetUtcNow() };
        db.Messages.Add(message);
        MobilityRules.Notify(db, user == c.PassengerId ? c.Trip.DriverId : c.PassengerId, "Нове повідомлення про вашу поїздку.", $"conversation_{conversation}", clock.GetUtcNow());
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
