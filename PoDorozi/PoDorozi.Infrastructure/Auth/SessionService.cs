using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using PoDorozi.Application;
using PoDorozi.Infrastructure.Persistence;

namespace PoDorozi.Infrastructure.Auth;

public sealed class SessionService(AppDbContext db, TimeProvider clock) : ISessionService
{
    private static string NewToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    public async Task<SessionTicket> Create(Guid userId, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await AccountGuard.Lock(db, [userId], true, ct);
        var token = NewToken(); var now = clock.GetUtcNow();
        var session = new AppSession { UserId = userId, TokenHash = Hash(token), ExpiresAt = now.AddMinutes(30), AbsoluteExpiresAt = now.AddDays(7) };
        db.Sessions.Add(session); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return new(token, userId, session.ExpiresAt);
    }
    public Task<Guid?> Authenticate(string token, CancellationToken ct)
    {
        if (token.Length != 64) return Task.FromResult<Guid?>(null);
        var hash = Hash(token); var now = clock.GetUtcNow();
        return db.Sessions.AsNoTracking().Where(x => x.TokenHash == hash && x.RevokedAt == null && x.ExpiresAt > now && x.AbsoluteExpiresAt > now && db.Users.Any(u => u.Id == x.UserId && !u.IsDeleted))
            .Select(x => (Guid?)x.UserId).SingleOrDefaultAsync(ct);
    }
    public async Task<SessionTicket?> Refresh(string token, CancellationToken ct)
    {
        if (token.Length != 64) return null;
        var hash = Hash(token); var now = clock.GetUtcNow();
        var session = await db.Sessions.AsNoTracking().SingleOrDefaultAsync(x => x.TokenHash == hash && x.RevokedAt == null && x.ExpiresAt > now && x.AbsoluteExpiresAt > now, ct);
        if (session is null) return null;
        var next = NewToken(); var expires = now.AddMinutes(30) < session.AbsoluteExpiresAt ? now.AddMinutes(30) : session.AbsoluteExpiresAt;
        // Compare-and-swap makes a token single-use for rotation, including concurrent requests.
        var changed = await db.Sessions.Where(x => x.Id == session.Id && x.TokenHash == hash && x.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.TokenHash, Hash(next)).SetProperty(x => x.ExpiresAt, expires), ct);
        return changed == 1 ? new(next, session.UserId, expires) : null;
    }
    public async Task Revoke(string token, CancellationToken ct)
    {
        var hash = Hash(token);
        await db.Sessions.Where(x => x.TokenHash == hash && x.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, clock.GetUtcNow()), ct);
    }
}
