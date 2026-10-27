using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PoDorozi.Application;
using PoDorozi.Domain;
using Microsoft.Extensions.Configuration;
using System.Security.Cryptography;
using System.Text;
namespace PoDorozi.Infrastructure.Persistence;

public sealed partial class AccountRequests(AppDbContext db, TimeProvider clock, IConfiguration config) : IAccountRequests
{
    public const string PolicyVersion = "2026-10-27";
    // PostgreSQL timestamptz stores microseconds; first/repeated responses must agree.
    private DateTimeOffset Now { get { var ticks = clock.GetUtcNow().UtcTicks; return new(ticks - ticks % 10, TimeSpan.Zero); } }
    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    private static AccountDeletionDto Dto(AccountDeletionRequest r, DeletionImpactDto? impact = null) =>
        new(r.Id, r.CreatedAt, r.Status, r.ProcessAfter, r.DueAt, r.FinishedAt, impact, r.Attempts, r.LastError);
    public bool IsAdministrator(Guid user) => (config.GetSection("AccountDeletion:AdministratorUserIds").Get<Guid[]>() ?? []).Contains(user);
    private void Administrator(Guid user) { if (!IsAdministrator(user)) throw new OperationException(403, "Доступ адміністратора потрібен."); }
    public async Task<AccountDeletionDto?> Find(Guid user, CancellationToken ct)
    {
        var r = await db.AccountDeletionRequests.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == user, ct);
        return r is null ? null : Dto(r, await Impact(user, ct));
    }
    public async Task<DeletionImpactDto> Impact(Guid user, CancellationToken ct)
    {
        var now = Now; var since = now.AddHours(-24);
        var active = db.Trips.Where(t => t.Status == TripStatus.Published && (t.DriverId == user ||
            db.Bookings.Any(b => b.TripId == t.Id && b.PassengerId == user && b.Status == BookingStatus.Confirmed)));
        var departure = await active.Where(t => t.DepartureAt <= now && t.DepartureAt > since).MaxAsync(t => (DateTimeOffset?)t.DepartureAt, ct);
        var moving=await db.Trips.Where(t=>t.Status==TripStatus.InProgress && (t.DriverId==user || db.Bookings.Any(b=>b.TripId==t.Id && b.PassengerId==user && b.Status==BookingStatus.Confirmed && b.PickupState!="DroppedOff")))
            .MaxAsync(t=>(DateTimeOffset?)t.StartedAt,ct);
        var protectedUntil=departure?.AddHours(24);if(moving?.AddHours(12)>protectedUntil || (moving!=null && protectedUntil==null)) protectedUntil=moving.Value.AddHours(12);
        return new(await db.Trips.CountAsync(t => t.DriverId == user && t.Status == TripStatus.Published && t.DepartureAt > now, ct),
            await db.Bookings.CountAsync(b => b.PassengerId == user && b.Trip.Status == TripStatus.Published && b.Trip.DepartureAt > now && (b.Status == BookingStatus.Pending || b.Status == BookingStatus.Confirmed), ct),
            await db.RideRequests.CountAsync(r => r.PassengerId == user && r.Status == RideRequestStatus.Open && r.DepartureAt > now, ct), protectedUntil);
    }
    public async Task<AccountDeletionDto> Request(Guid user, AccountDeletionInput input, CancellationToken ct)
    {
        if (!input.Confirmed || input.PolicyVersion != PolicyVersion) throw new OperationException(400, "Підтвердьте умови видалення акаунта.");
        var reason = MobilityRules.Text(input.Reason, 500);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await AccountGuard.Lock(db, [user], true, ct);
        var r = await db.AccountDeletionRequests.SingleOrDefaultAsync(x => x.UserId == user, ct);
        if (r?.Status == "Pending") return Dto(r, await Impact(user, ct));
        if (r is null) { r = new() { UserId = user }; db.AccountDeletionRequests.Add(r); }
        r.CreatedAt = Now; r.ConfirmedAt = Now; r.ProcessAfter = Now.AddHours(24); r.DueAt = Now.AddDays(28);
        r.Status = "Pending"; r.Reason = reason; r.PolicyVersion = PolicyVersion; r.FinishedAt = null;
        r.Attempts = 0; r.LastError = null; r.LastAttemptAt = null;
        await db.Users.Where(u => u.Id == user).ExecuteUpdateAsync(s => s.SetProperty(u => u.DeletionRequestedAt, Now), ct);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Dto(r, await Impact(user, ct));
    }
    public async Task<AccountDeletionDto> Cancel(Guid user, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await AccountGuard.Lock(db, [user], true, ct);
        var r = await db.AccountDeletionRequests.SingleOrDefaultAsync(x => x.UserId == user, ct) ?? throw new OperationException(404, "Заявку не знайдено.");
        if (r.Status is not ("Pending" or "AwaitingConfirmation" or "Cancelled")) throw new OperationException(409, "Обробку вже завершено.");
        r.Status = "Cancelled"; r.FinishedAt = Now; r.Reason = null; r.LastError = null; r.ReceiptExpiresAt = Now.AddDays(30);
        await db.Users.Where(u => u.Id == user).ExecuteUpdateAsync(s => s.SetProperty(u => u.DeletionRequestedAt, (DateTimeOffset?)null), ct);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return Dto(r);
    }
    public async Task<DeletionReceipt?> IssueReceipt(Guid user, CancellationToken ct)
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)); var expires = Now.AddDays(60);
        var count = await db.AccountDeletionRequests.Where(x => x.UserId == user).ExecuteUpdateAsync(s => s
            .SetProperty(x => x.ReceiptHash, Hash(token)).SetProperty(x => x.ReceiptExpiresAt, expires), ct);
        return count == 0 ? null : new(token, expires);
    }
    public async Task<AccountDeletionDto?> ReceiptStatus(string token, CancellationToken ct)
    {
        if (token.Length != 64) return null;
        var hash = Hash(token);
        var r = await db.AccountDeletionRequests.AsNoTracking().SingleOrDefaultAsync(x => x.ReceiptHash == hash && x.ReceiptExpiresAt > Now, ct);
        // Receipt is read-only, contains no subject, reason, counts or internal failures.
        return r is null ? null : Dto(r) with { Attempts = 0, LastError = null };
    }
    public async Task<IReadOnlyList<AccountDeletionDto>> Queue(Guid administrator, CancellationToken ct)
    {
        Administrator(administrator);
        var rows = await db.AccountDeletionRequests.AsNoTracking().OrderBy(r => r.Status == "Pending" ? 0 : r.Status == "AwaitingConfirmation" ? 1 : 2).ThenBy(r => r.DueAt).ThenBy(r => r.Id).Take(100).ToListAsync(ct);
        return rows.Select(r => Dto(r)).ToList();
    }
    public Task<AccountDeletionDto> Process(Guid administrator, Guid request, CancellationToken ct)
    { Administrator(administrator); return ProcessEligible(request, ct); }
    internal async Task<AccountDeletionDto> ProcessEligible(Guid id, CancellationToken ct)
    {
        // Retried as a whole. Completed is committed with the erasure, never before it.
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var reference = await db.AccountDeletionRequests.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id, ct) ?? throw new OperationException(404, "Заявку не знайдено.");
        if (reference.Status == "Completed") return Dto(reference);
        if (reference.UserId is not {} user) throw new OperationException(409, "Заявка недоступна для обробки.");
        await AccountGuard.Lock(db, [user], true, ct);
        var r = await db.AccountDeletionRequests.SingleAsync(r => r.Id == id, ct);
        if (r.Status != "Pending" || r.ConfirmedAt == null || r.ProcessAfter == null || r.DueAt == null || r.PolicyVersion != PolicyVersion) throw new OperationException(409, "Немає підтвердженої заявки на видалення.");
        var impact = await Impact(user, ct);
        if (r.ProcessAfter > Now || impact.ProtectedUntil > Now) throw new OperationException(409, "Ще триває строк скасування або захищене вікно розпочатої поїздки.");
        await Erase(user, ct);
        r.UserId = null; r.Status = "Completed"; r.FinishedAt = Now; r.Reason = null;
        r.LastError = null; r.LastAttemptAt = Now; r.Attempts++; r.ReceiptExpiresAt = Now.AddDays(30);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Dto(r);
    }
}
public sealed class AccountDeletionConfiguration : IEntityTypeConfiguration<AccountDeletionRequest>
{
    public void Configure(EntityTypeBuilder<AccountDeletionRequest> b)
    {
        b.HasKey(x => x.Id); b.Property(x => x.Reason).HasMaxLength(500);
        b.Property(x => x.Status).HasMaxLength(24).HasDefaultValue("AwaitingConfirmation");
        b.Property(x => x.PolicyVersion).HasMaxLength(24); b.Property(x => x.LastError).HasMaxLength(64);
        b.Property(x => x.ReceiptHash).HasMaxLength(64); b.HasIndex(x => x.ReceiptHash).IsUnique();
        b.HasIndex(x => new { x.Status, x.ProcessAfter });
        b.HasIndex(x => x.UserId).IsUnique();
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}
