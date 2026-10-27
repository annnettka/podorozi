using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using PoDorozi.Application;
namespace PoDorozi.Api;

public static class MobilityEndpoints
{
    public static void MapMobility(this RouteGroupBuilder api)
    {
        api.MapGet("/districts", () => Districts.All);
        var member = api.MapGroup("").RequireAuthorization().RequireRateLimiting("mobility");
        member.MapGet("/inbox/summary", async (IInboxService svc, ClaimsPrincipal u, CancellationToken ct) => await svc.Summary(CurrentUser.Id(u), ct));
        member.MapGet("/inbox", async (string? filter, int? page, Guid? trip, IInboxService svc, ClaimsPrincipal u, CancellationToken ct) => await svc.List(CurrentUser.Id(u), filter ?? "attention", page ?? 1, trip, ct));
        member.MapPost("/inbox/read", async (InboxReadInput input, IInboxService svc, ClaimsPrincipal u, CancellationToken ct) => { await svc.Read(CurrentUser.Id(u), input, ct); return Results.NoContent(); });
        member.MapGet("/users/me/journeys", async (string? view, int? page, IInboxService svc, ClaimsPrincipal u, CancellationToken ct) => await svc.Journeys(CurrentUser.Id(u), view ?? "upcoming", page ?? 1, ct));
        member.MapGet("/users/me/next-trip", async (IInboxService svc, ClaimsPrincipal u, CancellationToken ct) => {
            var next = await svc.NextTrip(CurrentUser.Id(u), ct); return next is null ? (IResult)Results.Text("null", "application/json") : Results.Ok(next);
        });
        member.MapPut("/users/me/preferences", async (PreferencesInput input, IProfileVehicles svc, ClaimsPrincipal u, CancellationToken ct) => await svc.Preferences(CurrentUser.Id(u), input, ct));
        member.MapGet("/users/{id:guid}/public", async (Guid id, IProfileVehicles svc, ClaimsPrincipal u, CancellationToken ct) => await svc.PublicProfile(CurrentUser.Id(u), id, ct));
        member.MapPut("/users/{id:guid}/block", async (Guid id, BlockInput input, IProfileVehicles svc, ClaimsPrincipal u, CancellationToken ct) => { await svc.Block(CurrentUser.Id(u), id, input.Blocked, ct); return Results.NoContent(); });
        member.MapGet("/users/me/vehicles", async (IProfileVehicles svc, ClaimsPrincipal u, CancellationToken ct) => await svc.Vehicles(CurrentUser.Id(u), ct));
        member.MapPost("/users/me/vehicles", async (VehicleInput input, IProfileVehicles svc, ClaimsPrincipal u, CancellationToken ct) => Results.Ok(await svc.SaveVehicle(CurrentUser.Id(u), null, input, ct)));
        member.MapPut("/users/me/vehicles/{id:guid}", async (Guid id, VehicleInput input, IProfileVehicles svc, ClaimsPrincipal u, CancellationToken ct) => await svc.SaveVehicle(CurrentUser.Id(u), id, input, ct));
        member.MapDelete("/users/me/vehicles/{id:guid}", async (Guid id, IProfileVehicles svc, ClaimsPrincipal u, CancellationToken ct) => { await svc.ArchiveVehicle(CurrentUser.Id(u), id, ct); return Results.NoContent(); });
        member.MapGet("/discovery/{role}", async (string role, [AsParameters] TripQuery query, IIdentityService identity, ITripRepository trips, IRideRequestRepository requests, ClaimsPrincipal u, TimeProvider clock, CancellationToken ct) => {
            var id = CurrentUser.Id(u); var f = query.Filter();
            if (query.Scope is null or "mine") {
                var profile = await identity.Profile(id, ct);
                if (Enum.TryParse<PoDorozi.Domain.District>(profile?.PreferredDistrict, out var district)) f = f with { OriginDistrict = district };
            }
            // Citywide includes all six districts. Nearby origins remain explicitly available as a separate scope.
            f = f with { CityOnly = query.Scope != "nearby" };
            return role switch { "passenger" => Results.Ok(await trips.List(f, null, clock.GetUtcNow(), ct)),
                "driver" => Results.Ok(await requests.List(f, id, false, clock.GetUtcNow(), ct)), _ => Results.BadRequest() };
        });
        member.MapPost("/trips/{id:guid}/bookings", async (Guid id, BookingInput input, IBookingService svc, ClaimsPrincipal u, CancellationToken ct) => await svc.Request(CurrentUser.Id(u), id, input, ct));
        member.MapGet("/trips/{id:guid}/my-booking", async (Guid id, IBookingService svc, ClaimsPrincipal u, CancellationToken ct) => {
            var booking = await svc.ForTrip(CurrentUser.Id(u), id, ct);
            return booking is null ? (IResult)Results.Text("null", "application/json") : Results.Ok(booking);
        });
        member.MapGet("/users/me/bookings", async (int? page, string? role, IBookingService svc, ClaimsPrincipal u, CancellationToken ct) => await svc.List(CurrentUser.Id(u), page ?? 1, ct, role));
        member.MapGet("/bookings/{id:guid}", async (Guid id, IBookingService svc, ClaimsPrincipal u, CancellationToken ct) => await svc.Find(CurrentUser.Id(u), id, ct));
        member.MapPost("/bookings/{id:guid}/{action}", async (Guid id, string action, IBookingService svc, ClaimsPrincipal u, CancellationToken ct) => await svc.Transition(CurrentUser.Id(u), id, action, ct));
        member.MapPost("/trips/{id:guid}/cancel", async (Guid id, IBookingService svc, ClaimsPrincipal u, CancellationToken ct) => { await svc.CancelTrip(CurrentUser.Id(u), id, ct); return Results.NoContent(); });
        member.MapPost("/ride-requests/{id:guid}/offers", async (Guid id, OfferInput input, IBookingService svc, ClaimsPrincipal u, CancellationToken ct) => await svc.Offer(CurrentUser.Id(u), id, input, ct));
        member.MapGet("/users/me/offers", async (int? page, IBookingService svc, ClaimsPrincipal u, CancellationToken ct) => await svc.Offers(CurrentUser.Id(u), page ?? 1, ct));
        member.MapGet("/offers/{id:guid}", async (Guid id, IBookingService svc, ClaimsPrincipal u, CancellationToken ct) => await svc.FindOffer(CurrentUser.Id(u), id, ct));
        member.MapPost("/offers/{id:guid}/{action}", async (Guid id, string action, IBookingService svc, ClaimsPrincipal u, CancellationToken ct) => action is "accept" or "reject" ? Results.Ok(await svc.Respond(CurrentUser.Id(u), id, action == "accept", ct)) : Results.BadRequest());
        member.MapPost("/conversations", async (ConversationInput input, ICommunicationService svc, ClaimsPrincipal u, CancellationToken ct) => await svc.Open(CurrentUser.Id(u), input, ct));
        member.MapGet("/conversations", async (int? page, ICommunicationService svc, ClaimsPrincipal u, CancellationToken ct) => await svc.Conversations(CurrentUser.Id(u), page ?? 1, ct));
        member.MapGet("/conversations/{id:guid}/messages", async (Guid id, int? page, ICommunicationService svc, ClaimsPrincipal u, CancellationToken ct) => await svc.Messages(CurrentUser.Id(u), id, page ?? 1, ct));
        member.MapPost("/conversations/{id:guid}/messages", async (Guid id, MessageInput input, ICommunicationService svc, ClaimsPrincipal u, CancellationToken ct) => await svc.Send(CurrentUser.Id(u), id, input, ct));
        member.MapGet("/notifications", async (int? page, ICommunicationService svc, ClaimsPrincipal u, CancellationToken ct) => await svc.Notifications(CurrentUser.Id(u), page ?? 1, ct));
        member.MapPost("/notifications/{id:guid}/read", async (Guid id, ICommunicationService svc, ClaimsPrincipal u, CancellationToken ct) => { await svc.ReadNotification(CurrentUser.Id(u), id, ct); return Results.NoContent(); });
    }
    public sealed record BlockInput(bool Blocked);
}
