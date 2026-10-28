using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using PoDorozi.Domain;
using PoDorozi.Infrastructure.Persistence;
using Xunit;
namespace PoDorozi.Tests;

public sealed class RequestProposalMigrationTests
{
    [PostgresFact] public async Task Upgrade_preserves_legacy_threads_and_down_refuses_to_destroy_request_history()
    {
        var admin = Environment.GetEnvironmentVariable("PODOROZI_TEST_POSTGRES")!;
        var name = "podorozi_test_upgrade_" + Guid.NewGuid().ToString("N");
        await using var connection = new NpgsqlConnection(admin); await connection.OpenAsync();
        await using (var create = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", connection)) await create.ExecuteNonQueryAsync();
        try {
            var target = new NpgsqlConnectionStringBuilder(admin) { Database = name }.ConnectionString;
            await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(target).Options);
            var migrator = db.GetService<IMigrator>();
            const string previous = "20261027191037_RoadRoutesAndActiveTrips";
            await migrator.MigrateAsync(previous);
            var now = DateTimeOffset.UtcNow; var driver = new User { DisplayName = "Driver", CreatedAt = now, UpdatedAt = now };
            var passenger = new User { DisplayName = "Passenger", CreatedAt = now, UpdatedAt = now };
            db.Users.AddRange(driver, passenger);
            var t = Trip.Create(driver.Id, LocationSeed.All[0].Id, LocationSeed.All[1].Id, now.AddDays(2), 3, 50, "preserved", null, now);
            db.Trips.Add(t); await db.SaveChangesAsync();
            var legacy = Guid.NewGuid(); var message = Guid.NewGuid(); var key = Guid.NewGuid();
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO \"Conversations\" (\"Id\",\"TripId\",\"PassengerId\",\"CreatedAt\") VALUES ({legacy},{t.Id},{passenger.Id},{now})");
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO \"Messages\" (\"Id\",\"ConversationId\",\"SenderId\",\"SubmissionKey\",\"Text\",\"CreatedAt\") VALUES ({message},{legacy},{passenger.Id},{key},{"preserved text"},{now})");
            await migrator.MigrateAsync();
            var saved = await db.Conversations.SingleAsync(c => c.Id == legacy); Assert.Equal(t.Id, saved.TripId); Assert.Null(saved.RequestOfferStatus); Assert.Null(saved.RideRequestId);
            Assert.Equal("preserved text", (await db.Messages.SingleAsync(m => m.Id == message)).Text);
            var r = RideRequest.Create(passenger.Id, t.FromLocationId, t.ToLocationId, new(49.84,24.03), new(49.85,24.04), now.AddDays(2), 1, 0, null, now);
            db.RideRequests.Add(r); var proposal = new Conversation { RideRequestId = r.Id, DriverId = driver.Id, PassengerId = passenger.Id, RequestOfferStatus = RequestOfferStatus.Draft, CreatedAt = now };
            db.Conversations.Add(proposal); await db.SaveChangesAsync();
            var error = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(previous));
            Assert.Equal("P0001", error.SqlState);
            Assert.True(await db.Conversations.AnyAsync(c => c.Id == proposal.Id)); Assert.True(await db.Messages.AnyAsync(m => m.Id == message));
        }
        finally {
            NpgsqlConnection.ClearAllPools();
            await using var drop = new NpgsqlCommand($"DROP DATABASE \"{name}\" WITH (FORCE)", connection); await drop.ExecuteNonQueryAsync();
        }
    }
}
