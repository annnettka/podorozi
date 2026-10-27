using Microsoft.Extensions.Diagnostics.HealthChecks;
using PoDorozi.Application;
using PoDorozi.Domain;
namespace PoDorozi.Infrastructure.Routing;

public sealed class RoutingHealthCheck(IRoutingProvider provider) : IHealthCheck
{
    private static DateTimeOffset checkedAt; private static HealthCheckResult cached; private static readonly SemaphoreSlim gate=new(1,1);
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context,CancellationToken ct=default)
    {
        if(!provider.Capabilities.Configured) return HealthCheckResult.Unhealthy("Routing is not configured; district discovery remains available.");
        await gate.WaitAsync(ct);
        try {
            if(checkedAt>DateTimeOffset.UtcNow.AddSeconds(-30)) return cached;
            try { await provider.Calculate([new GeoPoint(49.84193,24.03237),new GeoPoint(49.8382,24.0233)],false,ct);cached=HealthCheckResult.Healthy("Regional road routing responds."); }
            catch { cached=HealthCheckResult.Unhealthy("Routing is unavailable; no synthetic road estimates."); }
            checkedAt=DateTimeOffset.UtcNow;return cached;
        } finally {gate.Release();}
    }
}
