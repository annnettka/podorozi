using Microsoft.EntityFrameworkCore;
using PoDorozi.Application;
using PoDorozi.Domain;
namespace PoDorozi.Infrastructure.Persistence;

public sealed class ActiveTrips(AppDbContext db, IBookingService bookings, RoadFeasibility roads, TimeProvider clock) : IActiveTrips
{
    private DateTimeOffset Now=>clock.GetUtcNow();
    private Task<Trip?> Locked(Guid id,CancellationToken ct)=>db.Trips.FromSqlInterpolated($"SELECT * FROM \"Trips\" WHERE \"Id\"={id} FOR UPDATE").SingleOrDefaultAsync(ct);
    public async Task<ActiveTripDto> View(Guid user,Guid trip,CancellationToken ct)
    {
        var t=await db.Trips.AsNoTracking().Include(t=>t.Driver).SingleOrDefaultAsync(t=>t.Id==trip,ct)??throw new OperationException(404,"Поїздку не знайдено.");
        var own=t.DriverId==user; var members=await db.Bookings.AsNoTracking().Include(b=>b.Passenger).Where(b=>b.TripId==trip && (b.PassengerId==user || b.Status==BookingStatus.Pending || (b.Status==BookingStatus.Confirmed && b.PickupState!="DroppedOff"))).ToListAsync(ct);
        var me=members.SingleOrDefault(b=>b.PassengerId==user);
        if((t.Driver.DeletionRequestedAt!=null || t.Driver.IsDeleted) && !own && me==null) throw new OperationException(404,"Поїздку не знайдено.");
        var position=await db.TripPositions.AsNoTracking().SingleOrDefaultAsync(p=>p.TripId==trip,ct);
        var fresh=t.Status==TripStatus.InProgress && t.LocationSharingEnabled && position!=null && position.ReceivedAt>Now.AddSeconds(-90) && position.RecordedAt>Now.AddSeconds(-90);
        var blocked=await db.UserBlocks.AnyAsync(b=>(b.UserId==user && b.TargetId==t.DriverId)||(b.TargetId==user && b.UserId==t.DriverId),ct);
        var allowed=own || (!blocked && me?.Status==BookingStatus.Confirmed && me.PickupState!="DroppedOff");
        var distance=await db.RoutePlans.Where(p=>p.Id==t.RoutePlanId).Select(p=>(double?)p.DistanceMeters).SingleOrDefaultAsync(ct);
        var seats=t.Seats-members.Where(b=>b.Status==BookingStatus.Confirmed && b.PickupState!="DroppedOff").Sum(b=>b.Seats);
        var pickups=members.Where(b=>(own || b.PassengerId==user) && (b.Status==BookingStatus.Pending || b.Status==BookingStatus.Confirmed)).Select(b=>new PickupDto(b.Id,b.Passenger.DeletionRequestedAt!=null?"Профіль недоступний":b.Passenger.DisplayName,b.Seats,b.Status.ToString(),b.PickupState,
            b.PickupLatitude==null?null:new(b.PickupLatitude.Value,b.PickupLongitude!.Value),b.DropoffLatitude==null?null:new(b.DropoffLatitude.Value,b.DropoffLongitude!.Value))).ToArray();
        var navigation=new List<(double Progress,WaypointInput Stop)>();
        if(own) {
            var plan=await db.RoutePlans.Include(p=>p.Waypoints).AsNoTracking().SingleOrDefaultAsync(p=>p.Id==t.RoutePlanId,ct);
            if(plan!=null) {
                var line=RouteStore.Geometry(plan);var progress=fresh?position!.ProgressMeters:0;
                foreach(var w in plan.Waypoints.Where(w=>w.Order>0)) {var at=RoadGeometry.Project(line,new(w.Latitude,w.Longitude)).ProgressMeters;if(at>=progress) navigation.Add((at,new(w.Label,new(w.Latitude,w.Longitude))));}
                foreach(var b in members.Where(b=>b.Status==BookingStatus.Confirmed && b.PickupState!="DroppedOff")) {
                    if(b.PickupState=="Waiting" && b.PickupLatitude!=null && b.PickupProgressMeters>=progress) navigation.Add((b.PickupProgressMeters.Value,new("Погоджена посадка",new(b.PickupLatitude.Value,b.PickupLongitude!.Value))));
                    if(b.DropoffLatitude!=null && b.DropoffProgressMeters>=progress) navigation.Add((b.DropoffProgressMeters.Value,new("Погоджена висадка",new(b.DropoffLatitude.Value,b.DropoffLongitude!.Value))));
                }
            }
        }
        return new(t.Status.ToString(),own,t.LocationSharingEnabled,!fresh,fresh&&allowed?new(new(position!.Latitude,position.Longitude),position.AccuracyMeters,position.RecordedAt,position.OnRoute):null,
            fresh && position!.OnRoute && distance>0?(int)(Math.Clamp(position.ProgressMeters/distance.Value,0,1)*20)*5:null,seats,pickups,
            !own && me==null && !blocked && fresh && position!.ReceivedAt>Now.AddSeconds(-20) && position.RecordedAt>Now.AddSeconds(-20) && position.OnRoute && t.AllowJoiningInProgress && seats>0,t.StartedAt,
            "Геолокація працює лише у відкритому застосунку. У фоні, після блокування телефона або без мережі позиція може застаріти. Час прибуття не гарантований.",navigation.OrderBy(n=>n.Progress).Select(n=>n.Stop).DistinctBy(n=>(n.Point.Latitude,n.Point.Longitude)).ToArray());
    }
    public async Task Transition(Guid user,Guid trip,string action,CancellationToken ct)
    {
        if(action=="cancel") { await bookings.CancelTrip(user,trip,ct);return; }
        if(action is not ("start" or "complete")) throw new OperationException(400,"Невідома дія поїздки.");
        await using var tx=await db.Database.BeginTransactionAsync(ct);await AccountGuard.Lock(db,[user],action!="start",ct);
        var t=await Locked(trip,ct)??throw new OperationException(404,"Поїздку не знайдено.");if(t.DriverId!=user) throw new OperationException(403,"Дія доступна лише водію.");
        var rows=await db.Bookings.Where(b=>b.TripId==trip && (b.Status==BookingStatus.Pending || b.Status==BookingStatus.Confirmed)).ToListAsync(ct);
        if(action=="start") {
            if(t.Status==TripStatus.InProgress) return;
            if(rows.Any(b=>b.Status==BookingStatus.Pending)) throw new OperationException(409,"Перед стартом підтвердьте або відхиліть попередні запити на місця.");
            t.Start(Now);
            var route=await db.RoutePlans.Include(p=>p.Waypoints).SingleAsync(p=>p.Id==t.RoutePlanId,ct);var points=route.Waypoints.OrderBy(w=>w.Order).ToArray();
            foreach(var b in rows) {
                b.PickupLatitude??=points[0].Latitude;b.PickupLongitude??=points[0].Longitude;b.DropoffLatitude??=points[^1].Latitude;b.DropoffLongitude??=points[^1].Longitude;
                b.PickupProgressMeters??=0;b.DropoffProgressMeters??=RoadGeometry.Length(RouteStore.Geometry(route));
                await NotifyOnce(db,b.PassengerId,"Поїздка розпочалася. Перевірте погоджене місце посадки.",$"booking_{b.Id}",$"started:{trip}",Now,ct);
            }
        } else {
            if(t.Status==TripStatus.Completed) return;t.Finish(Now);
            foreach(var b in rows) {
                if(b.Status==BookingStatus.Pending || b.PickupState=="Waiting") b.Status=BookingStatus.Cancelled; else b.PickupState="DroppedOff";
                b.UpdatedAt=Now; await NotifyOnce(db,b.PassengerId,b.Status==BookingStatus.Cancelled?"Поїздку завершено. Невикористане бронювання скасовано.":"Поїздку завершено. Дякуємо за спільну дорогу.",$"booking_{b.Id}",$"completed:{trip}",Now,ct);
                BookingService.ClearPickup(b);
            }
            await db.TripPositions.Where(p=>p.TripId==trip).ExecuteDeleteAsync(ct);
            await db.TripOffers.Where(o=>o.TripId==trip && o.Status==OfferStatus.Pending).ExecuteUpdateAsync(s=>s.SetProperty(o=>o.Status,OfferStatus.Cancelled).SetProperty(o=>o.UpdatedAt,Now),ct);
        }
        await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);
    }
    public async Task Share(Guid user,Guid trip,SharingInput input,CancellationToken ct)
    {
        if(input.Enabled && !input.Confirmed) throw new OperationException(400,"Потрібна явна згода на геолокацію для цієї поїздки.");
        await using var tx=await db.Database.BeginTransactionAsync(ct);await AccountGuard.Lock(db,[user],true,ct);
        var t=await Locked(trip,ct)??throw new OperationException(404,"Поїздку не знайдено.");if(t.DriverId!=user) throw new OperationException(403,"Геолокацією керує лише водій.");
        if(!input.Enabled && t.Status!=TripStatus.InProgress) { await db.TripPositions.Where(p=>p.TripId==trip).ExecuteDeleteAsync(ct);await tx.CommitAsync(ct);return; }
        var changed=t.LocationSharingEnabled!=input.Enabled;t.ShareLocation(input.Enabled);
        if(!input.Enabled) {
            await db.TripPositions.Where(p=>p.TripId==trip).ExecuteDeleteAsync(ct);
            if(changed) foreach(var b in await db.Bookings.Where(b=>b.TripId==trip && b.Status==BookingStatus.Confirmed && b.PickupState!="DroppedOff").ToListAsync(ct))
                // One notice per trip avoids repeated visibility changes spamming passengers.
                await NotifyOnce(db,b.PassengerId,"Водій призупинив геолокацію. Актуальна позиція тимчасово недоступна.",$"booking_{b.Id}",$"location-paused:{trip}",Now,ct);
        }
        await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);
    }
    public async Task UpdateLocation(Guid user,Guid trip,LocationUpdateInput input,CancellationToken ct)
    {
        if(input.Point==null) throw new OperationException(400,"Потрібна GPS-точка.");
        if(!double.IsFinite(input.Point.Latitude)||!double.IsFinite(input.Point.Longitude)||input.Point.Latitude is <49.40 or >50.30||input.Point.Longitude is <23.35 or >24.60) throw new OperationException(422,"GPS-позиція поза підтримуваним регіоном Львова з буфером.");
        if(!double.IsFinite(input.AccuracyMeters) || input.AccuracyMeters is <0 or >80 || input.RecordedAt<Now.AddSeconds(-30) || input.RecordedAt>Now.AddSeconds(5)) throw new OperationException(422,"Потрібна свіжа GPS-позиція з точністю до 80 м.");
        await using var tx=await db.Database.BeginTransactionAsync(ct);await AccountGuard.Lock(db,[user],true,ct);
        var t=await Locked(trip,ct)??throw new OperationException(404,"Поїздку не знайдено.");if(t.DriverId!=user) throw new OperationException(403,"Лише водій може надсилати свою позицію.");
        if(t.Status!=TripStatus.InProgress || !t.LocationSharingEnabled) throw new OperationException(409,"Передавання геолокації вимкнено.");
        var p=await db.TripPositions.SingleOrDefaultAsync(p=>p.TripId==trip,ct);
        if(p!=null && p.ReceivedAt>Now.AddSeconds(-5)) throw new OperationException(429,"Оновлюйте позицію не частіше ніж раз на 5 секунд.");
        if(p!=null && input.RecordedAt<=p.RecordedAt) throw new OperationException(422,"Застаріле GPS-оновлення.");
        if(p!=null && p.ReceivedAt>Now.AddSeconds(-90) && RoadGeometry.Distance(new(p.Latitude,p.Longitude),input.Point.ToDomain())>Math.Max(200,(input.RecordedAt-p.RecordedAt).TotalSeconds*60+input.AccuracyMeters)) throw new OperationException(422,"GPS-позиція змінилася надто різко. Очікуємо точнішого сигналу.");
        var route=await db.RoutePlans.SingleAsync(r=>r.Id==t.RoutePlanId,ct);var projection=RoadGeometry.Project(RouteStore.Geometry(route),input.Point.ToDomain(),Math.Max(0,(p?.ProgressMeters??0)-100));
        var onRoute=projection.DistanceMeters<=Math.Max(60,input.AccuracyMeters*2);
        p??=new(){TripId=trip};p.Latitude=input.Point.Latitude;p.Longitude=input.Point.Longitude;p.AccuracyMeters=input.AccuracyMeters;p.ProgressMeters=onRoute?Math.Max(p.ProgressMeters,projection.ProgressMeters):p.ProgressMeters;p.OnRoute=onRoute;p.RecordedAt=input.RecordedAt.ToUniversalTime();p.ReceivedAt=Now;
        if(db.Entry(p).State==EntityState.Detached) db.TripPositions.Add(p);
        // Never derive an approach ETA from straight-line GPS distance. Road-confirm
        // only a small, opted-in set near the current route progress.
        if(onRoute) foreach(var b in await db.Bookings.Where(b=>b.TripId==trip && b.Status==BookingStatus.Confirmed && b.PickupState=="Waiting" && b.ApproachAlerts && b.PickupProgressMeters>p.ProgressMeters && b.PickupProgressMeters<p.ProgressMeters+1000).Take(3).ToListAsync(ct)) {
            var key=$"approach:{b.Id}";
            if(b.PickupLatitude==null || await db.Notifications.AnyAsync(n=>n.UserId==b.PassengerId && n.DedupKey==key,ct)) continue;
            try { var distance=await roads.DistanceToPickup(input.Point.ToDomain(),new(b.PickupLatitude.Value,b.PickupLongitude!.Value),ct);
                if(distance.Meters<=1500 && distance.Seconds<=300) await NotifyOnce(db,b.PassengerId,"Водій наближається до погодженого місця посадки. Перевірте свіжу позицію в застосунку.",$"booking_{b.Id}",key,Now,ct);
            } catch(OperationException e) when(e.Status is 422 or 503) { /* No fabricated proximity alert. */ }
        }
        await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);
    }
    public async Task<BookingDto> Join(Guid user,Guid trip,JoinTripInput input,CancellationToken ct,bool activeOnly=true)
    {
        if(input.Pickup==null || input.Dropoff==null) throw new OperationException(400,"Потрібні точки посадки й висадки.");
        input.Pickup.ToDomain().Validate("pickup");input.Dropoff.ToDomain().Validate("dropoff");var message=MobilityRules.Text(input.Message,500);
        if(!input.SafePickupConfirmed || input.Seats is <1 or >8 || input.SubmissionKey==Guid.Empty) throw new OperationException(400,"Підтвердьте безпечне місце посадки та кількість місць.");
        var reference=await db.Trips.AsNoTracking().SingleOrDefaultAsync(t=>t.Id==trip,ct)??throw new OperationException(404,"Поїздку не знайдено.");
        await using var tx=await db.Database.BeginTransactionAsync(ct);await AccountGuard.Lock(db,[user,reference.DriverId],false,ct);
        var t=(await Locked(trip,ct))!;
        if(t.DriverId==user) throw new OperationException(400,"Водій не бронює власну поїздку.");
        await MobilityRules.Unblocked(db,user,t.DriverId,ct);
        var previous=await db.Bookings.SingleOrDefaultAsync(b=>b.PassengerId==user && (b.SubmissionKey==input.SubmissionKey || b.TripId==trip),ct);
        if(previous!=null) {
            if(previous.SubmissionKey!=input.SubmissionKey || previous.TripId!=trip || previous.Seats!=input.Seats || previous.Message!=message || previous.PickupLatitude!=input.Pickup.Latitude || previous.PickupLongitude!=input.Pickup.Longitude || previous.DropoffLatitude!=input.Dropoff.Latitude || previous.DropoffLongitude!=input.Dropoff.Longitude) throw new OperationException(409,"Бронювання вже існує з іншими параметрами.");
            return await bookings.Find(user,previous.Id,ct);
        }
        if(activeOnly && t.Status!=TripStatus.InProgress) throw new OperationException(409,"Приєднатися під час руху можна лише до розпочатої поїздки.");
        var used=await db.Bookings.Where(b=>b.TripId==trip && b.Status==BookingStatus.Confirmed && b.PickupState!="DroppedOff").SumAsync(b=>(int?)b.Seats,ct)??0;
        if(input.Seats>t.Seats-used) throw new OperationException(409,"Недостатньо вільних місць.");
        if(await db.Bookings.CountAsync(b=>b.TripId==trip && b.Status==BookingStatus.Pending,ct)>=20) throw new OperationException(409,"У водія вже багато нерозглянутих запитів. Спробуйте іншу поїздку.");
        // Trip lock keeps route, seats and progress stable while the bounded routing
        // request runs. Driver reviews this only after stopping, not in a modal prompt.
        var f=await roads.Check(t,input.Pickup.ToDomain(),input.Dropoff.ToDomain(),ct);
        var b=new Booking { TripId=trip,PassengerId=user,Seats=input.Seats,Message=message,SubmissionKey=input.SubmissionKey,CreatedAt=Now,UpdatedAt=Now,
            PickupLatitude=input.Pickup.Latitude,PickupLongitude=input.Pickup.Longitude,DropoffLatitude=input.Dropoff.Latitude,DropoffLongitude=input.Dropoff.Longitude,
            PickupProgressMeters=f.PickupProgress,DropoffProgressMeters=f.DropoffProgress,DetourSeconds=f.DetourSeconds,ApproachAlerts=input.ApproachAlerts };
        db.Bookings.Add(b);MobilityRules.Notify(db,t.DriverId,"Новий запит на посадку. Зупиніться у безпечному місці перед переглядом.",$"booking_{b.Id}",Now);
        await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return await bookings.Find(user,b.Id,ct);
    }
    public async Task Pickup(Guid user,Guid trip,Guid booking,string action,CancellationToken ct)
    {
        await using var tx=await db.Database.BeginTransactionAsync(ct);await AccountGuard.Lock(db,[user],true,ct);var t=await Locked(trip,ct)??throw new OperationException(404,"Поїздку не знайдено.");
        if(t.DriverId!=user) throw new OperationException(403,"Лише водій відмічає посадку й висадку.");if(t.Status!=TripStatus.InProgress) throw new OperationException(409,"Поїздка не в русі.");
        var b=await db.Bookings.SingleOrDefaultAsync(b=>b.Id==booking && b.TripId==trip && b.Status==BookingStatus.Confirmed,ct)??throw new OperationException(404,"Підтверджене бронювання не знайдено.");
        var next=action switch {"picked-up"=>"PickedUp","dropped-off"=>"DroppedOff",_=>throw new OperationException(400,"Невідома дія посадки.")};
        if(b.PickupState==next) return;if((next=="PickedUp" && b.PickupState!="Waiting") || (next=="DroppedOff" && b.PickupState!="PickedUp")) throw new OperationException(409,"Неприпустимий перехід посадки.");
        b.PickupState=next;b.UpdatedAt=Now;if(next=="DroppedOff") BookingService.ClearPickup(b);await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);
    }
    internal static async Task NotifyOnce(AppDbContext db,Guid user,string text,string target,string key,DateTimeOffset now,CancellationToken ct)
    {
        if(await db.Notifications.AnyAsync(n=>n.UserId==user && n.DedupKey==key,ct)) return;
        var n=new Notification {UserId=user,Text=text,Target=target,DedupKey=key,CreatedAt=now};db.Notifications.Add(n);db.NotificationOutbox.Add(new(){Notification=n,AvailableAt=now});
    }
}
