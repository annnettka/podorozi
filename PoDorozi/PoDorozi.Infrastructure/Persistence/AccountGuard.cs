using Microsoft.EntityFrameworkCore;
using PoDorozi.Domain;
namespace PoDorozi.Infrastructure.Persistence;

internal static class AccountGuard
{
    // Writers lock accounts in the same order BEFORE trip/request/vehicle row locks.
    // The eraser takes the same lock; concurrent writes cannot resurrect erased data.
    public static async Task Lock(AppDbContext db, IEnumerable<Guid> accounts, bool allowPending, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null) throw new InvalidOperationException("An account lock requires a transaction.");
        foreach (var id in accounts.Distinct().Order())
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({id.ToString()}, 731))", ct);
            var state = await db.Users.AsNoTracking().Where(u => u.Id == id).Select(u => new { u.IsDeleted, u.DeletionRequestedAt }).SingleOrDefaultAsync(ct);
            if (state is null || state.IsDeleted) throw new OperationException(410, "Обліковий запис видалено.");
            if (!allowPending && state.DeletionRequestedAt != null) throw new OperationException(409, "Спочатку скасуйте заявку на видалення у налаштуваннях профілю.");
        }
    }
}
