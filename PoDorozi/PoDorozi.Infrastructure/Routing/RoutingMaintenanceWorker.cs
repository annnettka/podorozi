using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PoDorozi.Infrastructure.Persistence;
namespace PoDorozi.Infrastructure.Routing;

public sealed class RoutingMaintenanceWorker(IServiceScopeFactory scopes,IConfiguration config,TimeProvider clock,ILogger<RoutingMaintenanceWorker> log):BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if(!config.GetValue("Routing:MaintenanceEnabled",true)) return;
        while(!ct.IsCancellationRequested) {
            try { await Sweep(ct); } catch(OperationCanceledException) when(ct.IsCancellationRequested) { return; } catch {log.LogWarning("Routing retention sweep unavailable. No GPS or route payload logged.");}
            await Task.Delay(TimeSpan.FromMinutes(1),ct);
        }
    }
    public async Task Sweep(CancellationToken ct)
    {
        using var scope=scopes.CreateScope();var db=scope.ServiceProvider.GetRequiredService<AppDbContext>();var now=clock.GetUtcNow();
        var abandoned=await db.Trips.AsNoTracking().Where(t=>t.Status==PoDorozi.Domain.TripStatus.InProgress && t.StartedAt<now.AddHours(-12))
            .OrderBy(t=>t.StartedAt).Take(25).Select(t=>new{t.Id,t.DriverId}).ToListAsync(ct);
        foreach(var t in abandoned) {
            using var action=scopes.CreateScope();
            try { await action.ServiceProvider.GetRequiredService<PoDorozi.Application.IBookingService>().CancelTrip(t.DriverId,t.Id,ct); }
            catch(PoDorozi.Domain.OperationException e) when(e.Status is 404 or 409 or 410) { /* changed/deleted concurrently */ }
        }
        await db.TripPositions.Where(p=>p.ReceivedAt<now.AddSeconds(-90)).ExecuteDeleteAsync(ct);
        await using var tx=await db.Database.BeginTransactionAsync(ct);
        var expired=await db.Trips.Where(t=>t.RoutePlanId!=null && (t.Status==PoDorozi.Domain.TripStatus.Completed || t.Status==PoDorozi.Domain.TripStatus.Cancelled) && t.EndedAt<now.AddDays(-30)).Select(t=>t.RoutePlanId!.Value).ToArrayAsync(ct);
        await db.Trips.Where(t=>expired.Contains(t.RoutePlanId!.Value)).ExecuteUpdateAsync(s=>s.SetProperty(t=>t.RoutePlanId,(Guid?)null),ct);
        await db.RoutePlans.Where(p=>expired.Contains(p.Id)).ExecuteDeleteAsync(ct);
        await db.RoutePlans.Where(p=>p.ExpiresAt<now && !db.Trips.Any(t=>t.RoutePlanId==p.Id)).ExecuteDeleteAsync(ct);
        await tx.CommitAsync(ct);
    }
}
