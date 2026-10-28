using Microsoft.EntityFrameworkCore;
using PoDorozi.Domain;
namespace PoDorozi.Infrastructure.Persistence;

public sealed partial class AccountRequests
{
    private async Task Erase(Guid user, CancellationToken ct)
    {
        var now = Now;
        // Same lock order as bookings: accounts, trips, ride requests. Lock even past
        // trips: their conversations may still receive a message during processing.
        var trips = await db.Trips.FromSqlInterpolated($"SELECT * FROM \"Trips\" t WHERE t.\"DriverId\" = {user} OR EXISTS (SELECT 1 FROM \"Bookings\" b WHERE b.\"TripId\" = t.\"Id\" AND b.\"PassengerId\" = {user}) OR EXISTS (SELECT 1 FROM \"Conversations\" c WHERE c.\"TripId\" = t.\"Id\" AND c.\"PassengerId\" = {user}) ORDER BY t.\"Id\" FOR UPDATE").AsNoTracking().ToListAsync(ct);
        var ownTrips = trips.Where(t => t.DriverId == user).Select(t => t.Id).ToArray();
        await db.TripPositions.Where(p=>ownTrips.Contains(p.TripId)).ExecuteDeleteAsync(ct);
        await db.Trips.Where(t=>ownTrips.Contains(t.Id)).ExecuteUpdateAsync(s=>s.SetProperty(t=>t.RoutePlanId,(Guid?)null).SetProperty(t=>t.LocationSharingEnabled,false),ct);
        await db.RoutePlans.Where(p=>p.OwnerId==user).ExecuteDeleteAsync(ct);
        var ownRequests = await db.RideRequests.Where(r => r.PassengerId == user).Select(r => r.Id).ToArrayAsync(ct);
        var conversations = await db.Conversations.Where(c => c.PassengerId == user || c.DriverId == user || (c.TripId != null && ownTrips.Contains(c.TripId.Value))).Select(c => c.Id).ToArrayAsync(ct);
        var futureBookings = await db.Bookings.Where(b => (b.PassengerId == user || ownTrips.Contains(b.TripId)) && (b.Trip.Status==TripStatus.InProgress || (b.Trip.Status == TripStatus.Published && b.Trip.DepartureAt > now)) && (b.Status == BookingStatus.Pending || b.Status == BookingStatus.Confirmed))
            .Select(b => new { b.Id, b.PassengerId, b.Trip.DriverId }).ToListAsync(ct);
        foreach (var b in futureBookings)
            MobilityRules.Notify(db, b.PassengerId == user ? b.DriverId : b.PassengerId, "Бронювання скасовано. Учасник більше не може взяти участь у поїздці.", $"booking_{b.Id}", now);
        var offers = await db.TripOffers.Where(o => (ownTrips.Contains(o.TripId) || ownRequests.Contains(o.RideRequestId)) && (o.Status == OfferStatus.Pending || (o.Status == OfferStatus.Accepted && o.Trip.DepartureAt > now)))
            .Select(o => new { o.Id, o.Trip.DriverId, o.RideRequest.PassengerId }).ToListAsync(ct);
        foreach (var o in offers)
            if (o.DriverId != user || o.PassengerId != user)
                MobilityRules.Notify(db, o.DriverId == user ? o.PassengerId : o.DriverId, "Пропозицію закрито. Учасник більше не може взяти участь у поїздці.", $"offer_{o.Id}", now);
        var bookingIds = futureBookings.Select(b => b.Id).ToArray(); var offerIds = offers.Select(o => o.Id).ToArray();
        await db.Bookings.Where(b => bookingIds.Contains(b.Id)).ExecuteUpdateAsync(s => s.SetProperty(b => b.Status, BookingStatus.Cancelled).SetProperty(b => b.UpdatedAt, now), ct);
        await db.TripOffers.Where(o => offerIds.Contains(o.Id)).ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, OfferStatus.Cancelled).SetProperty(o => o.UpdatedAt, now), ct);
        await db.Trips.Where(t => ownTrips.Contains(t.Id) && (t.Status==TripStatus.InProgress || (t.Status == TripStatus.Published && t.DepartureAt > now))).ExecuteUpdateAsync(s => s.SetProperty(t => t.Status, TripStatus.Cancelled), ct);
        await db.RideRequests.Where(r => ownRequests.Contains(r.Id) && r.Status == RideRequestStatus.Open).ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, RideRequestStatus.Cancelled), ct);

        // Free text can name either participant. Erase the private thread contents,
        // preserving its structural link for the other participant's history.
        await db.Messages.Where(m => m.SenderId == user || conversations.Contains(m.ConversationId)).ExecuteDeleteAsync(ct);
        await db.Bookings.Where(b => b.PassengerId == user || ownTrips.Contains(b.TripId)).ExecuteUpdateAsync(s => s.SetProperty(b => b.Message, (string?)null)
            .SetProperty(b=>b.PickupLatitude,(double?)null).SetProperty(b=>b.PickupLongitude,(double?)null).SetProperty(b=>b.DropoffLatitude,(double?)null).SetProperty(b=>b.DropoffLongitude,(double?)null)
            .SetProperty(b=>b.PickupProgressMeters,(double?)null).SetProperty(b=>b.DropoffProgressMeters,(double?)null).SetProperty(b=>b.DetourSeconds,(double?)null).SetProperty(b=>b.ApproachAlerts,false), ct);
        await db.TripOffers.Where(o => ownTrips.Contains(o.TripId) || ownRequests.Contains(o.RideRequestId)).ExecuteUpdateAsync(s => s.SetProperty(o => o.Message, (string?)null), ct);
        await db.Trips.Where(t => ownTrips.Contains(t.Id)).ExecuteUpdateAsync(s => s.SetProperty(t => t.VehicleId, (Guid?)null).SetProperty(t => t.Notes, (string?)null)
            .SetProperty(t => t.FromLatitude, (double?)null).SetProperty(t => t.FromLongitude, (double?)null).SetProperty(t => t.ToLatitude, (double?)null).SetProperty(t => t.ToLongitude, (double?)null), ct);
        // Required request coordinates become public named-location centroids.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "RideRequests" r SET "Comment" = NULL,
                "FromLatitude" = COALESCE(f."Latitude", 49.84), "FromLongitude" = COALESCE(f."Longitude", 24.03),
                "ToLatitude" = COALESCE(t."Latitude", 49.84), "ToLongitude" = COALESCE(t."Longitude", 24.03)
            FROM "Locations" f, "Locations" t
            WHERE r."PassengerId" = {user} AND f."Id" = r."FromLocationId" AND t."Id" = r."ToLocationId"
            """, ct);
        await db.NotificationOutbox.Where(o => o.Notification.UserId == user).ExecuteDeleteAsync(ct);
        await db.Notifications.Where(n => n.UserId == user).ExecuteDeleteAsync(ct);
        await db.UserBlocks.Where(b => b.UserId == user || b.TargetId == user).ExecuteDeleteAsync(ct);
        await db.Vehicles.Where(v => v.OwnerId == user).ExecuteDeleteAsync(ct);
        await db.Sessions.Where(s => s.UserId == user).ExecuteDeleteAsync(ct);
        await db.ExternalLogins.Where(l => l.UserId == user).ExecuteDeleteAsync(ct);

        // Unshared records have no remaining purpose. Shared rows keep their PK/FKs.
        await db.Trips.Where(t => ownTrips.Contains(t.Id) && !db.Bookings.Any(b => b.TripId == t.Id) && !db.TripOffers.Any(o => o.TripId == t.Id) && !db.Conversations.Any(c => c.TripId == t.Id)).ExecuteDeleteAsync(ct);
        await db.RideRequests.Where(r => ownRequests.Contains(r.Id) && !db.TripOffers.Any(o => o.RideRequestId == r.Id) && !db.Conversations.Any(c => c.RideRequestId == r.Id)).ExecuteDeleteAsync(ct);
        foreach (var trip in await db.Trips.Where(t => t.DriverId == user).Select(t => t.Id).ToListAsync(ct))
        {
            var alias = await HistoryPlaceholder(ct);
            await db.Trips.Where(t => t.Id == trip).ExecuteUpdateAsync(s => s.SetProperty(t => t.DriverId, alias), ct);
        }
        var passengerTrips = await db.Bookings.Where(b => b.PassengerId == user).Select(b => b.TripId)
            .Union(db.Conversations.Where(c => c.PassengerId == user && c.TripId != null).Select(c => c.TripId!.Value)).ToListAsync(ct);
        foreach (var trip in passengerTrips)
        {
            var alias = await HistoryPlaceholder(ct);
            await db.Bookings.Where(b => b.TripId == trip && b.PassengerId == user).ExecuteUpdateAsync(s => s.SetProperty(b => b.PassengerId, alias).SetProperty(b => b.SubmissionKey, Guid.NewGuid()), ct);
            await db.Conversations.Where(c => c.TripId == trip && c.PassengerId == user).ExecuteUpdateAsync(s => s.SetProperty(c => c.PassengerId, alias), ct);
        }
        foreach (var conversation in await db.Conversations.Where(c => c.RideRequestId != null && (c.PassengerId == user || c.DriverId == user)).Select(c => c.Id).ToListAsync(ct))
        {
            var alias = await HistoryPlaceholder(ct);
            await db.Conversations.Where(c => c.Id == conversation).ExecuteUpdateAsync(s => s
                .SetProperty(c => c.PassengerId, c => c.PassengerId == user ? alias : c.PassengerId)
                .SetProperty(c => c.DriverId, c => c.DriverId == user ? alias : c.DriverId)
                .SetProperty(c => c.RequestOfferStatus, RequestOfferStatus.Rejected), ct);
        }
        foreach (var request in await db.RideRequests.Where(r => r.PassengerId == user).Select(r => r.Id).ToListAsync(ct))
        {
            var alias = await HistoryPlaceholder(ct);
            await db.RideRequests.Where(r => r.Id == request).ExecuteUpdateAsync(s => s.SetProperty(r => r.PassengerId, alias), ct);
        }
        await db.AccountDeletionRequests.Where(r => r.UserId == user).ExecuteUpdateAsync(s => s.SetProperty(r => r.UserId, (Guid?)null), ct);
        await db.Users.Where(u => u.Id == user).ExecuteDeleteAsync(ct);
        await PruneUnownedHistory(ct);
    }
    private async Task<Guid> HistoryPlaceholder(CancellationToken ct)
    {
        // Per-context identity; never a global passenger (which would collide with
        // unique trip/passenger keys), and never a mapping back to the erased UUID.
        var alias = new User { DisplayName = "Видалений користувач", IsDeleted = true, CreatedAt = DateTimeOffset.UnixEpoch, UpdatedAt = DateTimeOffset.UnixEpoch };
        db.Users.Add(alias); await db.SaveChangesAsync(ct); return alias.Id;
    }
    private async Task PruneUnownedHistory(CancellationToken ct)
    {
        // Once the last identifiable participant leaves, there is no remaining
        // user's history to protect. Do not accumulate an indefinite shadow archive.
        var ids = await db.Trips.Where(t => t.Driver.IsDeleted &&
            !db.Bookings.Any(b => b.TripId == t.Id && !b.Passenger.IsDeleted) &&
            !db.Conversations.Any(c => c.TripId == t.Id && !c.Passenger.IsDeleted) &&
            !db.TripOffers.Any(o => o.TripId == t.Id && !o.RideRequest.Passenger.IsDeleted)).Select(t => t.Id).ToArrayAsync(ct);
        await db.Messages.Where(m => (m.Conversation.TripId != null && ids.Contains(m.Conversation.TripId.Value))).ExecuteDeleteAsync(ct);
        await db.TripOffers.Where(o => ids.Contains(o.TripId)).ExecuteDeleteAsync(ct);
        await db.Bookings.Where(b => ids.Contains(b.TripId)).ExecuteDeleteAsync(ct);
        await db.Conversations.Where(c => (c.TripId != null && ids.Contains(c.TripId.Value))).ExecuteDeleteAsync(ct);
        await db.Trips.Where(t => ids.Contains(t.Id)).ExecuteDeleteAsync(ct);
        var unowned = db.Conversations.Where(c => c.RideRequestId != null && c.Passenger.IsDeleted && c.Driver!.IsDeleted);
        await db.Messages.Where(m => unowned.Select(c => c.Id).Contains(m.ConversationId)).ExecuteDeleteAsync(ct);
        await unowned.ExecuteDeleteAsync(ct);
        await db.RideRequests.Where(r => r.Passenger.IsDeleted && !db.TripOffers.Any(o => o.RideRequestId == r.Id) && !db.Conversations.Any(c => c.RideRequestId == r.Id)).ExecuteDeleteAsync(ct);
        await db.Users.Where(u => u.IsDeleted && !db.Trips.Any(t => t.DriverId == u.Id) && !db.Bookings.Any(b => b.PassengerId == u.Id) &&
            !db.RideRequests.Any(r => r.PassengerId == u.Id) && !db.Conversations.Any(c => c.PassengerId == u.Id || c.DriverId == u.Id)).ExecuteDeleteAsync(ct);
    }
}
