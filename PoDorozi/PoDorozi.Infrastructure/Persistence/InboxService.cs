using Microsoft.EntityFrameworkCore;
using PoDorozi.Application;
using PoDorozi.Domain;
namespace PoDorozi.Infrastructure.Persistence;

public sealed class InboxService(AppDbContext db, TimeProvider clock) : IInboxService
{
    // Pending decisions stay separate. Resolved updates are folded into an existing
    // participant conversation, with each notification contributing to exactly one row.
    private IQueryable<InboxItemDto> Items(Guid user)
    {
        var now = clock.GetUtcNow();
        return db.Database.SqlQuery<InboxItemDto>($"""
            WITH notices AS (
                SELECT "Target", COUNT(*) FILTER (WHERE "ReadAt" IS NULL)::int AS unread,
                    MAX("CreatedAt") AS updated, (array_agg("Text" ORDER BY "CreatedAt" DESC, "Id" DESC))[1] AS preview
                FROM "Notifications" WHERE "UserId" = {user} GROUP BY "Target"
            ), contexts AS (
                SELECT c.* FROM "Conversations" c LEFT JOIN "Trips" t ON t."Id" = c."TripId"
                WHERE (c."PassengerId" = {user} AND c."RequestOfferStatus" IS DISTINCT FROM 'Draft') OR t."DriverId" = {user} OR c."DriverId" = {user}
            ), raw AS (
                SELECT 'booking_' || b."Id"::text AS "Target", 'booking'::text AS "Kind", t."Id" AS "TripId",
                    f."Name" || ' → ' || d."Name" AS "Title", COALESCE(n.preview, b."Message", 'Запит на місця') AS "Preview",
                    CASE WHEN t."DriverId" = {user} THEN (CASE WHEN p."DeletionRequestedAt" IS NOT NULL THEN 'Профіль недоступний' ELSE p."DisplayName" END) ELSE (CASE WHEN driver."DeletionRequestedAt" IS NOT NULL THEN 'Профіль недоступний' ELSE driver."DisplayName" END) END AS "Person",
                    b."Status"::text AS "Status", GREATEST(b."UpdatedAt", n.updated) AS "UpdatedAt", t."DepartureAt" AS "DepartureAt",
                    COALESCE(n.unread, 0)::int AS "UnreadCount",
                    (t."DriverId" = {user} AND b."Status" = 'Pending' AND (t."Status" = 'InProgress' OR (t."Status" = 'Published' AND t."DepartureAt" > {now}))) AS "Actionable",
                    CASE WHEN t."DriverId" = {user} THEN (CASE WHEN p."DeletionRequestedAt" IS NOT NULL THEN NULL ELSE p."PhotoUrl" END) ELSE (CASE WHEN driver."DeletionRequestedAt" IS NOT NULL THEN NULL ELSE driver."PhotoUrl" END) END AS "PhotoUrl",
                    (SELECT c."Id" FROM contexts c WHERE c."TripId" = t."Id" AND c."PassengerId" = b."PassengerId") AS group_id
                FROM "Bookings" b JOIN "Trips" t ON t."Id" = b."TripId"
                JOIN "Locations" f ON f."Id" = t."FromLocationId" JOIN "Locations" d ON d."Id" = t."ToLocationId"
                JOIN "Users" p ON p."Id" = b."PassengerId" JOIN "Users" driver ON driver."Id" = t."DriverId"
                LEFT JOIN notices n ON n."Target" = 'booking_' || b."Id"::text
                WHERE b."PassengerId" = {user} OR t."DriverId" = {user}
                UNION ALL
                SELECT 'offer_' || o."Id"::text, 'offer'::text, t."Id", f."Name" || ' → ' || d."Name",
                    COALESCE(n.preview, o."Message", 'Пропозиція поїздки'),
                    CASE WHEN r."PassengerId" = {user} THEN (CASE WHEN driver."DeletionRequestedAt" IS NOT NULL THEN 'Профіль недоступний' ELSE driver."DisplayName" END) ELSE (CASE WHEN p."DeletionRequestedAt" IS NOT NULL THEN 'Профіль недоступний' ELSE p."DisplayName" END) END,
                    o."Status"::text, GREATEST(o."UpdatedAt", n.updated), t."DepartureAt", COALESCE(n.unread, 0)::int,
                    (r."PassengerId" = {user} AND o."Status" = 'Pending' AND r."Status" = 'Open' AND r."DepartureAt" > {now} AND (t."Status" = 'InProgress' OR (t."Status" = 'Published' AND t."DepartureAt" > {now}))),
                    CASE WHEN r."PassengerId" = {user} THEN (CASE WHEN driver."DeletionRequestedAt" IS NOT NULL THEN NULL ELSE driver."PhotoUrl" END) ELSE (CASE WHEN p."DeletionRequestedAt" IS NOT NULL THEN NULL ELSE p."PhotoUrl" END) END,
                    (SELECT c."Id" FROM contexts c WHERE c."TripId" = t."Id" AND c."PassengerId" = r."PassengerId")
                FROM "TripOffers" o JOIN "Trips" t ON t."Id" = o."TripId" JOIN "RideRequests" r ON r."Id" = o."RideRequestId"
                JOIN "Locations" f ON f."Id" = t."FromLocationId" JOIN "Locations" d ON d."Id" = t."ToLocationId"
                JOIN "Users" p ON p."Id" = r."PassengerId" JOIN "Users" driver ON driver."Id" = t."DriverId"
                LEFT JOIN notices n ON n."Target" = 'offer_' || o."Id"::text
                WHERE r."PassengerId" = {user} OR t."DriverId" = {user}
            ), known AS (
                SELECT "Target", "Kind", "TripId", "Title", "Preview", "Person", "Status", "UpdatedAt", "DepartureAt", "UnreadCount", "Actionable", "PhotoUrl",
                    false AS "OwnMessage", false AS "HasSystemUpdate", NULL::timestamptz AS "LastMessageAt" FROM raw WHERE "Actionable" OR group_id IS NULL
                UNION ALL
                SELECT 'conversation_' || c."Id"::text, 'conversation'::text, t."Id", f."Name" || ' → ' || d."Name",
                    COALESCE(LEFT(m."Text", 160), 'Розпочніть розмову'),
                    CASE WHEN c."PassengerId" = {user} THEN (CASE WHEN driver."DeletionRequestedAt" IS NOT NULL THEN 'Профіль недоступний' ELSE driver."DisplayName" END) ELSE (CASE WHEN p."DeletionRequestedAt" IS NOT NULL THEN 'Профіль недоступний' ELSE p."DisplayName" END) END, ''::text,
                    GREATEST(c."CreatedAt", n.updated, m."CreatedAt", (SELECT MAX(r."UpdatedAt") FROM raw r WHERE r.group_id = c."Id" AND NOT r."Actionable")),
                    t."DepartureAt", (COALESCE(n.unread, 0) + COALESCE((SELECT SUM(r."UnreadCount") FROM raw r WHERE r.group_id = c."Id" AND NOT r."Actionable"), 0))::int, false,
                    CASE WHEN c."PassengerId" = {user} THEN (CASE WHEN driver."DeletionRequestedAt" IS NOT NULL THEN NULL ELSE driver."PhotoUrl" END) ELSE (CASE WHEN p."DeletionRequestedAt" IS NOT NULL THEN NULL ELSE p."PhotoUrl" END) END,
                    COALESCE(m."SenderId" = {user}, false), EXISTS (SELECT 1 FROM raw r WHERE r.group_id = c."Id" AND NOT r."Actionable" AND r."UnreadCount" > 0), m."CreatedAt"
                FROM contexts c JOIN "Trips" t ON t."Id" = c."TripId"
                JOIN "Locations" f ON f."Id" = t."FromLocationId" JOIN "Locations" d ON d."Id" = t."ToLocationId"
                JOIN "Users" p ON p."Id" = c."PassengerId" JOIN "Users" driver ON driver."Id" = t."DriverId"
                LEFT JOIN notices n ON n."Target" = 'conversation_' || c."Id"::text
                LEFT JOIN LATERAL (SELECT "Text", "SenderId", "CreatedAt" FROM "Messages" WHERE "ConversationId" = c."Id" ORDER BY "CreatedAt" DESC, "Id" DESC LIMIT 1) m ON true
                UNION ALL
                SELECT 'conversation_' || c."Id"::text, 'conversation'::text, NULL::uuid, f."Name" || ' → ' || d."Name",
                    COALESCE(LEFT(m."Text", 160), 'Чернетка пропозиції'),
                    CASE WHEN c."PassengerId" = {user} THEN (CASE WHEN driver."DeletionRequestedAt" IS NOT NULL THEN 'Профіль недоступний' ELSE driver."DisplayName" END) ELSE (CASE WHEN p."DeletionRequestedAt" IS NOT NULL THEN 'Профіль недоступний' ELSE p."DisplayName" END) END,
                    c."RequestOfferStatus"::text, GREATEST(c."CreatedAt", n.updated, m."CreatedAt"), r."DepartureAt", COALESCE(n.unread, 0)::int,
                    (c."PassengerId" = {user} AND c."RequestOfferStatus" = 'Pending' AND r."Status" = 'Open' AND r."DepartureAt" > {now}
                        AND p."DeletionRequestedAt" IS NULL AND driver."DeletionRequestedAt" IS NULL AND NOT p."IsDeleted" AND NOT driver."IsDeleted"
                        AND NOT EXISTS (SELECT 1 FROM "UserBlocks" ub WHERE (ub."UserId" = c."PassengerId" AND ub."TargetId" = c."DriverId") OR (ub."TargetId" = c."PassengerId" AND ub."UserId" = c."DriverId"))),
                    CASE WHEN c."PassengerId" = {user} THEN (CASE WHEN driver."DeletionRequestedAt" IS NOT NULL THEN NULL ELSE driver."PhotoUrl" END) ELSE (CASE WHEN p."DeletionRequestedAt" IS NOT NULL THEN NULL ELSE p."PhotoUrl" END) END,
                    COALESCE(m."SenderId" = {user}, false), COALESCE(n.unread, 0) > 0, m."CreatedAt"
                FROM contexts c JOIN "RideRequests" r ON r."Id" = c."RideRequestId"
                JOIN "Locations" f ON f."Id" = r."FromLocationId" JOIN "Locations" d ON d."Id" = r."ToLocationId"
                JOIN "Users" p ON p."Id" = c."PassengerId" JOIN "Users" driver ON driver."Id" = c."DriverId"
                LEFT JOIN notices n ON n."Target" = 'conversation_' || c."Id"::text
                LEFT JOIN LATERAL (SELECT "Text", "SenderId", "CreatedAt" FROM "Messages" WHERE "ConversationId" = c."Id" ORDER BY "CreatedAt" DESC, "Id" DESC LIMIT 1) m ON true
            )
            SELECT * FROM known
            UNION ALL
            SELECT n."Target", 'notification'::text, NULL::uuid, 'Новини поїздки'::text, n.preview, ''::text, ''::text,
                n.updated, NULL::timestamptz, n.unread, false, NULL::text, false, false, NULL::timestamptz
            FROM notices n WHERE NOT EXISTS (SELECT 1 FROM raw r WHERE r."Target" = n."Target")
                AND NOT EXISTS (SELECT 1 FROM contexts c WHERE 'conversation_' || c."Id"::text = n."Target")
            """);
    }
    internal static IQueryable<string> ConversationTargets(AppDbContext db, Guid user, Guid conversation, DateTimeOffset now) => db.Database.SqlQuery<string>($"""
        SELECT 'conversation_' || c."Id"::text AS "Value" FROM "Conversations" c LEFT JOIN "Trips" t ON t."Id" = c."TripId"
            WHERE c."Id" = {conversation} AND ((c."PassengerId" = {user} AND c."RequestOfferStatus" IS DISTINCT FROM 'Draft') OR t."DriverId" = {user} OR c."DriverId" = {user})
        UNION ALL
        SELECT 'booking_' || b."Id"::text FROM "Bookings" b JOIN "Trips" t ON t."Id" = b."TripId"
            JOIN "Conversations" c ON c."TripId" = b."TripId" AND c."PassengerId" = b."PassengerId"
            WHERE c."Id" = {conversation} AND (c."PassengerId" = {user} OR t."DriverId" = {user})
                AND NOT (t."DriverId" = {user} AND b."Status" = 'Pending' AND (t."Status" = 'InProgress' OR (t."Status" = 'Published' AND t."DepartureAt" > {now})))
        UNION ALL
        SELECT 'offer_' || o."Id"::text FROM "TripOffers" o JOIN "Trips" t ON t."Id" = o."TripId" JOIN "RideRequests" r ON r."Id" = o."RideRequestId"
            JOIN "Conversations" c ON c."TripId" = o."TripId" AND c."PassengerId" = r."PassengerId"
            WHERE c."Id" = {conversation} AND (c."PassengerId" = {user} OR t."DriverId" = {user})
                AND NOT (r."PassengerId" = {user} AND o."Status" = 'Pending' AND r."Status" = 'Open' AND r."DepartureAt" > {now} AND (t."Status" = 'InProgress' OR (t."Status" = 'Published' AND t."DepartureAt" > {now})))
        """);
    public Task<InboxSummaryDto> Summary(Guid user, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return db.Database.SqlQuery<InboxSummaryDto>($"""
            SELECT (SELECT COUNT(*)::int FROM "Notifications" WHERE "UserId" = {user} AND "ReadAt" IS NULL) AS "UnreadCount",
                (SELECT COUNT(*)::int FROM "Bookings" b JOIN "Trips" t ON t."Id" = b."TripId"
                    WHERE t."DriverId" = {user} AND b."Status" = 'Pending' AND (t."Status" = 'InProgress' OR (t."Status" = 'Published' AND t."DepartureAt" > {now})))
                + (SELECT COUNT(*)::int FROM "TripOffers" o JOIN "Trips" t ON t."Id" = o."TripId" JOIN "RideRequests" r ON r."Id" = o."RideRequestId"
                    WHERE r."PassengerId" = {user} AND o."Status" = 'Pending' AND r."Status" = 'Open' AND r."DepartureAt" > {now}
                        AND (t."Status" = 'InProgress' OR (t."Status" = 'Published' AND t."DepartureAt" > {now})))
                + (SELECT COUNT(*)::int FROM "Conversations" c JOIN "RideRequests" r ON r."Id" = c."RideRequestId"
                    JOIN "Users" p ON p."Id" = c."PassengerId" JOIN "Users" driver ON driver."Id" = c."DriverId"
                    WHERE c."PassengerId" = {user} AND c."RequestOfferStatus" = 'Pending' AND r."Status" = 'Open' AND r."DepartureAt" > {now}
                        AND p."DeletionRequestedAt" IS NULL AND driver."DeletionRequestedAt" IS NULL AND NOT p."IsDeleted" AND NOT driver."IsDeleted"
                        AND NOT EXISTS (SELECT 1 FROM "UserBlocks" ub WHERE (ub."UserId" = c."PassengerId" AND ub."TargetId" = c."DriverId") OR (ub."TargetId" = c."PassengerId" AND ub."UserId" = c."DriverId"))) AS "ActionableCount"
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
        var q = db.Notifications.Where(n => n.UserId == user && n.ReadAt == null && n.CreatedAt <= through);
        if (input.Target.StartsWith("conversation_", StringComparison.Ordinal) && Guid.TryParse(input.Target[13..], out var conversation)) {
            var targets = ConversationTargets(db, user, conversation, clock.GetUtcNow()); q = q.Where(n => n.Target == input.Target || targets.Contains(n.Target));
        } else q = q.Where(n => n.Target == input.Target);
        await q.ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, clock.GetUtcNow()), ct);
    }
    private IQueryable<JourneyDto> JourneyRows(Guid user) => db.Database.SqlQuery<JourneyDto>($"""
        SELECT t."Id" AS "TripId", NULL::uuid AS "BookingId", true AS "IsDriver", f."Name" AS "From", d."Name" AS "To",
            'Ви за кермом'::text AS "Person", t."DepartureAt", t."Status"::text AS "Status",
            (t."Seats" - COALESCE((SELECT SUM(b."Seats") FROM "Bookings" b WHERE b."TripId" = t."Id" AND b."Status" = 'Confirmed' AND b."PickupState" <> 'DroppedOff'), 0))::int AS "Seats", EXISTS (SELECT 1 FROM "Conversations" c WHERE c."TripId" = t."Id" AND NOT EXISTS (SELECT 1 FROM "UserBlocks" ub WHERE (ub."UserId" = {user} AND ub."TargetId" = c."PassengerId") OR (ub."TargetId" = {user} AND ub."UserId" = c."PassengerId"))) AS "CanMessage",
            (SELECT CASE WHEN COUNT(*) = 1 THEN (array_agg(c."Id"))[1] ELSE NULL::uuid END FROM "Conversations" c WHERE c."TripId" = t."Id" AND NOT EXISTS (SELECT 1 FROM "UserBlocks" ub WHERE (ub."UserId" = {user} AND ub."TargetId" = c."PassengerId") OR (ub."TargetId" = {user} AND ub."UserId" = c."PassengerId"))) AS "ConversationId"
        FROM "Trips" t JOIN "Locations" f ON f."Id" = t."FromLocationId" JOIN "Locations" d ON d."Id" = t."ToLocationId"
        WHERE t."DriverId" = {user}
        UNION ALL
        SELECT t."Id", b."Id", false, f."Name", d."Name", (CASE WHEN driver."DeletionRequestedAt" IS NOT NULL THEN 'Профіль недоступний' ELSE driver."DisplayName" END), t."DepartureAt",
            CASE WHEN t."Status" = 'Cancelled' THEN 'Cancelled' WHEN t."Status" = 'Completed' THEN 'Completed' WHEN b."Status" = 'Confirmed' AND b."PickupState" = 'DroppedOff' THEN 'Completed' WHEN t."Status" = 'InProgress' AND b."Status" = 'Confirmed' AND b."PickupState" <> 'DroppedOff' THEN 'InProgress' ELSE b."Status" END::text, b."Seats",
            NOT EXISTS (SELECT 1 FROM "UserBlocks" ub WHERE (ub."UserId" = {user} AND ub."TargetId" = t."DriverId") OR (ub."UserId" = t."DriverId" AND ub."TargetId" = {user})),
            (SELECT c."Id" FROM "Conversations" c WHERE c."TripId" = t."Id" AND c."PassengerId" = {user})
        FROM "Bookings" b JOIN "Trips" t ON t."Id" = b."TripId" JOIN "Users" driver ON driver."Id" = t."DriverId"
        JOIN "Locations" f ON f."Id" = t."FromLocationId" JOIN "Locations" d ON d."Id" = t."ToLocationId"
        WHERE b."PassengerId" = {user}
        """);
    private IQueryable<JourneyDto> Upcoming(Guid user) { var now = clock.GetUtcNow(); return JourneyRows(user).Where(x => x.Status == "InProgress" || (x.DepartureAt > now && (x.Status == "Published" || x.Status == "Confirmed"))); }
    public async Task<PageDto<JourneyDto>> Journeys(Guid user, string view, int page, CancellationToken ct)
    {
        MobilityRules.Page(page); var now = clock.GetUtcNow();
        var q = view switch { "upcoming" => JourneyRows(user).Where(x => x.Status == "InProgress" || (x.DepartureAt > now && (x.Status == "Published" || x.Status == "Confirmed" || x.Status == "Pending"))), "pending" => JourneyRows(user).Where(x => x.Status == "Pending" && x.DepartureAt > now),
            "history" => JourneyRows(user).Where(x => x.Status != "InProgress" && (x.DepartureAt <= now || x.Status == "Cancelled" || x.Status == "Rejected" || x.Status == "Completed")),
            _ => throw new OperationException(400, "Оберіть розділ поїздок.") };
        var total = await q.CountAsync(ct);
        var ordered = view == "history" ? q.OrderByDescending(x => x.DepartureAt) : q.OrderBy(x => x.DepartureAt);
        return new(await ordered.ThenBy(x => x.TripId).ThenBy(x => x.BookingId).Skip((page - 1) * 12).Take(12).ToListAsync(ct), page, 12, total);
    }
    public Task<JourneyDto?> NextTrip(Guid user, CancellationToken ct) => Upcoming(user).OrderBy(x => x.DepartureAt).ThenBy(x => x.TripId).ThenBy(x => x.BookingId).FirstOrDefaultAsync(ct);
}
