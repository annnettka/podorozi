using System.Security.Claims;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using PoDorozi.Application;
namespace PoDorozi.Api;

public static class RoadEndpoints
{
    public static void MapRoadMobility(this RouteGroupBuilder api)
    {
        api.MapGet("/routing/capabilities",(IRoadTrips roads)=>roads.Capabilities);
        api.MapGet("/trips/{id:guid}/route",async(Guid id,ClaimsPrincipal u,IRoadTrips roads,CancellationToken ct)=> {
            Guid.TryParse(u.FindFirstValue(ClaimTypes.NameIdentifier),out var viewer);var p=await roads.Route(id,viewer==Guid.Empty?null:viewer,ct);return p==null?(IResult)Results.Text("null","application/json"):Results.Ok(p);
        });
        var member=api.MapGroup("").RequireAuthorization().RequireRateLimiting("mobility");
        member.MapPost("/routing/plans",async(CalculateRouteInput input,IRoadTrips roads,ClaimsPrincipal u,CancellationToken ct)=>await roads.Calculate(CurrentUser.Id(u),input,ct)).RequireRateLimiting("routing");
        member.MapPost("/route-matches",async(RouteMatchInput input,IRoadTrips roads,ClaimsPrincipal u,CancellationToken ct)=>await roads.Match(CurrentUser.Id(u),input,ct)).RequireRateLimiting("routing");
        member.MapPut("/trips/{id:guid}/route",async(Guid id,ReplaceRouteInput input,IRoadTrips roads,ClaimsPrincipal u,CancellationToken ct)=>{await roads.Replace(CurrentUser.Id(u),id,input,ct);return Results.NoContent();});
        member.MapGet("/trips/{id:guid}/active",async(Guid id,IActiveTrips trips,ClaimsPrincipal u,CancellationToken ct)=>await trips.View(CurrentUser.Id(u),id,ct));
        member.MapPost("/trips/{id:guid}/state/{action}",async(Guid id,string action,IActiveTrips trips,ClaimsPrincipal u,CancellationToken ct)=>{await trips.Transition(CurrentUser.Id(u),id,action,ct);return Results.NoContent();});
        member.MapPut("/trips/{id:guid}/location-sharing",async(Guid id,SharingInput input,IActiveTrips trips,ClaimsPrincipal u,CancellationToken ct)=>{await trips.Share(CurrentUser.Id(u),id,input,ct);return Results.NoContent();});
        member.MapPut("/trips/{id:guid}/position",async(Guid id,LocationUpdateInput input,IActiveTrips trips,ClaimsPrincipal u,CancellationToken ct)=>{await trips.UpdateLocation(CurrentUser.Id(u),id,input,ct);return Results.NoContent();});
        member.MapPost("/trips/{id:guid}/join",async(Guid id,JoinTripInput input,IActiveTrips trips,ClaimsPrincipal u,CancellationToken ct)=>await trips.Join(CurrentUser.Id(u),id,input,ct)).RequireRateLimiting("routing");
        member.MapPost("/trips/{id:guid}/route-bookings",async(Guid id,JoinTripInput input,IActiveTrips trips,ClaimsPrincipal u,CancellationToken ct)=>await trips.Join(CurrentUser.Id(u),id,input,ct,false)).RequireRateLimiting("routing");
        member.MapPost("/trips/{id:guid}/pickups/{booking:guid}/{action}",async(Guid id,Guid booking,string action,IActiveTrips trips,ClaimsPrincipal u,CancellationToken ct)=>{await trips.Pickup(CurrentUser.Id(u),id,booking,action,ct);return Results.NoContent();});
    }
}
