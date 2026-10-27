namespace PoDorozi.Domain;

// Unattached plans are private, expiring drafts; attaching one explicitly selects it.
public sealed class RoutePlan
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OwnerId { get; set; }
    public string Provider { get; set; } = "";
    public string GeometryJson { get; set; } = "";
    public double DistanceMeters { get; set; }
    public double DurationSeconds { get; set; }
    public int MaxDetourMinutes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public List<RouteWaypoint> Waypoints { get; set; } = [];
    public List<RouteSegment> Segments { get; set; } = [];
}
public sealed class RouteWaypoint
{
    public Guid RoutePlanId { get; set; }
    public int Order { get; set; }
    public string Label { get; set; } = "";
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public double LegSeconds { get; set; }
}
// Native PostgreSQL box GiST index is a coarse filter; road routing is mandatory
// for final matching. Geometry remains WGS84 GeoJSON, without a PostGIS dependency.
public sealed class RouteSegment
{
    public Guid RoutePlanId { get; set; }
    public int Order { get; set; }
    public double MinLatitude { get; set; }
    public double MaxLatitude { get; set; }
    public double MinLongitude { get; set; }
    public double MaxLongitude { get; set; }
}
public sealed class TripPosition
{
    public Guid TripId { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public double AccuracyMeters { get; set; }
    public double ProgressMeters { get; set; }
    public bool OnRoute { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
}
