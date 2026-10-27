using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using PoDorozi.Application;
using PoDorozi.Domain;
using PoDorozi.Infrastructure;
using PoDorozi.Infrastructure.Persistence;
using Xunit;
namespace PoDorozi.Tests;

[Collection("postgres")]
public sealed class Sprint3Tests(PostgresFixture fixture)
{
    private static long sequence = 80000;
    private static async Task<(HttpClient Client, ProfileDto User)> Actor(WebApplicationFactory<Program> factory)
    {
        var c = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") }); c.DefaultRequestHeaders.Add("X-PoDorozi", "1");
        var r = await c.PostAsJsonAsync("/api/v1/auth/telegram", new { initData = TelegramPayload.Signed(Interlocked.Increment(ref sequence)) }); r.EnsureSuccessStatusCode();
        return (c, (await r.Content.ReadFromJsonAsync<ProfileDto>())!);
    }
    private static readonly DateTimeOffset Departure = DateTimeOffset.UtcNow.AddDays(3);
    private static async Task<T> Post<T>(HttpClient c, string path, object body)
    { var r = await c.PostAsJsonAsync("/api/v1" + path, body); var json = await r.Content.ReadAsStringAsync(); Assert.True(r.IsSuccessStatusCode, $"{r.StatusCode}: {json}"); return (await r.Content.ReadFromJsonAsync<T>())!; }
    private static CreateTripRequest TripInput(int seats = 2, int from = 0, int to = 1, string? notes = null, Guid? vehicle = null) => new(LocationSeed.All[from].Id, LocationSeed.All[to].Id, Departure, seats, 50, notes, vehicle);
    private static Task<TripDto> Trip(HttpClient c, int seats = 2, int from = 0, int to = 1, string? notes = null, Guid? vehicle = null) => Post<TripDto>(c, "/trips", TripInput(seats, from, to, notes, vehicle));
    private static Task<BookingDto> Book(HttpClient c, Guid trip, int seats = 1, Guid? key = null) => Post<BookingDto>(c, $"/trips/{trip}/bookings", new BookingInput(seats, "Біля входу", key ?? Guid.NewGuid()));
    private static Task<RideRequestDto> Request(HttpClient c) => Post<RideRequestDto>(c, "/ride-requests", new CreateRideRequestRequest(LocationSeed.All[0].Id, LocationSeed.All[1].Id, Departure, 1, 50, "Уточнення"));

    [PostgresFact] public async Task District_preference_persists_across_sessions_and_is_optional()
    {
        using var f = fixture.Factory.WithWebHostBuilder(_ => {}); var (c, u) = await Actor(f); using var client = c;
        Assert.Null(u.PreferredDistrict);
        var response = await c.PutAsJsonAsync("/api/v1/users/me/preferences", new PreferencesInput("Sykhivskyi", false, false)); response.EnsureSuccessStatusCode();
        await using var db = fixture.Context(); Assert.Equal(District.Sykhivskyi, (await db.Users.SingleAsync(x => x.Id == u.Id)).PreferredDistrict);
        Assert.Equal("Sykhivskyi", (await c.GetFromJsonAsync<ProfileDto>("/api/v1/users/me"))!.PreferredDistrict);
        using var anotherDevice = f.CreateClient(new() { BaseAddress = new Uri("https://localhost") }); anotherDevice.DefaultRequestHeaders.Add("X-PoDorozi", "1");
        var relaunched = await Post<ProfileDto>(anotherDevice, "/auth/telegram", new { initData = TelegramPayload.Signed(long.Parse(u.TelegramUserId!)) }); Assert.Equal("Sykhivskyi", relaunched.PreferredDistrict);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync("/api/v1/users/me/preferences", new PreferencesInput("random", true, true))).StatusCode);
        (await c.PutAsJsonAsync("/api/v1/users/me/preferences", new PreferencesInput(null, false, false))).EnsureSuccessStatusCode();
        Assert.Null((await c.GetFromJsonAsync<ProfileDto>("/api/v1/users/me"))!.PreferredDistrict);
    }
    [PostgresFact] public async Task Discovery_filters_ORIGIN_default_district_all_city_nearby_search_and_pagination()
    {
        using var f = fixture.Factory.WithWebHostBuilder(_ => {}); var (c, _) = await Actor(f); using var client = c;
        var tag = Guid.NewGuid().ToString("N"); var first = await Trip(c, from: 1, to: 8, notes: tag); var second = await Trip(c, from: 0, to: 1, notes: tag); await Trip(c, from: 8, to: 0, notes: tag);
        (await c.PutAsJsonAsync("/api/v1/users/me/preferences", new PreferencesInput("Sykhivskyi", false, false))).EnsureSuccessStatusCode();
        var mine = await c.GetFromJsonAsync<PageDto<TripDto>>($"/api/v1/discovery/passenger?search={tag}"); Assert.Single(mine!.Items); Assert.Equal(first.Id, mine.Items[0].Id);
        var all = await c.GetFromJsonAsync<PageDto<TripDto>>($"/api/v1/discovery/passenger?scope=all&search={tag}&pageSize=1"); Assert.Equal(2, all!.TotalCount); Assert.Single(all.Items);
        var next = await c.GetFromJsonAsync<PageDto<TripDto>>($"/api/v1/discovery/passenger?scope=all&search={tag}&pageSize=1&page=2"); Assert.NotEqual(all.Items[0].Id, next!.Items[0].Id);
        var nearby = await c.GetFromJsonAsync<PageDto<TripDto>>($"/api/v1/discovery/passenger?scope=nearby&search={tag}"); Assert.Single(nearby!.Items);
        var district = await c.GetFromJsonAsync<PageDto<TripDto>>($"/api/v1/discovery/passenger?scope=all&originDistrict=Halytskyi&search={tag}"); Assert.Equal(second.Id, Assert.Single(district!.Items).Id);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync("/api/v1/discovery/passenger?originDistrict=77")).StatusCode);
    }
    [PostgresFact] public async Task Driver_discovery_returns_passenger_requests_and_respects_origin_search()
    {
        using var f = fixture.Factory.WithWebHostBuilder(_ => {}); var (p, _) = await Actor(f); var (d, _) = await Actor(f); using var passenger = p; using var driver = d;
        var r = await Request(p);
        var rows = await d.GetFromJsonAsync<PageDto<RideRequestDto>>("/api/v1/discovery/driver?scope=all&originDistrict=Halytskyi&search=Уточнення"); Assert.Contains(rows!.Items, x => x.Id == r.Id);
        var none = await d.GetFromJsonAsync<PageDto<RideRequestDto>>("/api/v1/discovery/driver?scope=all&originDistrict=Sykhivskyi&search=Уточнення"); Assert.DoesNotContain(none!.Items, x => x.Id == r.Id);
    }
    [PostgresFact] public async Task Vehicle_ownership_capacity_selection_archival_and_plate_privacy()
    {
        using var f = fixture.Factory.WithWebHostBuilder(_ => {}); var (a, owner) = await Actor(f); var (b, _) = await Actor(f); using var one = a; using var two = b;
        var input = new VehicleInput("Skoda", "Fabia", "Сірий", 2019, "ВС1234АА", 2);
        var v = await Post<OwnedVehicleDto>(a, "/users/me/vehicles", input); Assert.Equal(owner.Id, (await fixture.Context().Vehicles.AsNoTracking().SingleAsync(x => x.Id == v.Id)).OwnerId);
        Assert.Equal(HttpStatusCode.NotFound, (await b.PutAsJsonAsync($"/api/v1/users/me/vehicles/{v.Id}", input)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.DeleteAsync($"/api/v1/users/me/vehicles/{v.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await b.PostAsJsonAsync("/api/v1/trips", TripInput(vehicle: v.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await a.PostAsJsonAsync("/api/v1/trips", TripInput(3, vehicle: v.Id))).StatusCode);
        var t = await Trip(a, vehicle: v.Id); Assert.Equal("Fabia", t.Vehicle!.Model);
        Assert.Equal(HttpStatusCode.Conflict, (await a.PutAsJsonAsync($"/api/v1/users/me/vehicles/{v.Id}", input with { PassengerSeats = 1 })).StatusCode);
        var publicJson = await b.GetStringAsync($"/api/v1/users/{owner.Id}/public"); Assert.DoesNotContain("licensePlate", publicJson); Assert.DoesNotContain("telegramUserId", publicJson); Assert.DoesNotContain("ВС1234АА", publicJson);
        (await a.DeleteAsync($"/api/v1/users/me/vehicles/{v.Id}")).EnsureSuccessStatusCode();
        Assert.NotNull((await a.GetFromJsonAsync<TripDto>($"/api/v1/trips/{t.Id}"))!.Vehicle);
        Assert.Equal(HttpStatusCode.BadRequest, (await a.PostAsJsonAsync("/api/v1/trips", TripInput(vehicle: v.Id))).StatusCode);
    }
    [PostgresFact] public async Task Booking_authorization_self_booking_invalid_seats_and_transitions()
    {
        using var f = fixture.Factory.WithWebHostBuilder(_ => {}); var (d, _) = await Actor(f); var (p, _) = await Actor(f); var (o, _) = await Actor(f); using var driver = d; using var passenger = p; using var other = o;
        var t = await Trip(d);
        var initialBooking = await p.GetAsync($"/api/v1/trips/{t.Id}/my-booking"); initialBooking.EnsureSuccessStatusCode(); Assert.Equal("null", await initialBooking.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, (await d.PostAsJsonAsync($"/api/v1/trips/{t.Id}/bookings", new BookingInput(1, null, Guid.NewGuid()))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await p.PostAsJsonAsync($"/api/v1/trips/{t.Id}/bookings", new BookingInput(0, null, Guid.NewGuid()))).StatusCode);
        var b = await Book(p, t.Id);
        Assert.Equal(HttpStatusCode.Forbidden, (await p.PostAsync($"/api/v1/bookings/{b.Id}/confirm", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await o.GetAsync($"/api/v1/bookings/{b.Id}")).StatusCode);
        (await d.PostAsync($"/api/v1/bookings/{b.Id}/reject", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await d.PostAsync($"/api/v1/bookings/{b.Id}/confirm", null)).StatusCode);
    }
    [PostgresFact] public async Task Concurrent_confirmation_of_last_seat_confirms_exactly_one_and_cancellation_releases_it()
    {
        using var f = fixture.Factory.WithWebHostBuilder(_ => {}); var (d, _) = await Actor(f); var (p, _) = await Actor(f); var (q, _) = await Actor(f); using var driver = d; using var passenger = p; using var second = q;
        var t = await Trip(d, 1); var a = await Book(p, t.Id); var b = await Book(q, t.Id);
        var results = await Task.WhenAll(d.PostAsync($"/api/v1/bookings/{a.Id}/confirm", null), d.PostAsync($"/api/v1/bookings/{b.Id}/confirm", null));
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.OK); Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict);
        await using var db = fixture.Context(); var confirmed = await db.Bookings.SingleAsync(x => x.TripId == t.Id && x.Status == BookingStatus.Confirmed);
        Assert.Equal(0, (await d.GetFromJsonAsync<TripDto>($"/api/v1/trips/{t.Id}"))!.Seats);
        Assert.Contains((await d.GetFromJsonAsync<PageDto<TripDto>>("/api/v1/users/me/trips?includeFull=true"))!.Items, x => x.Id == t.Id && x.Seats == 0);
        var pPlans = await p.GetFromJsonAsync<PageDto<BookingDto>>("/api/v1/users/me/bookings?role=passenger");
        var qPlans = await q.GetFromJsonAsync<PageDto<BookingDto>>("/api/v1/users/me/bookings?role=passenger");
        Assert.Single(pPlans!.Items.Concat(qPlans!.Items), x => x.Status == "Confirmed");
        (await d.PostAsync($"/api/v1/bookings/{confirmed.Id}/cancel", null)).EnsureSuccessStatusCode();
        Assert.Equal(1, (await d.GetFromJsonAsync<TripDto>($"/api/v1/trips/{t.Id}"))!.Seats);
    }
    [PostgresFact] public async Task Repeated_and_concurrent_booking_submissions_are_idempotent()
    {
        using var f = fixture.Factory.WithWebHostBuilder(_ => {}); var (d, _) = await Actor(f); var (p, _) = await Actor(f); using var driver = d; using var passenger = p;
        var t = await Trip(d); var key = Guid.NewGuid(); var bookings = await Task.WhenAll(Book(p, t.Id, key: key), Book(p, t.Id, key: key)); Assert.Equal(bookings[0].Id, bookings[1].Id);
        await using var db = fixture.Context(); Assert.Equal(1, await db.Bookings.CountAsync(b => b.TripId == t.Id)); Assert.Equal(1, await db.Notifications.CountAsync(n => n.Target == $"booking_{bookings[0].Id}"));
        Assert.Equal(HttpStatusCode.Conflict, (await p.PostAsJsonAsync($"/api/v1/trips/{t.Id}/bookings", new BookingInput(2, "Змінено", key))).StatusCode);
    }
    [PostgresFact] public async Task Trip_cancellation_notifies_and_prevents_new_bookings()
    {
        using var f = fixture.Factory.WithWebHostBuilder(_ => {}); var (d, _) = await Actor(f); var (p, _) = await Actor(f); var (q, _) = await Actor(f); using var driver = d; using var passenger = p; using var other = q;
        var t = await Trip(d); var b = await Book(p, t.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await p.PostAsync($"/api/v1/trips/{t.Id}/cancel", null)).StatusCode);
        (await d.PostAsync($"/api/v1/trips/{t.Id}/cancel", null)).EnsureSuccessStatusCode();
        Assert.Equal("Cancelled", (await p.GetFromJsonAsync<BookingDto>($"/api/v1/bookings/{b.Id}"))!.Status);
        Assert.Equal(HttpStatusCode.Conflict, (await q.PostAsJsonAsync($"/api/v1/trips/{t.Id}/bookings", new BookingInput(1, null, Guid.NewGuid()))).StatusCode);
        Assert.NotEmpty((await p.GetFromJsonAsync<PageDto<NotificationDto>>("/api/v1/notifications"))!.Items);
    }
    [PostgresFact] public async Task Offer_acceptance_is_atomic_idempotent_fulfills_request_and_notifies_both()
    {
        using var f = fixture.Factory.WithWebHostBuilder(_ => {}); var (d, _) = await Actor(f); var (p, _) = await Actor(f); using var driver = d; using var passenger = p;
        var r = await Request(p); var t = await Trip(d, 1); var offer = await Post<OfferDto>(d, $"/ride-requests/{r.Id}/offers", new OfferInput(t.Id, "Біля входу"));
        Assert.Equal("Open", (await p.GetFromJsonAsync<RideRequestDto>($"/api/v1/ride-requests/{r.Id}"))!.Status);
        Assert.Equal(HttpStatusCode.NotFound, (await d.PostAsync($"/api/v1/offers/{offer.Id}/accept", null)).StatusCode);
        var responses = await Task.WhenAll(p.PostAsync($"/api/v1/offers/{offer.Id}/accept", null), p.PostAsync($"/api/v1/offers/{offer.Id}/accept", null)); foreach (var response in responses) response.EnsureSuccessStatusCode();
        var accepted = (await responses[0].Content.ReadFromJsonAsync<OfferDto>())!; Assert.NotNull(accepted.BookingId);
        Assert.Equal("Fulfilled", (await p.GetFromJsonAsync<RideRequestDto>($"/api/v1/ride-requests/{r.Id}"))!.Status);
        await using var db = fixture.Context(); Assert.Single(await db.Bookings.Where(b => b.TripId == t.Id && b.Status == BookingStatus.Confirmed).ToListAsync());
        Assert.True(await db.NotificationOutbox.AnyAsync(o => o.Notification.Target == $"offer_{offer.Id}"));
    }
    [PostgresFact] public async Task Full_trip_offer_cannot_be_accepted_and_request_stays_open()
    {
        using var f = fixture.Factory.WithWebHostBuilder(_ => {}); var (d, _) = await Actor(f); var (p, _) = await Actor(f); var (q, _) = await Actor(f); using var driver = d; using var passenger = p; using var other = q;
        var r = await Request(p); var t = await Trip(d, 1); var offer = await Post<OfferDto>(d, $"/ride-requests/{r.Id}/offers", new OfferInput(t.Id, null)); var b = await Book(q, t.Id);
        (await d.PostAsync($"/api/v1/bookings/{b.Id}/confirm", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await p.PostAsync($"/api/v1/offers/{offer.Id}/accept", null)).StatusCode);
        Assert.Equal("Open", (await p.GetFromJsonAsync<RideRequestDto>($"/api/v1/ride-requests/{r.Id}"))!.Status);
        (await p.PostAsync($"/api/v1/offers/{offer.Id}/reject", null)).EnsureSuccessStatusCode();
    }
    [PostgresFact] public async Task Messaging_requires_relationship_is_idempotent_private_and_blockable()
    {
        using var f = fixture.Factory.WithWebHostBuilder(_ => {}); var (d, du) = await Actor(f); var (p, pu) = await Actor(f); var (x, _) = await Actor(f); using var driver = d; using var passenger = p; using var stranger = x;
        var t = await Trip(d);
        Assert.Equal(HttpStatusCode.Forbidden, (await p.PostAsJsonAsync("/api/v1/conversations", new ConversationInput(t.Id, pu.Id))).StatusCode);
        await Book(p, t.Id); var c = await Post<ConversationDto>(p, "/conversations", new ConversationInput(t.Id, pu.Id));
        var input = new MessageInput("  <script>текст, не HTML</script>  ", Guid.NewGuid()); var m = await Post<MessageDto>(p, $"/conversations/{c.Id}/messages", input); var again = await Post<MessageDto>(p, $"/conversations/{c.Id}/messages", input); Assert.Equal(m.Id, again.Id);
        Assert.Equal("<script>текст, не HTML</script>", m.Text);
        Assert.Equal(HttpStatusCode.NotFound, (await x.GetAsync($"/api/v1/conversations/{c.Id}/messages")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await x.PostAsJsonAsync($"/api/v1/conversations/{c.Id}/messages", new MessageInput("чужий", Guid.NewGuid()))).StatusCode);
        Assert.Single((await d.GetFromJsonAsync<PageDto<MessageDto>>($"/api/v1/conversations/{c.Id}/messages"))!.Items);
        (await d.PutAsJsonAsync($"/api/v1/users/{pu.Id}/block", new { blocked = true })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await p.PostAsJsonAsync($"/api/v1/conversations/{c.Id}/messages", new MessageInput("ще", Guid.NewGuid()))).StatusCode);
        Assert.Null((await p.GetFromJsonAsync<PublicProfileDto>($"/api/v1/users/{du.Id}/public"))!.ContactUrl);
    }
    [PostgresFact] public async Task Concurrent_offer_acceptance_and_booking_confirmation_share_the_same_capacity_lock()
    {
        using var f = fixture.Factory.WithWebHostBuilder(_ => {}); var (d, _) = await Actor(f); var (p, _) = await Actor(f); var (q, _) = await Actor(f); using var driver = d; using var passenger = p; using var other = q;
        var t = await Trip(d, 1); var r = await Request(p); var offer = await Post<OfferDto>(d, $"/ride-requests/{r.Id}/offers", new OfferInput(t.Id, null)); var b = await Book(q, t.Id);
        var responses = await Task.WhenAll(p.PostAsync($"/api/v1/offers/{offer.Id}/accept", null), d.PostAsync($"/api/v1/bookings/{b.Id}/confirm", null));
        Assert.Single(responses, x => x.StatusCode == HttpStatusCode.OK); Assert.Single(responses, x => x.StatusCode == HttpStatusCode.Conflict);
        await using var db = fixture.Context(); Assert.Equal(1, await db.Bookings.Where(b => b.TripId == t.Id && b.Status == BookingStatus.Confirmed).SumAsync(b => b.Seats));
    }
    [PostgresFact] public async Task Expired_trip_rejects_new_booking()
    {
        using var f = fixture.Factory.WithWebHostBuilder(_ => {}); var (d, _) = await Actor(f); var (p, _) = await Actor(f); using var driver = d; using var passenger = p;
        var t = await Trip(d); await using var db = fixture.Context(); await db.Trips.Where(x => x.Id == t.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.DepartureAt, DateTimeOffset.UtcNow.AddMinutes(-1)));
        Assert.Equal(HttpStatusCode.Conflict, (await p.PostAsJsonAsync($"/api/v1/trips/{t.Id}/bookings", new BookingInput(1, null, Guid.NewGuid()))).StatusCode);
    }
    [PostgresFact] public async Task Persisted_message_spam_limit_is_enforced()
    {
        using var f = fixture.Factory.WithWebHostBuilder(_ => {}); var (d, _) = await Actor(f); var (p, pu) = await Actor(f); using var driver = d; using var passenger = p;
        var t = await Trip(d); await Book(p, t.Id); var c = await Post<ConversationDto>(p, "/conversations", new ConversationInput(t.Id, pu.Id));
        for (var i = 0; i < 10; i++) await Post<MessageDto>(p, $"/conversations/{c.Id}/messages", new MessageInput($"Повідомлення {i}", Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.TooManyRequests, (await p.PostAsJsonAsync($"/api/v1/conversations/{c.Id}/messages", new MessageInput("забагато", Guid.NewGuid()))).StatusCode);
    }
    [PostgresFact] public async Task Outbox_retries_transient_failure_then_marks_delivered_without_duplicate_row()
    {
        var handler = new StubTelegramHandler(); var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> { ["Telegram:BotToken"] = "test-only", ["Telegram:BotUsername"] = "test_bot" }).Build();
        using var f = fixture.Factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddTransient(_ => new TelegramDelivery(new HttpClient(handler), config))));
        var (c, u) = await Actor(f); using var client = c;
        await using var db = fixture.Context(); var user = await db.Users.SingleAsync(x => x.Id == u.Id); user.NotificationsEnabled = true;
        var n = new Notification { UserId = u.Id, Text = "Тест доставки", Target = $"booking_{Guid.NewGuid()}", CreatedAt = DateTimeOffset.UtcNow };
        var row = new NotificationOutbox { Notification = n, AvailableAt = DateTimeOffset.UnixEpoch }; db.NotificationOutbox.Add(row); await db.SaveChangesAsync();
        var worker = new NotificationWorker(f.Services.GetRequiredService<IServiceScopeFactory>(), config, NullLogger<NotificationWorker>.Instance);
        handler.Status = HttpStatusCode.InternalServerError; await worker.DeliverOne(default); await db.Entry(row).ReloadAsync(); Assert.Equal(1, row.Attempts); Assert.Null(row.DeliveredAt); Assert.Null(row.PermanentError);
        row.AvailableAt = DateTimeOffset.UnixEpoch; await db.SaveChangesAsync(); handler.Status = HttpStatusCode.OK; await worker.DeliverOne(default); await db.Entry(row).ReloadAsync(); Assert.NotNull(row.DeliveredAt); Assert.Equal(2, row.Attempts);
        Assert.Equal(1, await db.NotificationOutbox.CountAsync(o => o.NotificationId == n.Id));
    }
}
public sealed class StubTelegramHandler : HttpMessageHandler
{
    public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(new HttpResponseMessage(Status) { Content = new StringContent(Status == HttpStatusCode.OK ? "{\"ok\":true}" : "{\"ok\":false,\"parameters\":{\"retry_after\":7}}") });
}
public sealed class TelegramCommunicationTests
{
    [Theory] [InlineData("valid_user", true, "https://t.me/valid_user")] [InlineData("bad/user", true, null)] [InlineData("valid_user", false, null)] [InlineData(null, true, null)]
    public void Contact_links_require_verified_valid_username_and_consent(string? username, bool allowed, string? expected) => Assert.Equal(expected, ProfileVehicles.ContactUrl(username, allowed));
    [Fact] public void Notification_links_are_restricted_to_known_targets_and_valid_bot_names()
    {
        var id = Guid.NewGuid(); Assert.Equal($"https://t.me/test_bot?startapp=booking_{id}", TelegramDelivery.DeepLink("test_bot", null, $"booking_{id}"));
        Assert.Null(TelegramDelivery.DeepLink("bad/name", null, $"booking_{id}")); Assert.Null(TelegramDelivery.DeepLink("test_bot", null, "https://evil.example"));
    }
    [Theory] [InlineData(403, "telegram_403", null)] [InlineData(429, null, 7)] [InlineData(500, null, null)]
    public async Task Telegram_delivery_classifies_permanent_and_retryable_errors(int code, string? permanent, int? retry)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> { ["Telegram:BotToken"] = "test-only", ["Telegram:BotUsername"] = "test_bot" }).Build();
        var service = new TelegramDelivery(new HttpClient(new StubTelegramHandler { Status = (HttpStatusCode)code }), config);
        var result = await service.Send("123", "Тест", $"booking_{Guid.NewGuid()}", default); Assert.False(result.Success); Assert.Equal(permanent, result.PermanentError); Assert.Equal(retry, result.RetryAfterSeconds);
    }
}
