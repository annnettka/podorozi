using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PoDorozi.Application;
using PoDorozi.Domain;
namespace PoDorozi.Infrastructure.Persistence;

public sealed class RoadTrips(AppDbContext db, IRoutingProvider provider, ITripRepository trips, RoadFeasibility feasibility, TimeProvider clock, IConfiguration config) : IRoadTrips
{
    public RoutingCapabilities Capabilities => provider.Capabilities;
    public async Task<IReadOnlyList<RoutePlanDto>> Calculate(Guid user, CalculateRouteInput input, CancellationToken ct)
    {
        if (input.Waypoints==null || input.Waypoints.Count is < 2 or > 10 || input.MaxDetourMinutes is < 0 or > 30) throw new OperationException(400,"Оберіть 2–10 точок і об’їзд від 0 до 30 хв.");
        foreach(var w in input.Waypoints) { if(w?.Point==null) throw new OperationException(400,"Для кожної зупинки потрібна точка.");w.Point.ToDomain().Validate("waypoints"); if(string.IsNullOrWhiteSpace(w.Label) || w.Label.Trim().Length > 120) throw new OperationException(400,"Назвіть кожну точку (до 120 символів)."); }
        if(input.Waypoints.Zip(input.Waypoints.Skip(1)).Any(p => RoadGeometry.Distance(p.First.Point.ToDomain(),p.Second.Point.ToDomain()) < 20)) throw new OperationException(400,"Сусідні точки надто близько одна до одної.");
        if(!await db.Users.AnyAsync(u=>u.Id==user && !u.IsDeleted && u.DeletionRequestedAt==null,ct)) throw new OperationException(403,"Розрахунок недоступний для цього акаунта.");
        var response = await provider.Calculate(input.Waypoints.Select(w => w.Point.ToDomain()).ToArray(),true,ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct); await AccountGuard.Lock(db,[user],false,ct);
        // Keep only the latest private quote batch per account; never let abandoned
        // route drafts accumulate on the 50 GB VPS. Published plans are untouched.
        await db.RoutePlans.Where(p=>p.OwnerId==user && p.ExpiresAt!=null && !db.Trips.Any(t=>t.RoutePlanId==p.Id)).ExecuteDeleteAsync(ct);
        var result = new List<RoutePlanDto>();
        foreach(var road in response.Routes) {
            var plan = new RoutePlan { OwnerId=user, Provider=response.Provider, GeometryJson=JsonSerializer.Serialize(new { type="LineString",coordinates=road.Geometry.Select(p=>new[]{p.Longitude,p.Latitude}) }), DistanceMeters=road.Meters,DurationSeconds=road.Seconds,MaxDetourMinutes=input.MaxDetourMinutes,CreatedAt=clock.GetUtcNow(),ExpiresAt=clock.GetUtcNow().AddMinutes(30) };
            plan.Waypoints=input.Waypoints.Select((w,i)=>new RouteWaypoint { RoutePlanId=plan.Id,Order=i,Label=w.Label.Trim(),Latitude=w.Point.Latitude,Longitude=w.Point.Longitude,LegSeconds=i==0?0:road.Legs[i-1].Seconds }).ToList();
            // Small segment boxes keep the GiST filter selective on a small VPS.
            for(var i=0;i<road.Geometry.Count-1;i+=16) {
                var chunk=road.Geometry.Skip(i).Take(17).ToArray();
                plan.Segments.Add(new(){ RoutePlanId=plan.Id,Order=i/16,MinLatitude=chunk.Min(p=>p.Latitude),MaxLatitude=chunk.Max(p=>p.Latitude),MinLongitude=chunk.Min(p=>p.Longitude),MaxLongitude=chunk.Max(p=>p.Longitude) });
            }
            db.RoutePlans.Add(plan); result.Add(RouteStore.Dto(plan));
        }
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return result;
    }
    public async Task<RoutePlanDto?> Route(Guid trip, Guid? viewer, CancellationToken ct)
    {
        var t=await db.Trips.AsNoTracking().Include(t=>t.Driver).SingleOrDefaultAsync(t=>t.Id==trip,ct) ?? throw new OperationException(404,"Поїздку не знайдено.");
        var related=viewer!=null && (t.DriverId==viewer || await db.Bookings.AnyAsync(b=>b.TripId==trip && b.PassengerId==viewer,ct) || await db.TripOffers.AnyAsync(o=>o.TripId==trip && o.RideRequest.PassengerId==viewer,ct));
        if((t.Driver.IsDeleted || t.Driver.DeletionRequestedAt!=null) && !related) throw new OperationException(404,"Поїздку не знайдено.");
        var p=await db.RoutePlans.AsNoTracking().Include(p=>p.Waypoints).SingleOrDefaultAsync(p=>p.Id==t.RoutePlanId,ct); return p==null?null:RouteStore.Dto(p);
    }
    public async Task Replace(Guid user, Guid trip, ReplaceRouteInput input, CancellationToken ct)
    {
        await using var tx=await db.Database.BeginTransactionAsync(ct); await AccountGuard.Lock(db,[user],false,ct);
        var t=await db.Trips.FromSqlInterpolated($"SELECT * FROM \"Trips\" WHERE \"Id\"={trip} FOR UPDATE").SingleOrDefaultAsync(ct) ?? throw new OperationException(404,"Поїздку не знайдено.");
        if(t.DriverId!=user) throw new OperationException(403,"Лише водій може змінити маршрут.");
        if(t.Status!=TripStatus.Published || t.DepartureAt<=clock.GetUtcNow() || await db.Bookings.AnyAsync(b=>b.TripId==trip,ct) || await db.TripOffers.AnyAsync(o=>o.TripId==trip,ct) || await db.Conversations.AnyAsync(c=>c.TripId==trip,ct)) throw new OperationException(409,"Маршрут змінюється лише до старту та до появи бронювань, пропозицій чи розмов. Інакше скасуйте поїздку й погодьте нову.");
        await RouteStore.Attach(db,t,input.RoutePlanId,clock.GetUtcNow(),ct); var previous=t.RoutePlanId; t.SetRoute(input.RoutePlanId,input.AllowJoiningInProgress);
        await db.SaveChangesAsync(ct); if(previous!=null && previous!=input.RoutePlanId) await db.RoutePlans.Where(p=>p.Id==previous).ExecuteDeleteAsync(ct); await tx.CommitAsync(ct);
    }
    public async Task<RouteMatchesDto> Match(Guid user, RouteMatchInput input, CancellationToken ct)
    {
        if(input.Pickup==null || input.Dropoff==null) throw new OperationException(400,"Потрібні точки посадки й висадки.");
        input.Pickup.ToDomain().Validate("pickup"); input.Dropoff.ToDomain().Validate("dropoff"); var now=clock.GetUtcNow();
        if(input.Seats is <1 or >8 || input.MaxDetourMinutes is <0 or >30 || input.TimeToleranceMinutes is <5 or >60 || input.PickupAt<now.AddMinutes(-5) || input.PickupAt>now.AddDays(90) || input.ArriveBy<input.PickupAt) throw new OperationException(400,"Перевірте час, місця й допустимий об’їзд.");
        if(!provider.Capabilities.Configured) throw new OperationException(503,"Пошук по дорозі недоступний без маршрутизатора. Оберіть район або «Усі».");
        var limit=Math.Clamp(config.GetValue("Routing:MatchingCandidateLimit",3),1,10); var px=input.Pickup.Longitude;var py=input.Pickup.Latitude;var dx=input.Dropoff.Longitude;var dy=input.Dropoff.Latitude;
        // 2 km envelope in Lviv. Boxes are only candidates, never proof of access.
        var candidates=await db.Trips.FromSqlInterpolated($"""
            SELECT t.* FROM "Trips" t JOIN "Users" u ON u."Id"=t."DriverId"
            WHERE t."DriverId" <> {user} AND u."DeletionRequestedAt" IS NULL AND NOT u."IsDeleted"
              AND ((t."Status"='Published' AND t."DepartureAt">{now}) OR t."Status"='InProgress')
              AND t."RoutePlanId" IN (SELECT a."RoutePlanId" FROM "RouteSegments" a JOIN "RouteSegments" b ON b."RoutePlanId"=a."RoutePlanId"
                WHERE a."Bounds" && box(point({px-0.028},{py-0.018}),point({px+0.028},{py+0.018}))
                AND b."Bounds" && box(point({dx-0.028},{dy-0.018}),point({dx+0.028},{dy+0.018})))
              AND t."Seats"-COALESCE((SELECT SUM(b."Seats") FROM "Bookings" b WHERE b."TripId"=t."Id" AND b."Status"='Confirmed' AND b."PickupState"<>'DroppedOff'),0)>={input.Seats}
              AND NOT EXISTS(SELECT 1 FROM "UserBlocks" b WHERE (b."UserId"={user} AND b."TargetId"=t."DriverId") OR (b."TargetId"={user} AND b."UserId"=t."DriverId"))
            ORDER BY ABS(EXTRACT(EPOCH FROM (t."DepartureAt"-{input.PickupAt.ToUniversalTime()}))),t."Id" LIMIT {limit+1}
            """).AsNoTracking().ToListAsync(ct);
        var results=new List<RouteMatchDto>();
        using var budget=CancellationTokenSource.CreateLinkedTokenSource(ct); budget.CancelAfter(TimeSpan.FromSeconds(15));
        try {
            foreach(var t in candidates.Take(limit)) {
                try {
                    var f=await feasibility.Check(t,input.Pickup.ToDomain(),input.Dropoff.ToDomain(),budget.Token);
                    if(f.DetourSeconds>input.MaxDetourMinutes*60 || Math.Abs((f.PickupAt-input.PickupAt).TotalMinutes)>input.TimeToleranceMinutes || f.DropoffAt>input.ArriveBy) continue;
                    results.Add(new((await trips.Find(t.Id,budget.Token))!,f.PickupDistance,f.DetourSeconds,f.PickupAt,$"Проїжджає неподалік · орієнтовний об’їзд: {Math.Ceiling(f.DetourSeconds/60)} хв",f.DropoffAt));
                } catch(OperationException e) when(e.Status is 409 or 422) { /* Valid negative feasibility, not provider failure. */ }
            }
        } catch(OperationCanceledException) when(!ct.IsCancellationRequested) { throw new OperationException(503,"Розрахунок не завершено вчасно. Спробуйте пошук за районами."); }
        return new(results.OrderBy(r=>r.DetourSeconds+r.PickupDistanceMeters/5+Math.Abs((r.EstimatedPickupAt-input.PickupAt).TotalSeconds)/4).ToArray(),candidates.Count>limit,"Час розрахований за дорожньою мережею без поточного трафіку; це оцінка, а не обіцянка прибуття.");
    }
}
