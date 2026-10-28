using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using PoDorozi.Application;
using PoDorozi.Domain;
using PoDorozi.Infrastructure.Persistence;
using PoDorozi.Infrastructure;
using Xunit;
namespace PoDorozi.Tests;

[Collection("postgres")]
public sealed class AccountDeletionTests(PostgresFixture fixture) : IDisposable
{
    private readonly WebApplicationFactory<Program> app = fixture.Factory.WithWebHostBuilder(_ => {});
    public void Dispose() => app.Dispose();
    private static long sequence = 160000;
    private static readonly Guid Admin = Guid.Parse("c1000000-0000-0000-0000-000000000001");
    private static IConfiguration Config(Guid? administrator = null) => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["AccountDeletion:AdministratorUserIds:0"] = (administrator ?? Admin).ToString() }).Build();
    private sealed class Clock(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }
    private async Task<(HttpClient Client, ProfileDto Profile)> Actor(WebApplicationFactory<Program>? factory = null, long? telegram = null)
    {
        var c = (factory ?? app).CreateClient(new() { BaseAddress = new Uri("https://localhost") }); c.DefaultRequestHeaders.Add("X-PoDorozi", "1");
        return (c, await Post<ProfileDto>(c, "/auth/telegram", new { initData = TelegramPayload.Signed(telegram ?? Interlocked.Increment(ref sequence)) }));
    }
    private static async Task<T> Post<T>(HttpClient c, string path, object body)
    {
        var r = await c.PostAsJsonAsync("/api/v1" + path, body); var text = await r.Content.ReadAsStringAsync(); Assert.True(r.IsSuccessStatusCode, $"{r.StatusCode}: {text}"); return (await r.Content.ReadFromJsonAsync<T>())!;
    }
    private static CreateTripRequest TripInput() => new(LocationSeed.All[0].Id, LocationSeed.All[1].Id, DateTimeOffset.UtcNow.AddDays(5), 3, 50, "private driver note", null);
    private static Task<AccountDeletionDto> Submit(HttpClient c) => Post<AccountDeletionDto>(c, "/users/me/deletion-request", new AccountDeletionInput("private reason", true, AccountRequests.PolicyVersion));
    private async Task<AccountDeletionDto> Process(AccountDeletionDto request, DateTimeOffset? now = null)
    {
        await using var db = fixture.Context(); return await new AccountRequests(db, new Clock(now ?? request.ProcessAfter!.Value.AddMinutes(1)), Config()).Process(Admin, request.Id, default);
    }
    [PostgresFact] public async Task Request_proposal_history_is_anonymized_in_both_roles_and_pruned_after_both_leave()
    {
        var (p, pu) = await Actor(); var (d, du) = await Actor(); using var passenger = p; using var driver = d;
        var input = TripInput();
        var request = await Post<RideRequestDto>(p, "/ride-requests", new CreateRideRequestRequest(input.FromLocationId, input.ToLocationId, input.DepartureAt, 1, 0, "private request"));
        var c = await Post<ConversationDto>(d, $"/ride-requests/{request.Id}/conversation", new { });
        await Post<MessageDto>(d, $"/conversations/{c.Id}/messages", new MessageInput("private proposal", Guid.NewGuid()));
        await Process(await Submit(p));
        await using (var db = fixture.Context()) {
            var history = await db.Conversations.SingleAsync(x => x.Id == c.Id);
            Assert.NotEqual(pu.Id, history.PassengerId); Assert.Equal(du.Id, history.DriverId);
            Assert.Empty(await db.Messages.Where(x => x.ConversationId == c.Id).ToListAsync());
            Assert.True(await db.RideRequests.AnyAsync(x => x.Id == request.Id));
        }
        var details = (await d.GetFromJsonAsync<ConversationDetailsDto>($"/api/v1/conversations/{c.Id}"))!;
        Assert.False(details.CanSend); Assert.Equal("Видалений користувач", details.Other.DisplayName);
        await Process(await Submit(d));
        await using var check = fixture.Context();
        Assert.False(await check.Conversations.AnyAsync(x => x.Id == c.Id));
        Assert.False(await check.RideRequests.AnyAsync(x => x.Id == request.Id));
        Assert.False(await check.Users.AnyAsync(x => x.Id == pu.Id || x.Id == du.Id));
    }
    [PostgresFact] public async Task Submission_requires_current_explicit_consent_and_is_private_idempotent_and_cancellable()
    {
        var (c, u) = await Actor(); using var client = c; var (o, _) = await Actor(); using var other = o;
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/v1/users/me/deletion-request", new AccountDeletionInput(null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/v1/users/me/deletion-request", new AccountDeletionInput(null, true, "old"))).StatusCode);
        var rows = await Task.WhenAll(Submit(c), Submit(c)); Assert.Equal(rows[0].Id, rows[1].Id); var r = rows[0];
        Assert.Equal("Pending", r.Status); Assert.InRange((r.DueAt!.Value - r.CreatedAt).TotalSeconds, TimeSpan.FromDays(28).TotalSeconds - 1, TimeSpan.FromDays(28).TotalSeconds + 1);
        Assert.Equal("null", await o.GetStringAsync("/api/v1/users/me/deletion-request"));
        await using (var db = fixture.Context()) { Assert.Equal("private reason", (await db.AccountDeletionRequests.SingleAsync(x => x.Id == r.Id)).Reason); Assert.NotNull((await db.Users.SingleAsync(x => x.Id == u.Id)).DeletionRequestedAt); }
        var cancelled = await Post<AccountDeletionDto>(c, "/users/me/deletion-request/cancel", new { }); Assert.Equal("Cancelled", cancelled.Status);
        await using (var db = fixture.Context()) { Assert.Null((await db.Users.SingleAsync(x => x.Id == u.Id)).DeletionRequestedAt); Assert.Null((await db.AccountDeletionRequests.SingleAsync(x => x.Id == r.Id)).Reason); }
        var ex = await Assert.ThrowsAsync<OperationException>(() => Process(r)); Assert.Equal(409, ex.Status);
        var again = await Submit(c); Assert.Equal("Pending", again.Status); Assert.Equal(r.Id, again.Id);
    }
    [PostgresFact] public async Task Pending_account_is_hidden_and_cannot_make_new_commitments_but_can_cancel()
    {
        var (d, du) = await Actor(); using var driver = d; var (p, _) = await Actor(); using var passenger = p;
        var trip = await Post<TripDto>(d, "/trips", TripInput()); await Submit(d);
        var profile = await p.GetFromJsonAsync<PublicProfileDto>($"/api/v1/users/{du.Id}/public"); Assert.Equal("Профіль недоступний", profile!.DisplayName); Assert.Null(profile.PhotoUrl); Assert.Null(profile.ContactUrl); Assert.Empty(profile.Vehicles);
        Assert.Equal(HttpStatusCode.NotFound, (await p.GetAsync($"/api/v1/trips/{trip.Id}")).StatusCode);
        Assert.DoesNotContain((await p.GetFromJsonAsync<PageDto<TripDto>>("/api/v1/trips"))!.Items, t => t.Id == trip.Id);
        Assert.Equal(HttpStatusCode.Conflict, (await d.PostAsJsonAsync("/api/v1/trips", TripInput())).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await p.PostAsJsonAsync($"/api/v1/trips/{trip.Id}/bookings", new BookingInput(1, null, Guid.NewGuid()))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await d.PostAsJsonAsync($"/api/v1/trips/{trip.Id}/cancel", new { })).StatusCode);
    }
    [PostgresFact] public async Task Legacy_request_requires_new_consent_and_grace_period_cannot_be_bypassed()
    {
        var (c, u) = await Actor(); using var client = c;
        await using (var db = fixture.Context()) { db.AccountDeletionRequests.Add(new() { UserId = u.Id, CreatedAt = DateTimeOffset.UtcNow.AddDays(-2) }); await db.SaveChangesAsync(); }
        var legacy = (await c.GetFromJsonAsync<AccountDeletionDto>("/api/v1/users/me/deletion-request"))!; Assert.Equal("AwaitingConfirmation", legacy.Status);
        Assert.Equal(409, (await Assert.ThrowsAsync<OperationException>(() => Process(legacy, DateTimeOffset.UtcNow))).Status);
        var confirmed = await Submit(c); Assert.Equal(409, (await Assert.ThrowsAsync<OperationException>(() => Process(confirmed, DateTimeOffset.UtcNow))).Status);
        await Process(confirmed); await using var check = fixture.Context(); Assert.False(await check.Users.AnyAsync(x => x.Id == u.Id));
    }
    [PostgresFact] public async Task Processing_removes_unshared_data_revokes_sessions_and_returns_only_verified_receipt()
    {
        var (c, u) = await Actor(); using var client = c;
        var trip = await Post<TripDto>(c, "/trips", TripInput());
        var r = await Submit(c); var done = await Process(r); Assert.Equal("Completed", done.Status); Assert.NotNull(done.FinishedAt);
        Assert.Equal("Completed", (await Process(r)).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/v1/users/me")).StatusCode);
        var receipt = await c.GetFromJsonAsync<AccountDeletionDto>("/api/v1/account-deletion/status"); Assert.Equal("Completed", receipt!.Status); Assert.Null(receipt.Impact); Assert.Null(receipt.LastError);
        using var guest = fixture.Client(); Assert.Equal("null", await guest.GetStringAsync("/api/v1/account-deletion/status"));
        await using var db = fixture.Context(); Assert.False(await db.Users.AnyAsync(x => x.Id == u.Id)); Assert.False(await db.Trips.AnyAsync(x => x.Id == trip.Id)); Assert.False(await db.ExternalLogins.AnyAsync(x => x.UserId == u.Id)); Assert.False(await db.Sessions.AnyAsync(x => x.UserId == u.Id));
        var stored = await db.AccountDeletionRequests.SingleAsync(x => x.Id == r.Id); Assert.Null(stored.UserId); Assert.Null(stored.Reason);
        Assert.Null(await new AccountRequests(db, new Clock(done.FinishedAt!.Value.AddDays(31)), Config()).ReceiptStatus("invalid", default));
    }
    [PostgresFact] public async Task Driver_erasure_preserves_other_users_bookings_and_clears_sensitive_thread_and_vehicle()
    {
        var (d, du) = await Actor(); using var driver = d; var (p, pu) = await Actor(); using var passenger = p;
        var vehicle = await Post<OwnedVehicleDto>(d, "/users/me/vehicles", new VehicleInput("Toyota", "Yaris", "Blue", 2020, "AA1234BB", 3));
        var t = await Post<TripDto>(d, "/trips", TripInput() with { VehicleId = vehicle.Id, FromPoint = new(49.841234,24.031234), ToPoint = new(49.811234,24.061234) });
        var b = await Post<BookingDto>(p, $"/trips/{t.Id}/bookings", new BookingInput(1, "private booking text", Guid.NewGuid()));
        await Post<BookingDto>(d, $"/bookings/{b.Id}/confirm", new { });
        var c = await Post<ConversationDto>(p, "/conversations", new ConversationInput(t.Id, pu.Id)); await Post<MessageDto>(p, $"/conversations/{c.Id}/messages", new MessageInput("private thread text", Guid.NewGuid()));
        var r = await Submit(d); await Process(r);
        await using var db = fixture.Context(); var trip = await db.Trips.Include(x => x.Driver).SingleAsync(x => x.Id == t.Id); var booking = await db.Bookings.SingleAsync(x => x.Id == b.Id);
        Assert.Equal(TripStatus.Cancelled, trip.Status); Assert.True(trip.Driver.IsDeleted); Assert.NotEqual(du.Id, trip.DriverId); Assert.Null(trip.Notes); Assert.Null(trip.VehicleId); Assert.Null(trip.FromLatitude);
        Assert.Equal(pu.Id, booking.PassengerId); Assert.Equal(BookingStatus.Cancelled, booking.Status); Assert.Null(booking.Message);
        Assert.False(await db.Vehicles.AnyAsync(x => x.OwnerId == du.Id)); Assert.False(await db.Messages.AnyAsync(x => x.ConversationId == c.Id));
        Assert.True(await db.Notifications.AnyAsync(x => x.UserId == pu.Id && x.Target == $"booking_{b.Id}"));
        var details = await p.GetFromJsonAsync<ConversationDetailsDto>($"/api/v1/conversations/{c.Id}"); Assert.False(details!.CanSend); Assert.Equal("Видалений користувач", details.Other.DisplayName);
        Assert.Equal(HttpStatusCode.Gone, (await p.PostAsJsonAsync($"/api/v1/conversations/{c.Id}/messages", new MessageInput("cannot resurrect", Guid.NewGuid()))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await p.GetAsync($"/api/v1/bookings/{b.Id}")).StatusCode);
    }
    [PostgresFact] public async Task Deleting_two_passengers_preserves_unique_keys_and_does_not_cancel_the_drivers_trip()
    {
        var (d, du) = await Actor(); using var driver = d; var (p, pu) = await Actor(); using var p1 = p; var (q, qu) = await Actor(); using var p2 = q;
        var t = await Post<TripDto>(d, "/trips", TripInput());
        var b1 = await Post<BookingDto>(p, $"/trips/{t.Id}/bookings", new BookingInput(1, "first", Guid.NewGuid())); var b2 = await Post<BookingDto>(q, $"/trips/{t.Id}/bookings", new BookingInput(1, "second", Guid.NewGuid()));
        await Process(await Submit(p)); await Process(await Submit(q));
        await using var db = fixture.Context(); var rows = await db.Bookings.Where(b => b.TripId == t.Id).ToListAsync(); Assert.Equal(2, rows.Count); Assert.Equal(2, rows.Select(b => b.PassengerId).Distinct().Count()); Assert.DoesNotContain(rows, b => b.PassengerId == pu.Id || b.PassengerId == qu.Id);
        var trip = await db.Trips.SingleAsync(x => x.Id == t.Id); Assert.Equal(du.Id, trip.DriverId); Assert.Equal(TripStatus.Published, trip.Status); Assert.All(rows, b => Assert.Equal(BookingStatus.Cancelled, b.Status));
    }
    [PostgresFact] public async Task Ride_request_offer_and_history_survive_passenger_erasure_without_private_coordinates()
    {
        var (d, _) = await Actor(); using var driver = d; var (p, pu) = await Actor(); using var passenger = p; var input = TripInput();
        var t = await Post<TripDto>(d, "/trips", input);
        var request = await Post<RideRequestDto>(p, "/ride-requests", new CreateRideRequestRequest(input.FromLocationId, input.ToLocationId, input.DepartureAt, 1, 50, "private request", new(49.841234,24.031234), new(49.811234,24.061234)));
        var offer = await Post<OfferDto>(d, $"/ride-requests/{request.Id}/offers", new OfferInput(t.Id,"private offer")); await Process(await Submit(p));
        await using var db = fixture.Context(); var row = await db.RideRequests.Include(r => r.FromLocation).SingleAsync(r => r.Id == request.Id); Assert.NotEqual(pu.Id, row.PassengerId); Assert.Null(row.Comment); Assert.Equal(row.FromLocation.Latitude, row.FromLatitude);
        var saved = await db.TripOffers.SingleAsync(o => o.Id == offer.Id); Assert.Equal(OfferStatus.Cancelled, saved.Status); Assert.Null(saved.Message);
        Assert.Equal(HttpStatusCode.OK, (await d.GetAsync($"/api/v1/offers/{offer.Id}")).StatusCode);
    }
    [PostgresFact] public async Task Recently_started_trip_is_protected_and_processed_after_its_window()
    {
        var (d, _) = await Actor(); using var driver = d; var t = await Post<TripDto>(d, "/trips", TripInput()); var r = await Submit(d); var now = r.ProcessAfter!.Value.AddMinutes(1);
        await using (var db = fixture.Context()) await db.Trips.Where(x => x.Id == t.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.DepartureAt, now.AddHours(-1)));
        Assert.Equal(409, (await Assert.ThrowsAsync<OperationException>(() => Process(r, now))).Status);
        Assert.Equal("Completed", (await Process(r, now.AddHours(24))).Status);
    }
    [PostgresFact] public async Task Admin_queue_and_processing_are_denied_to_guests_and_regular_users()
    {
        var (c,u) = await Actor(); using var client = c; var r = await Submit(c); using var guest = fixture.Client();
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync("/api/v1/admin/account-deletions")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/admin/account-deletions")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsJsonAsync($"/api/v1/admin/account-deletions/{r.Id}/process", new { })).StatusCode);
        using var adminFactory = app.WithWebHostBuilder(b => b.ConfigureAppConfiguration((_,config) => config.AddInMemoryCollection(new Dictionary<string,string?> { ["AccountDeletion:AdministratorUserIds:0"] = u.Id.ToString() })));
        var (a,_) = await Actor(adminFactory,long.Parse(u.TelegramUserId!)); using var admin = a;
        var queue = await a.GetFromJsonAsync<List<AccountDeletionDto>>("/api/v1/admin/account-deletions"); Assert.Contains(queue!, x => x.Id == r.Id);
        var json = await a.GetStringAsync("/api/v1/admin/account-deletions"); Assert.DoesNotContain("private reason",json); Assert.DoesNotContain(u.TelegramUserId!,json);
        Assert.Equal(HttpStatusCode.Conflict, (await a.PostAsJsonAsync($"/api/v1/admin/account-deletions/{r.Id}/process", new { })).StatusCode);
    }
    [PostgresFact] public async Task Worker_processes_eligible_accounts_and_purges_expired_receipts_and_unconfirmed_legacy_queue_only()
    {
        var (c,u) = await Actor(); using var client = c; var (l,legacyUser) = await Actor(); using var legacyClient = l; var r = await Submit(c);
        await using (var db = fixture.Context()) {
            await db.AccountDeletionRequests.Where(x => x.Id == r.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.ProcessAfter, DateTimeOffset.UtcNow.AddMinutes(-1)));
            db.AccountDeletionRequests.Add(new() { UserId = legacyUser.Id, CreatedAt = DateTimeOffset.UtcNow.AddDays(-91) }); await db.SaveChangesAsync();
        }
        var worker = new AccountDeletionWorker(app.Services.GetRequiredService<IServiceScopeFactory>(), Config(), TimeProvider.System, NullLogger<AccountDeletionWorker>.Instance);
        await worker.Sweep(default);
        await using (var db = fixture.Context()) {
            Assert.Equal("Completed",(await db.AccountDeletionRequests.SingleAsync(x => x.Id == r.Id)).Status); Assert.False(await db.Users.AnyAsync(x => x.Id == u.Id));
            Assert.True(await db.Users.AnyAsync(x => x.Id == legacyUser.Id)); Assert.False(await db.AccountDeletionRequests.AnyAsync(x => x.UserId == legacyUser.Id));
            await db.AccountDeletionRequests.Where(x => x.Id == r.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.FinishedAt, DateTimeOffset.UtcNow.AddDays(-31)));
        }
        await worker.Sweep(default); await using var check = fixture.Context(); Assert.False(await check.AccountDeletionRequests.AnyAsync(x => x.Id == r.Id));
    }
    [PostgresFact] public async Task Shared_past_booking_stays_in_other_users_history_instead_of_being_cancelled()
    {
        var (d,du) = await Actor(); using var driver = d; var (p,pu) = await Actor(); using var passenger = p;
        var t = await Post<TripDto>(d,"/trips",TripInput()); var b = await Post<BookingDto>(p,$"/trips/{t.Id}/bookings",new BookingInput(1,null,Guid.NewGuid())); await Post<BookingDto>(d,$"/bookings/{b.Id}/confirm",new{});
        await using(var db = fixture.Context()) await db.Trips.Where(x => x.Id == t.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.DepartureAt,DateTimeOffset.UtcNow.AddDays(-3)));
        await Process(await Submit(p)); await using var check = fixture.Context(); var saved = await check.Bookings.SingleAsync(x => x.Id == b.Id);
        Assert.Equal(BookingStatus.Confirmed,saved.Status); Assert.NotEqual(pu.Id,saved.PassengerId); Assert.Equal(du.Id,(await check.Trips.SingleAsync(x => x.Id == t.Id)).DriverId);
        var history = await d.GetFromJsonAsync<PageDto<JourneyDto>>("/api/v1/users/me/journeys?view=history"); Assert.Contains(history!.Items,x => x.TripId == t.Id);
    }
    [PostgresFact] public async Task Last_participant_erasure_removes_unowned_history_and_placeholders()
    {
        var (d,_) = await Actor(); using var driver = d; var (p,_) = await Actor(); using var passenger = p;
        var t = await Post<TripDto>(d,"/trips",TripInput()); await Post<BookingDto>(p,$"/trips/{t.Id}/bookings",new BookingInput(1,null,Guid.NewGuid()));
        await Process(await Submit(d)); await using(var db = fixture.Context()) Assert.True(await db.Trips.AnyAsync(x => x.Id == t.Id));
        await Process(await Submit(p)); await using var check = fixture.Context(); Assert.False(await check.Trips.AnyAsync(x => x.Id == t.Id)); Assert.False(await check.Bookings.AnyAsync(x => x.TripId == t.Id));
    }
    private sealed class FailErasure : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData data, InterceptionResult<int> result, CancellationToken ct = default)
        { if (command.CommandText.Contains("DELETE FROM \"Users\"")) throw new InvalidOperationException("Injected failure"); return ValueTask.FromResult(result); }
    }
    [PostgresFact] public async Task Failed_processing_rolls_back_erasure_and_never_claims_completion()
    {
        var (c,u) = await Actor(); using var client = c; var t = await Post<TripDto>(c,"/trips",TripInput()); var r = await Submit(c);
        await using (var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(fixture.Connection).AddInterceptors(new FailErasure()).Options))
            await Assert.ThrowsAsync<InvalidOperationException>(() => new AccountRequests(db,new Clock(r.ProcessAfter!.Value.AddMinutes(1)),Config()).Process(Admin,r.Id,default));
        await using var check = fixture.Context(); Assert.True(await check.Users.AnyAsync(x => x.Id == u.Id)); Assert.True(await check.ExternalLogins.AnyAsync(x => x.UserId == u.Id)); Assert.True(await check.Trips.AnyAsync(x => x.Id == t.Id)); Assert.Equal("Pending",(await check.AccountDeletionRequests.SingleAsync(x => x.Id == r.Id)).Status);
        Assert.Equal("Pending",(await c.GetFromJsonAsync<AccountDeletionDto>("/api/v1/account-deletion/status"))!.Status);
        Assert.Equal("Completed",(await Process(r)).Status);
    }
    [PostgresFact] public async Task Cancellation_racing_processing_has_one_consistent_outcome()
    {
        var (c,u) = await Actor(); using var client = c; var r = await Submit(c);
        async Task<string> TryProcess() { try { return (await Process(r)).Status; } catch(OperationException e) when(e.Status is 409 or 410) { return "lost"; } }
        async Task<string> TryCancel() { await using var db = fixture.Context(); try { return (await new AccountRequests(db,TimeProvider.System,Config()).Cancel(u.Id,default)).Status; } catch(OperationException e) when(e.Status is 409 or 410) { return "lost"; } }
        var results = await Task.WhenAll(TryProcess(),TryCancel()); await using var check = fixture.Context(); var state = await check.AccountDeletionRequests.SingleAsync(x => x.Id == r.Id);
        Assert.Contains(state.Status,new[]{"Cancelled","Completed"}); Assert.Equal(state.Status == "Cancelled",await check.Users.AnyAsync(x => x.Id == u.Id)); Assert.Contains(state.Status,results);
    }
}
