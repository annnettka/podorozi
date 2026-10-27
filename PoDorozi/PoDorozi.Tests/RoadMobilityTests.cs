using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PoDorozi.Application;
using PoDorozi.Domain;
using PoDorozi.Infrastructure.Routing;
using PoDorozi.Infrastructure.Persistence;
using Xunit;
namespace PoDorozi.Tests;

public sealed class OsrmAdapterTests
{
    private sealed class Handler(string json,HttpStatusCode status=HttpStatusCode.OK):HttpMessageHandler
    {
        public Uri? Requested;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct) { Requested=request.RequestUri;return Task.FromResult(new HttpResponseMessage(status){Content=new StringContent(json,Encoding.UTF8,"application/json")}); }
    }
    private static IConfiguration Config(string? url)=>new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> { ["Routing:Osrm:BaseUrl"]=url }).Build();
    [Fact] public async Task Missing_provider_and_public_demo_are_unavailable_without_synthetic_geometry()
    {
        foreach(var url in new string?[]{null,"https://router.project-osrm.org","https://routing.openstreetmap.de","http://untrusted.example"}) {
            var h=new Handler("{}");var p=new OsrmRoutingProvider(new HttpClient(h),Config(url),new());Assert.False(p.Capabilities.Configured);
            Assert.Equal(503,(await Assert.ThrowsAsync<OperationException>(()=>p.Calculate([new(49.84,24.03),new(49.8,24.06)],false,default))).Status);Assert.Null(h.Requested);
        }
    }
    [Theory][InlineData("{}",503)][InlineData("{\"code\":\"NoRoute\"}",422)][InlineData("not json",503)][InlineData("{\"code\":\"Ok\",\"waypoints\":[{\"location\":[24.03]}]}",503)]
    public async Task Provider_protocol_failure_never_returns_a_route(string json,int status)
    {
        var p=new OsrmRoutingProvider(new HttpClient(new Handler(json)),Config("http://127.0.0.1:6000"),new());
        Assert.Equal(status,(await Assert.ThrowsAsync<OperationException>(()=>p.Calculate([new(49.84,24.03),new(49.8,24.06)],false,default))).Status);
    }
    [Fact] public async Task Adapter_preserves_longitude_latitude_order_legs_and_alternatives()
    {
        const string json="""{"code":"Ok","waypoints":[{"location":[24.03,49.84]},{"location":[24.06,49.8]}],"routes":[{"distance":6200,"duration":800,"legs":[{"distance":6200,"duration":800}],"geometry":{"type":"LineString","coordinates":[[24.03,49.84],[24.035,49.82],[24.06,49.8]]}}]}""";
        var h=new Handler(json);var p=new OsrmRoutingProvider(new HttpClient(h),Config("http://127.0.0.1:6000"),new());var response=await p.Calculate([new(49.84,24.03),new(49.8,24.06)],true,default);
        Assert.Equal(3,response.Routes[0].Geometry.Count);Assert.Equal(800,response.Routes[0].Seconds);Assert.Contains("24.0300000,49.8400000;24.0600000,49.8000000",h.Requested!.AbsoluteUri);Assert.Contains("alternatives=true",h.Requested.Query);
    }
}
[Collection("postgres")]
public sealed class RoadMobilityTests(PostgresFixture fixture):IDisposable
{
    private static long sequence=210000;
    private readonly TestClock clock=new();private readonly RoadGateway gateway=new();private WebApplicationFactory<Program>? app;
    private WebApplicationFactory<Program> App=>app??=fixture.Factory.WithWebHostBuilder(b=>b.ConfigureServices(s=> {s.RemoveAll<TimeProvider>();s.AddSingleton<TimeProvider>(clock);s.RemoveAll<IRoutingProvider>();s.AddSingleton<IRoutingProvider>(gateway);}));
    public void Dispose()=>app?.Dispose();
    private sealed class TestClock:TimeProvider { public DateTimeOffset Now=DateTimeOffset.UtcNow;public override DateTimeOffset GetUtcNow()=>Now; }
    // Test-only external gateway: durations are controlled fixtures, not claimed road
    // verification. Real self-hosted data acceptance is a separate deployment gate.
    private sealed class RoadGateway:IRoutingProvider
    {
        public bool Fail;public int Penalty;public int Calls;public RoutingCapabilities Capabilities=>new(true,"FixtureGateway",false,10);
        public Task<RoadResponse> Calculate(IReadOnlyList<GeoPoint> p,bool alternatives,CancellationToken ct) {
            Calls++;if(Fail)throw new OperationException(503,"Routing unavailable");var distance=RoadGeometry.Length(p);var extra=p.Count>2?Penalty:0;
            var legs=p.Zip(p.Skip(1),(a,b)=>new RoadLeg(RoadGeometry.Distance(a,b)/10+extra/(double)(p.Count-1),RoadGeometry.Distance(a,b))).ToArray();
            return Task.FromResult(new RoadResponse("FixtureGateway",[new(p.ToArray(),distance,legs.Sum(l=>l.Seconds),legs)],p.ToArray()));
        }
    }
    private static readonly GeoPointDto A=new(49.84,24.03),B=new(49.80,24.06),PickupPoint=new(49.835,24.0345),Dropoff=new(49.81,24.053);
    private async Task<(HttpClient Client,ProfileDto Profile)> Actor() {
        var c=App.CreateClient(new(){BaseAddress=new Uri("https://localhost")});c.DefaultRequestHeaders.Add("X-PoDorozi","1");return(c,await Post<ProfileDto>(c,"/auth/telegram",new{initData=TelegramPayload.Signed(Interlocked.Increment(ref sequence))}));
    }
    private static async Task<T> Post<T>(HttpClient c,string path,object body) { var r=await c.PostAsJsonAsync("/api/v1"+path,body);var text=await r.Content.ReadAsStringAsync();Assert.True(r.IsSuccessStatusCode,$"{r.StatusCode}: {text}");return(await r.Content.ReadFromJsonAsync<T>())!; }
    private async Task<TripDto> Trip(HttpClient driver,int seats=3) {
        var plans=await Post<List<RoutePlanDto>>(driver,"/routing/plans",new CalculateRouteInput([new("A",A),new("B",B)],5));
        return await Post<TripDto>(driver,"/trips",new CreateTripRequest(LocationSeed.All[0].Id,LocationSeed.All[1].Id,clock.Now.AddMinutes(5),seats,50,null,null,A,B,plans[0].Id,true));
    }
    private static JoinTripInput JoinInput()=>new(PickupPoint,Dropoff,1,"safe pickup",Guid.NewGuid(),true,true);
    private async Task Start(HttpClient driver,Guid trip) {var r=await driver.PostAsync($"/api/v1/trips/{trip}/state/start",null);Assert.True(r.IsSuccessStatusCode,await r.Content.ReadAsStringAsync());}
    private async Task Position(HttpClient driver,Guid trip,GeoPointDto? point=null) {var r=await driver.PutAsJsonAsync($"/api/v1/trips/{trip}/position",new LocationUpdateInput(point??A,10,clock.Now));Assert.True(r.IsSuccessStatusCode,await r.Content.ReadAsStringAsync());}
    private async Task Sharing(HttpClient driver,Guid trip,bool enabled=true) {var r=await driver.PutAsJsonAsync($"/api/v1/trips/{trip}/location-sharing",new SharingInput(enabled,enabled));r.EnsureSuccessStatusCode();}
    [PostgresFact] public async Task Ordered_waypoints_are_persisted_and_selected_route_is_immutable_after_interaction()
    {
        var (d,_)=await Actor();using var driver=d;var (p,_)=await Actor();using var passenger=p;
        var waypoints=new WaypointInput[]{new("Origin",A),new("Road via",PickupPoint),new("Destination",B)};
        var plans=await Post<List<RoutePlanDto>>(d,"/routing/plans",new CalculateRouteInput(waypoints));
        var t=await Post<TripDto>(d,"/trips",new CreateTripRequest(LocationSeed.All[0].Id,LocationSeed.All[1].Id,clock.Now.AddMinutes(5),3,0,null,null,A,B,plans[0].Id));
        var route=await d.GetFromJsonAsync<RoutePlanDto>($"/api/v1/trips/{t.Id}/route");Assert.Equal(waypoints.Select(w=>w.Label),route!.Waypoints.Select(w=>w.Label));
        await using(var db=fixture.Context()) { Assert.Null((await db.RoutePlans.SingleAsync(x=>x.Id==route.Id)).ExpiresAt);Assert.True(await db.RouteSegments.AnyAsync(x=>x.RoutePlanId==route.Id)); }
        await Post<BookingDto>(p,$"/trips/{t.Id}/bookings",new BookingInput(1,null,Guid.NewGuid()));
        var replace=await d.PutAsJsonAsync($"/api/v1/trips/{t.Id}/route",new ReplaceRouteInput(route.Id,true));Assert.Equal(HttpStatusCode.Conflict,replace.StatusCode);
    }
    [PostgresFact] public async Task Unpublished_drafts_can_be_reordered_and_old_batches_do_not_accumulate()
    {
        var (d,u)=await Actor();using var driver=d;var first=await Post<List<RoutePlanDto>>(d,"/routing/plans",new CalculateRouteInput([new("A",A),new("via",PickupPoint),new("B",B)]));
        var next=await Post<List<RoutePlanDto>>(d,"/routing/plans",new CalculateRouteInput([new("B",B),new("via",PickupPoint),new("A",A)]));
        await using var db=fixture.Context();Assert.False(await db.RoutePlans.AnyAsync(p=>p.Id==first[0].Id));Assert.Equal(new[]{"B","via","A"},next[0].Waypoints.Select(w=>w.Label));Assert.Single(await db.RoutePlans.Where(p=>p.OwnerId==u.Id).ToListAsync());
    }
    [PostgresFact] public async Task Matching_checks_direction_road_detour_timing_and_seats_instead_of_district_only()
    {
        var(d,_)=await Actor();using var driver=d;var(p,_)=await Actor();using var passenger=p;var t=await Trip(d,1);
        var input=new RouteMatchInput(PickupPoint,Dropoff,clock.Now.AddMinutes(10),1,5,30);
        var good=await Post<RouteMatchesDto>(p,"/route-matches",input);Assert.Contains(good.Items,x=>x.Trip.Id==t.Id);Assert.True(gateway.Calls>=3);
        var reverse=await Post<RouteMatchesDto>(p,"/route-matches",input with{Pickup=Dropoff,Dropoff=PickupPoint});Assert.DoesNotContain(reverse.Items,x=>x.Trip.Id==t.Id);
        gateway.Penalty=1000;var tooLong=await Post<RouteMatchesDto>(p,"/route-matches",input);Assert.DoesNotContain(tooLong.Items,x=>x.Trip.Id==t.Id);
        gateway.Penalty=0;var late=await Post<RouteMatchesDto>(p,"/route-matches",input with{PickupAt=clock.Now.AddHours(3)});Assert.DoesNotContain(late.Items,x=>x.Trip.Id==t.Id);
        var full=await Post<RouteMatchesDto>(p,"/route-matches",input with{Seats=2});Assert.DoesNotContain(full.Items,x=>x.Trip.Id==t.Id);
        var arrival=await Post<RouteMatchesDto>(p,"/route-matches",input with{PickupAt=clock.Now.AddMinutes(5),ArriveBy=clock.Now.AddMinutes(8)});Assert.DoesNotContain(arrival.Items,x=>x.Trip.Id==t.Id);
    }
    [PostgresFact] public async Task Unavailable_provider_returns_503_and_district_discovery_remains_available()
    {
        var(d,_)=await Actor();using var driver=d;var(p,_)=await Actor();using var passenger=p;await Trip(d);gateway.Fail=true;
        Assert.Equal(HttpStatusCode.ServiceUnavailable,(await p.PostAsJsonAsync("/api/v1/route-matches",new RouteMatchInput(PickupPoint,Dropoff,clock.Now.AddMinutes(10)))).StatusCode);
        Assert.Equal(HttpStatusCode.OK,(await p.GetAsync("/api/v1/trips")).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable,(await d.PostAsJsonAsync("/api/v1/routing/plans",new CalculateRouteInput([new("A",A),new("B",B)]))).StatusCode);
    }
    [PostgresFact] public async Task State_transitions_are_owned_idempotent_and_terminal_states_clear_live_data()
    {
        var(d,_)=await Actor();using var driver=d;var(p,_)=await Actor();using var other=p;var t=await Trip(d);
        Assert.Equal(HttpStatusCode.Forbidden,(await p.PostAsync($"/api/v1/trips/{t.Id}/state/start",null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await d.PostAsync($"/api/v1/trips/{t.Id}/state/complete",null)).StatusCode);
        await Start(d,t.Id);await Start(d,t.Id);await Sharing(d,t.Id);await Position(d,t.Id);
        var done=await d.PostAsync($"/api/v1/trips/{t.Id}/state/complete",null);done.EnsureSuccessStatusCode();(await d.PostAsync($"/api/v1/trips/{t.Id}/state/complete",null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict,(await d.PostAsync($"/api/v1/trips/{t.Id}/state/start",null)).StatusCode);
        await using var db=fixture.Context();var saved=await db.Trips.SingleAsync(x=>x.Id==t.Id);Assert.Equal(TripStatus.Completed,saved.Status);Assert.False(saved.LocationSharingEnabled);Assert.False(await db.TripPositions.AnyAsync(x=>x.TripId==t.Id));
    }
    [PostgresFact] public async Task Precise_live_location_requires_consent_owner_write_and_confirmed_passenger_read()
    {
        var(d,_)=await Actor();using var driver=d;var(p,_)=await Actor();using var passenger=p;var(o,_)=await Actor();using var outsider=o;var t=await Trip(d);
        var b=await Post<BookingDto>(p,$"/trips/{t.Id}/route-bookings",JoinInput());await Post<BookingDto>(d,$"/bookings/{b.Id}/confirm",new{});await Start(d,t.Id);
        Assert.Equal(HttpStatusCode.BadRequest,(await d.PutAsJsonAsync($"/api/v1/trips/{t.Id}/location-sharing",new SharingInput(true))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await d.PutAsJsonAsync($"/api/v1/trips/{t.Id}/position",new LocationUpdateInput(A,10,clock.Now))).StatusCode);
        await Sharing(d,t.Id);await Position(d,t.Id);
        Assert.NotNull((await p.GetFromJsonAsync<ActiveTripDto>($"/api/v1/trips/{t.Id}/active"))!.Position);
        Assert.Null((await o.GetFromJsonAsync<ActiveTripDto>($"/api/v1/trips/{t.Id}/active"))!.Position);
        Assert.Equal(HttpStatusCode.Forbidden,(await o.PutAsJsonAsync($"/api/v1/trips/{t.Id}/position",new LocationUpdateInput(A,10,clock.Now))).StatusCode);
        clock.Now=clock.Now.AddSeconds(6);await Position(d,t.Id,new(49.84,24.034));
        var offRoute=(await o.GetFromJsonAsync<ActiveTripDto>($"/api/v1/trips/{t.Id}/active"))!;Assert.Null(offRoute.Position);Assert.Null(offRoute.ApproximateProgressPercent);Assert.False(offRoute.CanRequestSeat);
        await Sharing(d,t.Id,false);Assert.Null((await p.GetFromJsonAsync<ActiveTripDto>($"/api/v1/trips/{t.Id}/active"))!.Position);
        await using var db=fixture.Context();Assert.False(await db.TripPositions.AnyAsync(x=>x.TripId==t.Id));
    }
    [PostgresFact] public async Task Stale_inaccurate_or_future_gps_is_rejected_and_stale_locations_are_not_exposed()
    {
        var(d,_)=await Actor();using var driver=d;var(p,_)=await Actor();using var passenger=p;var t=await Trip(d);await Start(d,t.Id);await Sharing(d,t.Id);
        foreach(var input in new[]{new LocationUpdateInput(A,200,clock.Now),new(A,10,clock.Now.AddSeconds(-40)),new(A,10,clock.Now.AddMinutes(1))}) Assert.Equal(HttpStatusCode.UnprocessableEntity,(await d.PutAsJsonAsync($"/api/v1/trips/{t.Id}/position",input)).StatusCode);
        await Position(d,t.Id);clock.Now=clock.Now.AddSeconds(91);var state=(await d.GetFromJsonAsync<ActiveTripDto>($"/api/v1/trips/{t.Id}/active"))!;Assert.True(state.Stale);Assert.Null(state.Position);
        Assert.Equal(HttpStatusCode.Conflict,(await p.PostAsJsonAsync($"/api/v1/trips/{t.Id}/join",JoinInput())).StatusCode);
    }
    [PostgresFact] public async Task Active_join_is_pending_idempotent_ahead_only_and_confirmed_seats_are_transactional()
    {
        var(d,_)=await Actor();using var driver=d;var(p,_)=await Actor();using var passenger=p;var(q,_)=await Actor();using var other=q;var t=await Trip(d,1);await Start(d,t.Id);await Sharing(d,t.Id);await Position(d,t.Id);
        var input=JoinInput();var first=await Post<BookingDto>(p,$"/trips/{t.Id}/join",input);var repeated=await Post<BookingDto>(p,$"/trips/{t.Id}/join",input);Assert.Equal(first.Id,repeated.Id);Assert.Equal("Pending",first.Status);Assert.NotNull(first.Pickup);
        var second=await Post<BookingDto>(q,$"/trips/{t.Id}/join",JoinInput());
        var results=await Task.WhenAll(d.PostAsync($"/api/v1/bookings/{first.Id}/confirm",null),d.PostAsync($"/api/v1/bookings/{second.Id}/confirm",null));Assert.Equal(1,results.Count(x=>x.IsSuccessStatusCode));Assert.Equal(1,results.Count(x=>x.StatusCode==HttpStatusCode.Conflict));
        await using var db=fixture.Context();Assert.Equal(1,await db.Bookings.CountAsync(b=>b.TripId==t.Id && b.Status==BookingStatus.Confirmed));
    }
    [PostgresFact] public async Task Account_erasure_also_removes_road_drafts_published_geometry_and_current_gps()
    {
        var(d,u)=await Actor();using var driver=d;var t=await Trip(d);await Start(d,t.Id);await Sharing(d,t.Id);await Position(d,t.Id);
        var r=await Post<AccountDeletionDto>(d,"/users/me/deletion-request",new AccountDeletionInput(null,true,AccountRequests.PolicyVersion));clock.Now=clock.Now.AddHours(25);
        var admin=Guid.NewGuid();var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{["AccountDeletion:AdministratorUserIds:0"]=admin.ToString()}).Build();
        await using var db=fixture.Context();await new AccountRequests(db,clock,config).Process(admin,r.Id,default);
        Assert.False(await db.Users.AnyAsync(x=>x.Id==u.Id));Assert.False(await db.RoutePlans.AnyAsync(x=>x.OwnerId==u.Id));Assert.False(await db.TripPositions.AnyAsync(x=>x.TripId==t.Id));
    }
    [PostgresFact] public async Task Approach_alerts_require_opt_in_road_response_and_are_deduplicated()
    {
        var(d,_)=await Actor();using var driver=d;var(p,pu)=await Actor();using var passenger=p;var(q,qu)=await Actor();using var noAlerts=q;var t=await Trip(d);
        var b=await Post<BookingDto>(p,$"/trips/{t.Id}/route-bookings",JoinInput());var other=await Post<BookingDto>(q,$"/trips/{t.Id}/route-bookings",JoinInput() with{ApproachAlerts=false});
        await Post<BookingDto>(d,$"/bookings/{b.Id}/confirm",new{});await Post<BookingDto>(d,$"/bookings/{other.Id}/confirm",new{});await Start(d,t.Id);await Sharing(d,t.Id);
        gateway.Fail=true;await Position(d,t.Id);await using(var db=fixture.Context()) Assert.False(await db.Notifications.AnyAsync(n=>n.DedupKey==$"approach:{b.Id}"));
        gateway.Fail=false;clock.Now=clock.Now.AddSeconds(6);await Position(d,t.Id);clock.Now=clock.Now.AddSeconds(6);await Position(d,t.Id);
        await using var check=fixture.Context();Assert.Equal(1,await check.Notifications.CountAsync(n=>n.UserId==pu.Id && n.DedupKey==$"approach:{b.Id}"));Assert.False(await check.Notifications.AnyAsync(n=>n.UserId==qu.Id && n.DedupKey==$"approach:{other.Id}"));
    }
    [PostgresFact] public async Task Terminal_road_geometry_expires_without_deleting_shared_booking_history()
    {
        var(d,_)=await Actor();using var driver=d;var(p,_)=await Actor();using var passenger=p;var t=await Trip(d);var b=await Post<BookingDto>(p,$"/trips/{t.Id}/route-bookings",JoinInput());await Post<BookingDto>(d,$"/bookings/{b.Id}/confirm",new{});await Start(d,t.Id);
        (await d.PostAsync($"/api/v1/trips/{t.Id}/state/complete",null)).EnsureSuccessStatusCode();clock.Now=clock.Now.AddDays(31);
        var worker=new RoutingMaintenanceWorker(App.Services.GetRequiredService<IServiceScopeFactory>(),new ConfigurationBuilder().Build(),clock,Microsoft.Extensions.Logging.Abstractions.NullLogger<RoutingMaintenanceWorker>.Instance);await worker.Sweep(default);
        await using var db=fixture.Context();Assert.Null((await db.Trips.SingleAsync(x=>x.Id==t.Id)).RoutePlanId);Assert.True(await db.Bookings.AnyAsync(x=>x.Id==b.Id));Assert.Null((await db.Bookings.SingleAsync(x=>x.Id==b.Id)).PickupLatitude);
    }
    [PostgresFact] public async Task Foreign_plans_and_unconfirmed_safe_pickups_cannot_be_published_or_booked()
    {
        var(d,_)=await Actor();using var driver=d;var(p,_)=await Actor();using var passenger=p;
        var plan=(await Post<List<RoutePlanDto>>(d,"/routing/plans",new CalculateRouteInput([new("A",A),new("B",B)])))[0];
        var foreign=await p.PostAsJsonAsync("/api/v1/trips",new CreateTripRequest(LocationSeed.All[0].Id,LocationSeed.All[1].Id,clock.Now.AddMinutes(5),1,0,null,null,A,B,plan.Id));Assert.Equal(HttpStatusCode.Conflict,foreign.StatusCode);
        var t=await Trip(d);Assert.Equal(HttpStatusCode.BadRequest,(await p.PostAsJsonAsync($"/api/v1/trips/{t.Id}/route-bookings",JoinInput() with{SafePickupConfirmed=false})).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await p.PostAsJsonAsync($"/api/v1/trips/{t.Id}/join",JoinInput())).StatusCode);
    }
    [PostgresFact] public async Task Driver_cannot_accept_a_pickup_that_is_already_behind_current_progress()
    {
        var(d,_)=await Actor();using var driver=d;var(p,_)=await Actor();using var passenger=p;var t=await Trip(d);await Start(d,t.Id);await Sharing(d,t.Id);await Position(d,t.Id);
        var b=await Post<BookingDto>(p,$"/trips/{t.Id}/join",JoinInput());clock.Now=clock.Now.AddSeconds(91);await Position(d,t.Id,Dropoff);
        Assert.Equal(HttpStatusCode.Conflict,(await d.PostAsync($"/api/v1/bookings/{b.Id}/confirm",null)).StatusCode);
        await using var db=fixture.Context();Assert.Equal(BookingStatus.Pending,(await db.Bookings.SingleAsync(x=>x.Id==b.Id)).Status);
    }
    [PostgresFact] public async Task Foreground_location_rate_and_lifecycle_retention_are_enforced()
    {
        var(d,_)=await Actor();using var driver=d;var t=await Trip(d);await Start(d,t.Id);await Sharing(d,t.Id);await Position(d,t.Id);
        Assert.Equal(HttpStatusCode.TooManyRequests,(await d.PutAsJsonAsync($"/api/v1/trips/{t.Id}/position",new LocationUpdateInput(A,10,clock.Now))).StatusCode);
        clock.Now=clock.Now.AddSeconds(91);
        var worker=new RoutingMaintenanceWorker(App.Services.GetRequiredService<IServiceScopeFactory>(),new ConfigurationBuilder().Build(),clock,Microsoft.Extensions.Logging.Abstractions.NullLogger<RoutingMaintenanceWorker>.Instance);await worker.Sweep(default);
        await using(var db=fixture.Context()) Assert.False(await db.TripPositions.AnyAsync(x=>x.TripId==t.Id));
        clock.Now=clock.Now.AddHours(13);await worker.Sweep(default);
        await using var check=fixture.Context();Assert.Equal(TripStatus.Cancelled,(await check.Trips.SingleAsync(x=>x.Id==t.Id)).Status);
    }
    [PostgresFact] public async Task Driver_can_release_a_seat_after_dropoff_and_started_notifications_are_deduplicated()
    {
        var(d,_)=await Actor();using var driver=d;var(p,u)=await Actor();using var passenger=p;var t=await Trip(d,1);var b=await Post<BookingDto>(p,$"/trips/{t.Id}/route-bookings",JoinInput());await Post<BookingDto>(d,$"/bookings/{b.Id}/confirm",new{});await Start(d,t.Id);await Start(d,t.Id);
        (await d.PostAsync($"/api/v1/trips/{t.Id}/pickups/{b.Id}/picked-up",null)).EnsureSuccessStatusCode();(await d.PostAsync($"/api/v1/trips/{t.Id}/pickups/{b.Id}/dropped-off",null)).EnsureSuccessStatusCode();
        var state=(await d.GetFromJsonAsync<ActiveTripDto>($"/api/v1/trips/{t.Id}/active"))!;Assert.Equal(1,state.AvailableSeats);
        Assert.DoesNotContain((await p.GetFromJsonAsync<PageDto<JourneyDto>>("/api/v1/users/me/journeys?view=upcoming"))!.Items,x=>x.TripId==t.Id);
        Assert.Contains((await p.GetFromJsonAsync<PageDto<JourneyDto>>("/api/v1/users/me/journeys?view=history"))!.Items,x=>x.TripId==t.Id && x.Status=="Completed");
        await using var db=fixture.Context();Assert.Equal(1,await db.Notifications.CountAsync(n=>n.UserId==u.Id && n.DedupKey==$"started:{t.Id}"));Assert.Null((await db.Bookings.SingleAsync(x=>x.Id==b.Id)).PickupLatitude);
    }
}
