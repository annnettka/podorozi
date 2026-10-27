using Microsoft.EntityFrameworkCore;
using PoDorozi.Application;
using PoDorozi.Domain;
namespace PoDorozi.Infrastructure.Persistence;

public sealed class InboxService(AppDbContext db, TimeProvider clock) : IInboxService
{
    // One row per resource. Notifications are aggregated once for this user before the unions;
    // unread totals are never multiplied by joins to bookings, offers or messages.
    private IQueryable<InboxItemDto> Items(Guid user)
    {
        var now = clock.GetUtcNow();
        return db.Database.SqlQuery<InboxItemDto>($"""
            WITH notices AS (
                SELECT "Target", COUNT(*) FILTER (WHERE "ReadAt" IS NULL)::int AS unread,
                    MAX("CreatedAt") AS updated,
                    (array_agg("Text" ORDER BY "CreatedAt" DESC, "Id" DESC))[1] AS preview
                FROM "Notifications" WHERE "UserId" = {user} GROUP BY "Target"
            ), known AS (
                SELECT 'booking_' || b."Id"::text AS "Target", 'booking'::text AS "Kind", t."Id" AS "TripId",
                    f."Name" || ' → ' || d."Name" AS "Title",
                    COALESCE(n.preview, 'Запит на місця у поїздці') AS "Preview",
                    CASE WHEN t."DriverId" = {user} THEN p."DisplayName" ELSE driver."DisplayName" END AS "Person",
                    b."Status"::text AS "Status", GREATEST(b."UpdatedAt", n.updated) AS "UpdatedAt",
                    t."DepartureAt" AS "DepartureAt", COALESCE(n.unread, 0)::int AS "UnreadCount",
                    (t."DriverId" = {user} AND b."Status" = 'Pending' AND t."Status" = 'Published' AND t."DepartureAt" > {now}) AS "Actionable"
                FROM "Bookings" b JOIN "Trips" t ON t."Id" = b."TripId"
                JOIN "Locations" f ON f."Id" = t."FromLocationId" JOIN "Locations" d ON d."Id" = t."ToLocationId"
                JOIN "Users" p ON p."Id" = b."PassengerId" JOIN "Users" driver ON driver."Id" = t."DriverId"
                LEFT JOIN notices n ON n."Target" = 'booking_' || b."Id"::text
                WHERE b."PassengerId" = {user} OR t."DriverId" = {user}
                UNION ALL
                SELECT 'offer_' || o."Id"::text, 'offer'::text, t."Id", f."Name" || ' → ' || d."Name",
                    COALESCE(n.preview, 'Пропозиція на пасажирський запит'),
                    CASE WHEN r."PassengerId" = {user} THEN driver."DisplayName" ELSE p."DisplayName" END,
                    o."Status"::text, GREATEST(o."UpdatedAt", n.updated), t."DepartureAt", COALESCE(n.unread, 0)::int,
                    (r."PassengerId" = {user} AND o."Status" = 'Pending' AND r."Status" = 'Open' AND r."DepartureAt" > {now} AND t."Status" = 'Published' AND t."DepartureAt" > {now})
                FROM "TripOffers" o JOIN "Trips" t ON t."Id" = o."TripId" JOIN "RideRequests" r ON r."Id" = o."RideRequestId"
                JOIN "Locations" f ON f."Id" = t."FromLocationId" JOIN "Locations" d ON d."Id" = t."ToLocationId"
                JOIN "Users" p ON p."Id" = r."PassengerId" JOIN "Users" driver ON driver."Id" = t."DriverId"
                LEFT JOIN notices n ON n."Target" = 'offer_' || o."Id"::text
                WHERE r."PassengerId" = {user} OR t."DriverId" = {user}
                UNION ALL
                SELECT 'conversation_' || c."Id"::text, 'conversation'::text, t."Id", f."Name" || ' → ' || d."Name",
                    'Розмова про поїздку'::text,
                    CASE WHEN c."PassengerId" = {user} THEN driver."DisplayName" ELSE p."DisplayName" END,
                    ''::text, GREATEST(c."CreatedAt", n.updated, (SELECT MAX(m."CreatedAt") FROM "Messages" m WHERE m."ConversationId" = c."Id")),
                    t."DepartureAt", COALESCE(n.unread, 0)::int, false
                FROM "Conversations" c JOIN "Trips" t ON t."Id" = c."TripId"
                JOIN "Locations" f ON f."Id" = t."FromLocationId" JOIN "Locations" d ON d."Id" = t."ToLocationId"
                JOIN "Users" p ON p."Id" = c."PassengerId" JOIN "Users" driver ON driver."Id" = t."DriverId"
                LEFT JOIN notices n ON n."Target" = 'conversation_' || c."Id"::text
                WHERE c."PassengerId" = {user} OR t."DriverId" = {user}
            )
            SELECT * FROM known
            UNION ALL
            SELECT n."Target", 'notification'::text, NULL::uuid, 'Новини поїздки'::text, n.preview, ''::text, ''::text,
                n.updated, NULL::timestamptz, n.unread, false
            FROM notices n WHERE NOT EXISTS (SELECT 1 FROM known k WHERE k."Target" = n."Target")
            """);
    }
    public Task<InboxSummaryDto> Summary(Guid user, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return db.Database.SqlQuery<InboxSummaryDto>($"""
            SELECT (SELECT COUNT(*)::int FROM "Notifications" WHERE "UserId" = {user} AND "ReadAt" IS NULL) AS "UnreadCount",
                (SELECT COUNT(*)::int FROM "Bookings" b JOIN "Trips" t ON t."Id" = b."TripId"
                    WHERE t."DriverId" = {user} AND b."Status" = 'Pending' AND t."Status" = 'Published' AND t."DepartureAt" > {now})
                + (SELECT COUNT(*)::int FROM "TripOffers" o JOIN "Trips" t ON t."Id" = o."TripId" JOIN "RideRequests" r ON r."Id" = o."RideRequestId"
                    WHERE r."PassengerId" = {user} AND o."Status" = 'Pending' AND r."Status" = 'Open' AND r."DepartureAt" > {now}
                        AND t."Status" = 'Published' AND t."DepartureAt" > {now}) AS "ActionableCount"
            """).SingleAsync(ct);
    }
    public async Task<PageDto<InboxItemDto>> List(Guid user, string filter, int page, Guid? trip, CancellationToken ct)
    {
        MobilityRules.Page(page); if (filter is not ("attention" or "all")) throw new OperationException(400, "Оберіть фільтр вхідних.");
        var q = Items(user); if (filter == "attention") q = q.Where(x => x.Actionable); if (trip.HasValue) q = q.Where(x => x.TripId == trip);
        var count = await q.CountAsync(ct);
        return new(await q.OrderByDescending(x => x.UpdatedAt).ThenBy(x => x.Target).Skip((page - 1) * 12).Take(12).ToListAsync(ct), page, 12, count);
    }
    public async Task Read(Guid user, InboxReadInput input, CancellationToken ct)
    {
        var through = input.SeenThrough.ToUniversalTime();
        if (string.IsNullOrWhiteSpace(input.Target) || input.Target.Length > 100 || input.SeenThrough > clock.GetUtcNow().AddMinutes(1))
            throw new OperationException(400, "Некоректна позначка перегляду.");
        // Only notifications visible by the supplied detail snapshot can be read. Later events stay unread.
        await db.Notifications.Where(n => n.UserId == user && n.Target == input.Target && n.ReadAt == null && n.CreatedAt <= through)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, clock.GetUtcNow()), ct);
    }
    private IQueryable<JourneyDto> JourneyRows(Guid user) => db.Database.SqlQuery<JourneyDto>($"""
        SELECT t."Id" AS "TripId", NULL::uuid AS "BookingId", true AS "IsDriver", f."Name" AS "From", d."Name" AS "To",
            'Ви за кермом'::text AS "Person", t."DepartureAt", t."Status"::text AS "Status",
            (t."Seats" - COALESCE((SELECT SUM(b."Seats") FROM "Bookings" b WHERE b."TripId" = t."Id" AND b."Status" = 'Confirmed'), 0))::int AS "Seats", false AS "CanMessage"
        FROM "Trips" t JOIN "Locations" f ON f."Id" = t."FromLocationId" JOIN "Locations" d ON d."Id" = t."ToLocationId"
        WHERE t."DriverId" = {user}
        UNION ALL
        SELECT t."Id", b."Id", false, f."Name", d."Name", driver."DisplayName", t."DepartureAt",
            CASE WHEN t."Status" = 'Cancelled' THEN 'Cancelled' WHEN t."Status" = 'Completed' THEN 'Completed' ELSE b."Status" END::text, b."Seats",
            NOT EXISTS (SELECT 1 FROM "UserBlocks" ub WHERE (ub."UserId" = {user} AND ub."TargetId" = t."DriverId") OR (ub."UserId" = t."DriverId" AND ub."TargetId" = {user}))
        FROM "Bookings" b JOIN "Trips" t ON t."Id" = b."TripId" JOIN "Users" driver ON driver."Id" = t."DriverId"
        JOIN "Locations" f ON f."Id" = t."FromLocationId" JOIN "Locations" d ON d."Id" = t."ToLocationId"
        WHERE b."PassengerId" = {user}
        """);
    private IQueryable<JourneyDto> Upcoming(Guid user) { var now = clock.GetUtcNow(); return JourneyRows(user).Where(x => x.DepartureAt > now && (x.Status == "Published" || x.Status == "Confirmed")); }
    public async Task<PageDto<JourneyDto>> Journeys(Guid user, string view, int page, CancellationToken ct)
    {
        MobilityRules.Page(page); var now = clock.GetUtcNow();
        var q = view switch { "upcoming" => Upcoming(user), "pending" => JourneyRows(user).Where(x => x.Status == "Pending" && x.DepartureAt > now),
            "history" => JourneyRows(user).Where(x => x.DepartureAt <= now || x.Status == "Cancelled" || x.Status == "Rejected" || x.Status == "Completed"),
            _ => throw new OperationException(400, "Оберіть розділ поїздок.") };
        var total = await q.CountAsync(ct);
        var ordered = view == "history" ? q.OrderByDescending(x => x.DepartureAt) : q.OrderBy(x => x.DepartureAt);
        return new(await ordered.ThenBy(x => x.TripId).ThenBy(x => x.BookingId).Skip((page - 1) * 12).Take(12).ToListAsync(ct), page, 12, total);
    }
    public Task<JourneyDto?> NextTrip(Guid user, CancellationToken ct) => Upcoming(user).OrderBy(x => x.DepartureAt).ThenBy(x => x.TripId).ThenBy(x => x.BookingId).FirstOrDefaultAsync(ct);
}
