using Microsoft.EntityFrameworkCore;
using PoDorozi.Application;
using PoDorozi.Domain;
namespace PoDorozi.Infrastructure.Persistence;

public sealed record FeasiblePickup(double PickupProgress, double DropoffProgress, double PickupDistance, double DetourSeconds, DateTimeOffset PickupAt, DateTimeOffset DropoffAt);
public sealed class RoadFeasibility(AppDbContext db, IRoutingProvider provider, TimeProvider clock)
{
    public async Task<RoadPath> DistanceToPickup(GeoPoint from,GeoPoint pickup,CancellationToken ct)=>(await provider.Calculate([from,pickup],false,ct)).Routes[0];
    public async Task<FeasiblePickup> Check(Trip trip, GeoPoint pickup, GeoPoint dropoff, CancellationToken ct)
    {
        var plan=await db.RoutePlans.AsNoTracking().Include(p=>p.Waypoints).SingleOrDefaultAsync(p=>p.Id==trip.RoutePlanId,ct) ?? throw new OperationException(409,"У поїздки немає дорожнього маршруту.");
        var line=RouteStore.Geometry(plan); var p=RoadGeometry.Project(line,pickup); var d=RoadGeometry.Project(line,dropoff); double start=0; var departure=trip.DepartureAt;
        GeoPoint origin=line[0];
        if(trip.Status==TripStatus.InProgress) {
            var live=await db.TripPositions.AsNoTracking().SingleOrDefaultAsync(l=>l.TripId==trip.Id,ct);
            if(trip.StartedAt<clock.GetUtcNow().AddHours(-12) || !trip.AllowJoiningInProgress || !trip.LocationSharingEnabled || live==null || live.ReceivedAt<clock.GetUtcNow().AddSeconds(-20) || live.RecordedAt<clock.GetUtcNow().AddSeconds(-20) || !live.OnRoute) throw new OperationException(409,"Для підбору потрібна позиція на маршруті, оновлена не більше 20 секунд тому.");
            start=live.ProgressMeters; origin=new(live.Latitude,live.Longitude);departure=clock.GetUtcNow();
        } else if(trip.Status!=TripStatus.Published || trip.DepartureAt<=clock.GetUtcNow()) throw new OperationException(409,"Поїздка недоступна.");
        if(trip.Status==TripStatus.InProgress && p.ProgressMeters<start+100) throw new OperationException(409,"Водій уже проїхав цю посадку або вона надто близько. Оберіть точку далі попереду.");
        if(p.DistanceMeters>2000 || d.DistanceMeters>2000 || d.ProgressMeters<p.ProgressMeters+100) throw new OperationException(422,"Посадка має бути попереду, а висадка — далі в напрямку водія.");
        var stops=new List<(double Progress,GeoPoint Point,string Kind)> { (start,origin,"start") };
        var step=Math.Max(1000,RoadGeometry.Length(line)/35); double covered=0;double last=start;
        for(var i=1;i<line.Length-1;i++) { covered+=RoadGeometry.Distance(line[i-1],line[i]);if(covered>start && covered-last>=step) { stops.Add((covered,line[i],"via"));last=covered; } }
        foreach(var w in plan.Waypoints.Skip(1).SkipLast(1)) { var point=new GeoPoint(w.Latitude,w.Longitude);var at=RoadGeometry.Project(line,point);if(at.ProgressMeters>start) stops.Add((at.ProgressMeters,point,"via")); }
        stops.Add((RoadGeometry.Length(line),line[^1],"end"));stops=stops.OrderBy(s=>s.Progress).ToList();
        var baseline=(await provider.Calculate(stops.Select(s=>s.Point).ToArray(),false,ct)).Routes[0];
        var booked=await db.Bookings.AsNoTracking().Where(b=>b.TripId==trip.Id && b.Status==BookingStatus.Confirmed && b.PickupState!="DroppedOff").ToListAsync(ct);
        foreach(var b in booked) {
            if(b.PickupState=="Waiting" && b.PickupLatitude!=null && b.PickupProgressMeters>start) stops.Add((b.PickupProgressMeters.Value,new(b.PickupLatitude.Value,b.PickupLongitude!.Value),"existing"));
            if(b.DropoffLatitude!=null && b.DropoffProgressMeters>start) stops.Add((b.DropoffProgressMeters.Value,new(b.DropoffLatitude.Value,b.DropoffLongitude!.Value),"existing"));
        }
        if(stops.Count>65) throw new OperationException(409,"Забагато погоджених зупинок для нового підбору.");
        stops.Add((p.ProgressMeters,pickup,"pickup"));stops.Add((d.ProgressMeters,dropoff,"dropoff"));stops=stops.OrderBy(s=>s.Progress).ToList();
        var via=(await provider.Calculate(stops.Select(s=>s.Point).ToArray(),false,ct)).Routes[0];
        var detour=Math.Max(0,via.Seconds-baseline.Seconds);
        if(trip.Status==TripStatus.InProgress) {
            var current=await db.TripPositions.AsNoTracking().SingleAsync(l=>l.TripId==trip.Id,ct);
            // A recent fix still has uncertainty: reserve a forward buffer for its
            // age and routing latency, rather than offering a pickup already passed.
            var age=Math.Max(0,(clock.GetUtcNow()-current.RecordedAt).TotalSeconds);
            if(age>20 || p.ProgressMeters<current.ProgressMeters+Math.Max(100,age*40+current.AccuracyMeters*2)) throw new OperationException(409,"Посадка вже надто близько або позиція застаріла. Оберіть точку далі попереду.");
        }
        if(detour>plan.MaxDetourMinutes*60) throw new OperationException(422,"Дорожній об’їзд перевищує ліміт водія.");
        var pickupIndex=stops.FindIndex(s=>s.Kind=="pickup");
        var dropoffIndex=stops.FindIndex(s=>s.Kind=="dropoff");
        var pickupAt=departure.AddSeconds(via.Legs.Take(pickupIndex).Sum(l=>l.Seconds));var dropoffAt=departure.AddSeconds(via.Legs.Take(dropoffIndex).Sum(l=>l.Seconds));
        if(dropoffAt<=pickupAt) throw new OperationException(422,"Дорожні точки посадки й висадки збігаються. Уточніть маршрут.");
        return new(p.ProgressMeters,d.ProgressMeters,p.DistanceMeters,detour,pickupAt,dropoffAt);
    }
}
