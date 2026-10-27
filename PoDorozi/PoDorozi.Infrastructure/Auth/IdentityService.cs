using Microsoft.EntityFrameworkCore;
using Npgsql;
using PoDorozi.Application;
using PoDorozi.Domain;
using PoDorozi.Infrastructure.Persistence;

namespace PoDorozi.Infrastructure.Auth;

public sealed class IdentityService(AppDbContext db, IExternalIdentityValidator validator, TimeProvider clock) : IIdentityService
{
    public async Task<ProfileDto> SignIn(string initData, CancellationToken ct)
    {
        var identity = validator.Validate(initData);
        // A concurrent first login may win the unique provider identity constraint; reload its user.
        for (var attempt = 0; ; attempt++)
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var login = await db.ExternalLogins.Include(x => x.User).SingleOrDefaultAsync(x =>
                x.Provider == identity.Provider && x.ProviderUserId == identity.ProviderUserId, ct);
            var now = clock.GetUtcNow();
            var user = login?.User ?? new User { CreatedAt = now };
            if (login is not null) await AccountGuard.Lock(db, [user.Id], true, ct);
            user.DisplayName = identity.DisplayName; user.Username = identity.Username;
            user.PhotoUrl = identity.PhotoUrl; user.UpdatedAt = now;
            if (login is null) db.ExternalLogins.Add(new ExternalLogin { User = user, Provider = identity.Provider, ProviderUserId = identity.ProviderUserId });
            try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return (await Profile(user.Id, ct))!; }
            catch (DbUpdateException e) when (attempt == 0 && e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            { db.ChangeTracker.Clear(); }
        }
    }
    public Task<ProfileDto?> Profile(Guid userId, CancellationToken ct) => db.Users.AsNoTracking().Where(x => x.Id == userId && !x.IsDeleted)
        .Select(x => new ProfileDto(x.Id, x.DisplayName, x.Username, x.PhotoUrl, x.CreatedAt,
            db.ExternalLogins.Any(l => l.UserId == x.Id && l.Provider == "telegram"),
            db.ExternalLogins.Where(l => l.UserId == x.Id && l.Provider == "telegram").Select(l => l.ProviderUserId).FirstOrDefault(), x.PreferredDistrict == null ? null : x.PreferredDistrict.ToString(), x.AllowTelegramContact, x.NotificationsEnabled, x.PreferredNavigation)).SingleOrDefaultAsync(ct);
}
