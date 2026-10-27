using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using PoDorozi.Application;
using PoDorozi.Domain;
using PoDorozi.Infrastructure.Persistence;
using Xunit;

namespace PoDorozi.Tests;

public sealed class RideRequestRulesTests
{
    [Theory] [InlineData(50.45, 30.52)] [InlineData(0, 0)] [InlineData(double.NaN, 24)] [InlineData(49.8, double.PositiveInfinity)]
    public void Points_outside_lviv_or_nonfinite_are_rejected(double latitude, double longitude) =>
        Assert.Throws<RuleViolationException>(() => new GeoPoint(latitude, longitude).Validate("fromPoint"));
    [Fact] public void Whitespace_comment_becomes_null_and_timestamps_are_utc()
    {
        var now = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(3));
        var request = RideRequest.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), new(49.8, 24), new(49.85, 24.05), now.AddHours(1), 1, 0, "  \n  ", now);
        Assert.Null(request.Comment); Assert.Equal(TimeSpan.Zero, request.DepartureAt.Offset); Assert.Equal(TimeSpan.Zero, request.CreatedAt.Offset);
    }
}

[Collection("postgres")]
public sealed class RideRequestApiTests(PostgresFixture fixture)
{
    private static long sequence = 50000;
    private static CreateRideRequestRequest Input(string? comment = "  Біля Гелікону, ближче до входу.  ") =>
        new(LocationSeed.All[7].Id, LocationSeed.All[8].Id, DateTimeOffset.UtcNow.AddDays(2), 1, 75.5m, comment);
    private static async Task<ProfileDto> Login(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/v1/auth/telegram", new { initData = TelegramPayload.Signed(Interlocked.Increment(ref sequence)) });
        response.EnsureSuccessStatusCode(); return (await response.Content.ReadFromJsonAsync<ProfileDto>())!;
    }
    private static HttpClient Client(WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") }); client.DefaultRequestHeaders.Add("X-PoDorozi", "1"); return client;
    }
    [PostgresFact] public async Task Guests_cannot_publish_or_read_passenger_requests()
    {
        using var client = fixture.Client();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/ride-requests", Input())).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/ride-requests")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"/api/v1/ride-requests/{Guid.NewGuid()}")).StatusCode);
    }
    [PostgresFact] public async Task Comment_points_and_owner_persist_and_driver_can_review_details()
    {
        using var factory = fixture.Factory.WithWebHostBuilder(_ => { }); using var passenger = Client(factory); using var driver = Client(factory);
        var owner = await Login(passenger); await Login(driver);
        var response = await passenger.PostAsJsonAsync("/api/v1/ride-requests", Input()); Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var request = (await response.Content.ReadFromJsonAsync<RideRequestDto>())!;
        Assert.Equal(owner.Id, request.Passenger.Id); Assert.Equal("Біля Гелікону, ближче до входу.", request.Comment); Assert.Equal(75.5m, request.PricePerSeat);
        Assert.NotNull(request.From.Latitude); Assert.NotNull(request.To.Longitude);
        var details = await driver.GetFromJsonAsync<RideRequestDto>($"/api/v1/ride-requests/{request.Id}"); Assert.Equal(request.Comment, details!.Comment);
        var feed = await driver.GetFromJsonAsync<PageDto<RideRequestDto>>($"/api/v1/ride-requests?fromLocationId={Input().FromLocationId}&minSeats=1&pageSize=1"); Assert.NotEmpty(feed!.Items);
        var mine = await passenger.GetFromJsonAsync<PageDto<RideRequestDto>>("/api/v1/users/me/ride-requests"); Assert.Contains(mine!.Items, r => r.Id == request.Id);
        await using var db = fixture.Context(); var stored = await db.RideRequests.SingleAsync(x => x.Id == request.Id);
        Assert.Equal(request.Comment, stored.Comment); Assert.Equal(owner.Id, stored.PassengerId); Assert.Equal(request.From.Latitude, stored.FromLatitude);
    }
    [PostgresFact] public async Task Invalid_comment_date_price_seats_and_map_points_are_rejected()
    {
        using var factory = fixture.Factory.WithWebHostBuilder(_ => { }); using var client = Client(factory); var owner = await Login(client);
        foreach (var input in new[] { Input(new string('а', 301)), Input() with { DepartureAt = DateTimeOffset.UtcNow.AddMinutes(-1) },
            Input() with { PricePerSeat = -1 }, Input() with { Seats = 0 }, Input() with { FromPoint = new(50.45, 30.52) },
            Input() with { FromPoint = new(49.8, 24), ToPoint = new(49.8, 24) }, Input() with { ToLocationId = Guid.NewGuid() } })
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/ride-requests", input)).StatusCode);
        await using var db = fixture.Context(); Assert.False(await db.RideRequests.AnyAsync(x => x.PassengerId == owner.Id));
    }
    [PostgresFact] public async Task Only_owner_can_close_request_and_forged_identity_is_rejected()
    {
        using var factory = fixture.Factory.WithWebHostBuilder(_ => { }); using var owner = Client(factory); using var other = Client(factory);
        await Login(owner); await Login(other);
        var response = await owner.PostAsJsonAsync("/api/v1/ride-requests", Input()); var request = (await response.Content.ReadFromJsonAsync<RideRequestDto>())!;
        var url = $"/api/v1/ride-requests/{request.Id}/cancel";
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsync(url, null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsync(url, null)).StatusCode);
        var history = await owner.GetFromJsonAsync<PageDto<RideRequestDto>>("/api/v1/users/me/ride-requests?period=past"); Assert.Contains(history!.Items, r => r.Id == request.Id && r.Status == "Cancelled");
        var forged = await owner.PostAsJsonAsync("/api/v1/ride-requests", new { passengerId = Guid.NewGuid(), fromLocationId = Input().FromLocationId });
        Assert.Equal(HttpStatusCode.BadRequest, forged.StatusCode);
    }
    [PostgresFact] public async Task Additive_migration_preserves_existing_user_and_trip()
    {
        var databaseName = $"podorozi_test_upgrade_{Guid.NewGuid():N}";
        var adminConnection = new NpgsqlConnectionStringBuilder(fixture.Connection) { Database = "postgres" }.ConnectionString;
        await using var admin = new NpgsqlConnection(adminConnection); await admin.OpenAsync();
        await using (var create = new NpgsqlCommand($"CREATE DATABASE \"{databaseName}\"", admin)) await create.ExecuteNonQueryAsync();
        var connection = new NpgsqlConnectionStringBuilder(fixture.Connection) { Database = databaseName }.ConnectionString;
        try
        {
            await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connection).Options);
            await db.GetService<IMigrator>().MigrateAsync("20261027102320_InitialCreate");
            // Use SQL shaped to the OLD schema before the new mapped columns exist.
            var userId = Guid.NewGuid(); var tripId = Guid.NewGuid(); var departure = DateTimeOffset.UtcNow.AddDays(2);
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO \"Users\" (\"Id\",\"DisplayName\",\"CreatedAt\",\"UpdatedAt\") VALUES ({userId},{"Збережений профіль"},{DateTimeOffset.UtcNow},{DateTimeOffset.UtcNow})");
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO \"Trips\" (\"Id\",\"DriverId\",\"FromLocationId\",\"ToLocationId\",\"DepartureAt\",\"Seats\",\"PricePerSeat\",\"Status\",\"CreatedAt\",\"Notes\") VALUES ({tripId},{userId},{LocationSeed.All[0].Id},{LocationSeed.All[1].Id},{departure},{3},{42.5m},{"Published"},{DateTimeOffset.UtcNow},{"Не змінювати"})");
            await db.Database.MigrateAsync();
            Assert.Equal("Збережений профіль", (await db.Users.SingleAsync(x => x.Id == userId)).DisplayName);
            var trip = await db.Trips.SingleAsync(x => x.Id == tripId); Assert.Equal("Не змінювати", trip.Notes); Assert.Equal(42.5m, trip.PricePerSeat);
            Assert.Equal(18, await db.Locations.CountAsync(x => x.Latitude != null && x.Longitude != null)); Assert.Empty(await db.RideRequests.ToListAsync());
        }
        finally
        {
            NpgsqlConnection.ClearAllPools(); await using var drop = new NpgsqlCommand($"DROP DATABASE \"{databaseName}\" WITH (FORCE)", admin); await drop.ExecuteNonQueryAsync();
        }
    }
}
