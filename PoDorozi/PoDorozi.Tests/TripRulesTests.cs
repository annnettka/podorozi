using PoDorozi.Application;
using PoDorozi.Domain;
using Xunit;

namespace PoDorozi.Tests;

public sealed class TripRulesTests
{
    private readonly DateTimeOffset now = DateTimeOffset.UtcNow;
    private Trip Create(int seats = 3, decimal price = 0, DateTimeOffset? departure = null) =>
        Trip.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), departure ?? now.AddHours(1), seats, price, null, null, now);
    [Theory] [InlineData(0)] [InlineData(-1)] [InlineData(9)]
    public void Invalid_seats_rejected(int seats) => Assert.Throws<RuleViolationException>(() => Create(seats: seats));
    [Theory] [InlineData(-1)] [InlineData(5001)] [InlineData(0.001)]
    public void Invalid_prices_rejected(double value) => Assert.Throws<RuleViolationException>(() => Create(price: (decimal)value));
    [Fact] public void Past_departure_rejected() => Assert.Throws<RuleViolationException>(() => Create(departure: now.AddMinutes(-1)));
    [Fact] public void Too_distant_departure_rejected() => Assert.Throws<RuleViolationException>(() => Create(departure: now.AddDays(91)));
    [Fact] public void Same_route_endpoints_rejected()
    {
        var id = Guid.NewGuid(); Assert.Throws<RuleViolationException>(() => Trip.Create(Guid.NewGuid(), id, id, now.AddHours(1), 3, 0, null, null, now));
    }
    [Fact] public void Created_trip_has_utc_timestamp_and_published_status()
    {
        var trip = Create(price: 12.50m, departure: now.AddHours(1).ToOffset(TimeSpan.FromHours(3)));
        Assert.Equal(TimeSpan.Zero, trip.DepartureAt.Offset); Assert.Equal(TripStatus.Published, trip.Status); Assert.Equal(12.50m, trip.PricePerSeat);
    }
    [Fact] public void Invalid_pagination_rejected() => Assert.Throws<RuleViolationException>(() => new TripFilter(PageSize: 100).Validate());
}
