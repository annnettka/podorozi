using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PoDorozi.Application;
using PoDorozi.Domain;
namespace PoDorozi.Infrastructure.Persistence;

internal static class RouteStore
{
    public static RoutePlanDto Dto(RoutePlan p) => new(p.Id, p.Provider, JsonDocument.Parse(p.GeometryJson).RootElement.Clone(), p.DistanceMeters, p.DurationSeconds,
        p.Waypoints.OrderBy(w => w.Order).Select(w => new WaypointInput(w.Label, new(w.Latitude,w.Longitude))).ToArray(), p.MaxDetourMinutes, p.ExpiresAt);
    public static GeoPoint[] Geometry(RoutePlan p) => JsonSerializer.Deserialize<GeoJsonLine>(p.GeometryJson)!.coordinates.Select(c => new GeoPoint(c[1],c[0])).ToArray();
    private sealed record GeoJsonLine(string type, double[][] coordinates);
    public static async Task Attach(AppDbContext db, Trip t, Guid id, DateTimeOffset now, CancellationToken ct)
    {
        var plan = await db.RoutePlans.FromSqlInterpolated($"SELECT * FROM \"RoutePlans\" WHERE \"Id\" = {id} FOR UPDATE").Include(p => p.Waypoints).SingleOrDefaultAsync(ct);
        if (plan is null || plan.OwnerId != t.DriverId || plan.ExpiresAt <= now || await db.Trips.AnyAsync(x => x.RoutePlanId == id && x.Id != t.Id,ct)) throw new OperationException(409,"Маршрут недоступний або застарів. Розрахуйте його знову.");
        var locations = await db.Locations.Where(l => l.Id == t.FromLocationId || l.Id == t.ToLocationId).ToListAsync(ct);
        var a = locations.Single(l => l.Id == t.FromLocationId); var b = locations.Single(l => l.Id == t.ToLocationId);
        var points = plan.Waypoints.OrderBy(w => w.Order).ToArray();
        if (points.Length < 2 || RoadGeometry.Distance(new(points[0].Latitude,points[0].Longitude),new(t.FromLatitude ?? a.Latitude!.Value,t.FromLongitude ?? a.Longitude!.Value)) > 110 ||
            RoadGeometry.Distance(new(points[^1].Latitude,points[^1].Longitude),new(t.ToLatitude ?? b.Latitude!.Value,t.ToLongitude ?? b.Longitude!.Value)) > 110) throw new OperationException(400,"Кінцеві точки маршруту не відповідають поїздці.");
        plan.ExpiresAt = null;
    }
}
