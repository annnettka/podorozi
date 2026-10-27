using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;
using PoDorozi.Application;
using PoDorozi.Infrastructure.Persistence;
using Xunit;

namespace PoDorozi.Tests;

public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    { if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PODOROZI_TEST_POSTGRES"))) Skip = "Set PODOROZI_TEST_POSTGRES to run real PostgreSQL integration tests."; }
}
public sealed class PostgresFixture : IAsyncLifetime
{
    public WebApplicationFactory<Program> Factory { get; private set; } = null!;
    private string? admin;
    private readonly string database = $"podorozi_test_{Guid.NewGuid():N}";
    public string Connection { get; private set; } = "";
    public async Task InitializeAsync()
    {
        admin = Environment.GetEnvironmentVariable("PODOROZI_TEST_POSTGRES");
        if (string.IsNullOrWhiteSpace(admin)) return;
        await using (var connection = new NpgsqlConnection(admin))
        { await connection.OpenAsync(); await using var command = new NpgsqlCommand($"CREATE DATABASE \"{database}\"", connection); await command.ExecuteNonQueryAsync(); }
        Connection = new NpgsqlConnectionStringBuilder(admin) { Database = database }.ConnectionString;
        await using (var db = Context()) await db.Database.MigrateAsync();
        Factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Development");
            b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?>
            { ["Telegram:NotificationsEnabled"] = "false", ["Routing:MaintenanceEnabled"]="false", ["AccountDeletion:WorkerEnabled"] = "false", ["ConnectionStrings:DefaultConnection"] = Connection, ["Telegram:BotToken"] = TelegramPayload.Token }));
        });
    }
    public AppDbContext Context() => new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(Connection).Options);
    public HttpClient Client() { var c = Factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false }); c.DefaultRequestHeaders.Add("X-PoDorozi", "1"); return c; }
    public async Task DisposeAsync()
    {
        if (admin is null || Connection.Length == 0) return;
        await Factory.DisposeAsync(); NpgsqlConnection.ClearAllPools();
        await using var connection = new NpgsqlConnection(admin); await connection.OpenAsync();
        // Only the unique database created by this fixture is removed.
        await using var command = new NpgsqlCommand($"DROP DATABASE \"{database}\" WITH (FORCE)", connection); await command.ExecuteNonQueryAsync();
    }
}
[CollectionDefinition("postgres")]
public sealed class PostgresCollection : ICollectionFixture<PostgresFixture>;

[Collection("postgres")]
public sealed class PostgresApiTests(PostgresFixture fixture)
{
    private static long nextId = 20000;
    private async Task<(HttpClient client, ProfileDto profile)> Login()
    {
        var c = fixture.Client(); var response = await c.PostAsJsonAsync("/api/v1/auth/telegram", new { initData = TelegramPayload.Signed(Interlocked.Increment(ref nextId)) });
        response.EnsureSuccessStatusCode(); return (c, (await response.Content.ReadFromJsonAsync<ProfileDto>())!);
    }
    private static CreateTripRequest Request(decimal price = 0) => new(LocationSeed.All[0].Id, LocationSeed.All[1].Id, DateTimeOffset.UtcNow.AddDays(1), 3, price, "Біля зупинки", null);
    [PostgresFact] public async Task Anonymous_creation_is_unauthorized()
    { using var c = fixture.Client(); Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsJsonAsync("/api/v1/trips", Request())).StatusCode); }
    [PostgresFact] public async Task Signed_login_sets_http_only_cookie_and_keeps_internal_id()
    {
        using var c = fixture.Client(); var payload = new { initData = TelegramPayload.Signed(30001) };
        var response = await c.PostAsJsonAsync("/api/v1/auth/telegram", payload); response.EnsureSuccessStatusCode();
        Assert.Contains("httponly", string.Join(';', response.Headers.GetValues("Set-Cookie")).ToLowerInvariant());
        var first = await response.Content.ReadFromJsonAsync<ProfileDto>();
        var second = await (await c.PostAsJsonAsync("/api/v1/auth/telegram", payload)).Content.ReadFromJsonAsync<ProfileDto>();
        Assert.Equal(first!.Id, second!.Id); Assert.True(second.TelegramLinked);
    }
    [PostgresFact] public async Task Invalid_authentication_does_not_create_a_session()
    { using var c = fixture.Client(); Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsJsonAsync("/api/v1/auth/telegram", new { initData = "bad" })).StatusCode); Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/v1/users/me")).StatusCode); }
    [PostgresFact] public async Task Successful_trip_creation_persists_and_returns_current_driver()
    {
        var (c, profile) = await Login(); using var client = c;
        var response = await client.PostAsJsonAsync("/api/v1/trips", Request()); Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var trip = (await response.Content.ReadFromJsonAsync<TripDto>())!; Assert.Equal(profile.Id, trip.Driver.Id);
        await using var db = fixture.Context(); var stored = await db.Trips.SingleAsync(x => x.Id == trip.Id);
        Assert.Equal(profile.Id, stored.DriverId); Assert.Equal(0, stored.PricePerSeat);
        Assert.Equal(HttpStatusCode.OK, (await fixture.Client().GetAsync(response.Headers.Location)).StatusCode);
    }
    [PostgresFact] public async Task Profile_and_my_trips_are_owned_by_session_user()
    {
        var (a, owner) = await Login(); var (b, other) = await Login(); using var first = a; using var second = b;
        await first.PostAsJsonAsync("/api/v1/trips", Request());
        var me = await second.GetFromJsonAsync<ProfileDto>("/api/v1/users/me"); Assert.Equal(other.Id, me!.Id); Assert.NotEqual(owner.Id, me.Id);
        var mine = await second.GetFromJsonAsync<PageDto<TripDto>>("/api/v1/users/me/trips"); Assert.Empty(mine!.Items);
        var own = await first.GetFromJsonAsync<PageDto<TripDto>>("/api/v1/users/me/trips"); Assert.All(own!.Items, t => Assert.Equal(owner.Id, t.Driver.Id));
    }
    [PostgresFact] public async Task Cannot_submit_someone_elses_driver_id_or_vehicle()
    {
        var (c, _) = await Login(); using var client = c;
        var request = Request();
        var forged = await client.PostAsJsonAsync("/api/v1/trips", new { request.FromLocationId, request.ToLocationId, request.DepartureAt, request.Seats, request.PricePerSeat, driverId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.BadRequest, forged.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/trips", request with { VehicleId = Guid.NewGuid() })).StatusCode);
    }
    [PostgresFact] public async Task Server_rejects_invalid_dates_seats_prices_and_locations()
    {
        var (c, _) = await Login(); using var client = c;
        foreach (var request in new[] { Request() with { DepartureAt = DateTimeOffset.UtcNow.AddMinutes(-1) }, Request() with { Seats = 9 }, Request() with { PricePerSeat = -1 }, Request() with { PricePerSeat = 1.001m }, Request() with { FromLocationId = Guid.NewGuid() } })
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/trips", request)).StatusCode);
    }
    [PostgresFact] public async Task Listing_filters_route_time_seats_price_and_paginates()
    {
        var (c, _) = await Login(); using var client = c;
        var start = DateTimeOffset.UtcNow.AddDays(5);
        await client.PostAsJsonAsync("/api/v1/trips", Request() with { DepartureAt = start, Seats = 4 });
        await client.PostAsJsonAsync("/api/v1/trips", Request(75) with { DepartureAt = start.AddHours(1), Seats = 2 });
        using var publicClient = fixture.Client();
        var url = $"/api/v1/trips?fromLocationId={LocationSeed.All[0].Id}&toLocationId={LocationSeed.All[1].Id}&departureFrom={Uri.EscapeDataString(start.AddMinutes(-1).ToString("O"))}&departureTo={Uri.EscapeDataString(start.AddHours(2).ToString("O"))}";
        var all = await publicClient.GetFromJsonAsync<PageDto<TripDto>>(url + "&pageSize=1"); Assert.Equal(2, all!.TotalCount); Assert.Single(all.Items);
        var free = await publicClient.GetFromJsonAsync<PageDto<TripDto>>(url + "&freeOnly=true&minSeats=3"); Assert.Single(free!.Items); Assert.Equal(0, free.Items[0].PricePerSeat);
        var none = await publicClient.GetFromJsonAsync<PageDto<TripDto>>(url + "&minSeats=8"); Assert.Empty(none!.Items);
    }
    [PostgresFact] public async Task Refresh_rotates_token_logout_revokes_session()
    {
        using var client = fixture.Client();
        var login = await client.PostAsJsonAsync("/api/v1/auth/telegram", new { initData = TelegramPayload.Signed(Interlocked.Increment(ref nextId)) });
        login.EnsureSuccessStatusCode();
        var oldCookie = login.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
        var refreshed = await client.PostAsync("/api/v1/auth/refresh", null); Assert.Equal(HttpStatusCode.NoContent, refreshed.StatusCode);
        var newCookie = refreshed.Headers.GetValues("Set-Cookie").Single().Split(';')[0]; Assert.NotEqual(oldCookie, newCookie);
        using var replay = fixture.Factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        replay.DefaultRequestHeaders.Add("Cookie", oldCookie);
        Assert.Equal(HttpStatusCode.Unauthorized, (await replay.GetAsync("/api/v1/users/me")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/v1/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/users/me")).StatusCode);
        replay.DefaultRequestHeaders.Remove("Cookie"); replay.DefaultRequestHeaders.Add("Cookie", newCookie);
        Assert.Equal(HttpStatusCode.Unauthorized, (await replay.GetAsync("/api/v1/users/me")).StatusCode);
    }
    [PostgresFact] public async Task Expired_server_session_is_rejected_even_with_cookie_present()
    {
        var (c, user) = await Login(); using var client = c;
        await using var db = fixture.Context();
        await db.Sessions.Where(x => x.UserId == user.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.ExpiresAt, DateTimeOffset.UtcNow.AddMinutes(-1)));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/users/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync("/api/v1/auth/refresh", null)).StatusCode);
    }
    [PostgresFact] public async Task Cross_origin_and_missing_csrf_header_are_rejected()
    {
        using var c = fixture.Factory.CreateClient(); Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsJsonAsync("/api/v1/auth/telegram", new { initData = TelegramPayload.Signed() })).StatusCode);
        c.DefaultRequestHeaders.Add("X-PoDorozi", "1"); c.DefaultRequestHeaders.Add("Origin", "https://evil.example");
        Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsJsonAsync("/api/v1/auth/telegram", new { initData = TelegramPayload.Signed() })).StatusCode);
    }
}
