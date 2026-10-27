using System.Text.Json;
using PoDorozi.Domain;
namespace PoDorozi.Application;

public sealed record WaypointInput(string Label, GeoPointDto Point);
public sealed record CalculateRouteInput(IReadOnlyList<WaypointInput> Waypoints, int MaxDetourMinutes = 5);
public sealed record RoutePlanDto(Guid Id, string Provider, JsonElement Geometry, double DistanceMeters, double DurationSeconds,
    IReadOnlyList<WaypointInput> Waypoints, int MaxDetourMinutes, DateTimeOffset? ExpiresAt);
public sealed record RoutingCapabilities(bool Configured, string Provider, bool AvoidPolygons, int MaxWaypoints);
public sealed record RoadLeg(double Seconds, double Meters);
public sealed record RoadPath(IReadOnlyList<GeoPoint> Geometry, double Meters, double Seconds, IReadOnlyList<RoadLeg> Legs);
public sealed record RoadResponse(string Provider, IReadOnlyList<RoadPath> Routes, IReadOnlyList<GeoPoint> SnappedPoints);
public interface IRoutingProvider
{
    RoutingCapabilities Capabilities { get; }
    Task<RoadResponse> Calculate(IReadOnlyList<GeoPoint> points, bool alternatives, CancellationToken ct);
}
public sealed record ReplaceRouteInput(Guid RoutePlanId, bool AllowJoiningInProgress);
public sealed record RouteMatchInput(GeoPointDto Pickup, GeoPointDto Dropoff, DateTimeOffset PickupAt, int Seats = 1, int MaxDetourMinutes = 10, int TimeToleranceMinutes = 30, DateTimeOffset? ArriveBy = null);
public sealed record RouteMatchDto(TripDto Trip, double PickupDistanceMeters, double DetourSeconds, DateTimeOffset EstimatedPickupAt, string Reason, DateTimeOffset? EstimatedDropoffAt = null);
public sealed record RouteMatchesDto(IReadOnlyList<RouteMatchDto> Items, bool Truncated, string EstimateNotice);
public interface IRoadTrips
{
    RoutingCapabilities Capabilities { get; }
    Task<IReadOnlyList<RoutePlanDto>> Calculate(Guid user, CalculateRouteInput input, CancellationToken ct);
    Task<RoutePlanDto?> Route(Guid trip, Guid? viewer, CancellationToken ct);
    Task Replace(Guid user, Guid trip, ReplaceRouteInput input, CancellationToken ct);
    Task<RouteMatchesDto> Match(Guid user, RouteMatchInput input, CancellationToken ct);
}
public sealed record LocationUpdateInput(GeoPointDto Point, double AccuracyMeters, DateTimeOffset RecordedAt);
public sealed record LivePositionDto(GeoPointDto Point, double AccuracyMeters, DateTimeOffset RecordedAt, bool OnRoute);
public sealed record PickupDto(Guid BookingId, string Passenger, int Seats, string Status, string PickupState, GeoPointDto? Pickup, GeoPointDto? Dropoff);
public sealed record ActiveTripDto(string Status, bool IsDriver, bool SharingEnabled, bool Stale, LivePositionDto? Position,
    int? ApproximateProgressPercent, int AvailableSeats, IReadOnlyList<PickupDto> Pickups, bool CanRequestSeat,
    DateTimeOffset? StartedAt, string Notice, IReadOnlyList<WaypointInput>? NavigationStops = null);
public sealed record SharingInput(bool Enabled, bool Confirmed = false);
public sealed record JoinTripInput(GeoPointDto Pickup, GeoPointDto Dropoff, int Seats, string? Message, Guid SubmissionKey,
    bool SafePickupConfirmed, bool ApproachAlerts = false);
public interface IActiveTrips
{
    Task<ActiveTripDto> View(Guid user, Guid trip, CancellationToken ct);
    Task Transition(Guid user, Guid trip, string action, CancellationToken ct);
    Task Share(Guid user, Guid trip, SharingInput input, CancellationToken ct);
    Task UpdateLocation(Guid user, Guid trip, LocationUpdateInput input, CancellationToken ct);
    Task<BookingDto> Join(Guid user, Guid trip, JoinTripInput input, CancellationToken ct, bool activeOnly = true);
    Task Pickup(Guid user, Guid trip, Guid booking, string action, CancellationToken ct);
}
