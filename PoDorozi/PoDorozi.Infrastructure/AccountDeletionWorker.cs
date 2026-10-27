using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PoDorozi.Domain;
using PoDorozi.Infrastructure.Persistence;
namespace PoDorozi.Infrastructure;

public sealed class AccountDeletionWorker(IServiceScopeFactory scopes, IConfiguration config, TimeProvider clock, ILogger<AccountDeletionWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!config.GetValue("AccountDeletion:WorkerEnabled", true)) return;
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await Sweep(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch { log.LogError("Account deletion sweep failed; retrying in one minute. No personal data logged."); }
            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
        }
    }
    public async Task Sweep(CancellationToken ct)
    {
        using var scope = scopes.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<AppDbContext>(); var now = clock.GetUtcNow();
        var ids = await db.AccountDeletionRequests.AsNoTracking().Where(r => r.Status == "Pending" && r.ConfirmedAt != null && r.ProcessAfter <= now && (r.LastAttemptAt == null || r.LastAttemptAt < now.AddMinutes(-5)))
            .OrderBy(r => r.DueAt).Take(25).Select(r => r.Id).ToListAsync(ct);
        foreach (var id in ids)
        {
            using var attempt = scopes.CreateScope(); var service = (AccountRequests)attempt.ServiceProvider.GetRequiredService<PoDorozi.Application.IAccountRequests>();
            try { await service.ProcessEligible(id, ct); }
            catch (OperationException e) when (e.Status is 409 or 410)
            {
                // Rotate protected rows out of this batch so they cannot starve
                // other eligible accounts. This is a deferral, not an erasure failure.
                await db.AccountDeletionRequests.Where(r => r.Id == id && r.Status == "Pending")
                    .ExecuteUpdateAsync(s => s.SetProperty(r => r.LastAttemptAt, now), ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch
            {
                // Fresh context after rollback. No exception/SQL/PII stored in queue.
                using var failed = scopes.CreateScope(); var store = failed.ServiceProvider.GetRequiredService<AppDbContext>();
                await store.AccountDeletionRequests.Where(r => r.Id == id && r.Status == "Pending").ExecuteUpdateAsync(s => s.SetProperty(r => r.Attempts, r => r.Attempts + 1)
                    .SetProperty(r => r.LastAttemptAt, now).SetProperty(r => r.LastError, "processing_failed"), ct);
                log.LogError("Account deletion {RequestId} failed; transaction rolled back. Administrator action required if retries persist.", id);
            }
        }
        var overdue = await db.AccountDeletionRequests.CountAsync(r => r.Status == "Pending" && r.DueAt < now, ct);
        if (overdue > 0) log.LogError("{Count} account deletion requests are overdue. Administrator action required.", overdue);
        await db.AccountDeletionRequests.Where(r => ((r.Status == "Completed" || r.Status == "Cancelled") && r.FinishedAt < now.AddDays(-30)) ||
            (r.Status == "AwaitingConfirmation" && r.CreatedAt < now.AddDays(-90))).ExecuteDeleteAsync(ct);
    }
}
