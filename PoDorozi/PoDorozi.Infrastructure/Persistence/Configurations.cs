using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PoDorozi.Domain;

namespace PoDorozi.Infrastructure.Persistence;

public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> b)
    {
        b.HasKey(x => x.Id);
        b.Property(x => x.DisplayName).HasMaxLength(200).IsRequired();
        b.Property(x => x.Username).HasMaxLength(64);
        b.Property(x => x.PhotoUrl).HasMaxLength(2048);
        b.Property(x => x.PreferredNavigation).HasMaxLength(16).HasDefaultValue("GoogleMaps");
        b.Property(x => x.PreferredDistrict).HasConversion<string>().HasMaxLength(24);
    }
}
public sealed class ExternalLoginConfiguration : IEntityTypeConfiguration<ExternalLogin>
{
    public void Configure(EntityTypeBuilder<ExternalLogin> b)
    {
        b.HasKey(x => x.Id);
        b.Property(x => x.Provider).HasMaxLength(32).IsRequired();
        b.Property(x => x.ProviderUserId).HasMaxLength(128).IsRequired();
        b.HasIndex(x => new { x.Provider, x.ProviderUserId }).IsUnique();
        b.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
public sealed class VehicleConfiguration : IEntityTypeConfiguration<Vehicle>
{
    public void Configure(EntityTypeBuilder<Vehicle> b)
    {
        b.HasKey(x => x.Id);
        b.Property(x => x.Make).HasMaxLength(80).IsRequired();
        b.Property(x => x.Model).HasMaxLength(80).IsRequired();
        b.Property(x => x.Color).HasMaxLength(40);
        b.Property(x => x.LicensePlate).HasMaxLength(20);
        b.Property(x => x.PassengerSeats).HasDefaultValue(8);
        b.Property(x => x.CreatedAt).HasDefaultValue(DateTimeOffset.UnixEpoch);
        b.Property(x => x.UpdatedAt).HasDefaultValue(DateTimeOffset.UnixEpoch);
        b.HasIndex(x => new { x.OwnerId, x.Archived });
        b.ToTable("Vehicles", t => t.HasCheckConstraint("CK_Vehicles_Seats", "\"PassengerSeats\" BETWEEN 1 AND 8"));
        b.HasOne(x => x.Owner).WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
    }
}
public sealed class LocationConfiguration : IEntityTypeConfiguration<Location>
{
    public void Configure(EntityTypeBuilder<Location> b)
    {
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(120).IsRequired();
        b.Property(x => x.Area).HasMaxLength(120).IsRequired();
        b.Property(x => x.CoordinateSource).HasMaxLength(250);
        b.Property(x => x.District).HasConversion<string>().HasMaxLength(24);
        b.HasIndex(x => x.District);
        b.HasIndex(x => new { x.Name, x.Area }).IsUnique();
        b.HasData(LocationSeed.All);
    }
}
public static class LocationSeed
{
    public static readonly Location[] All = [
        L(1, "Центр", "Львів"), L(2, "Сихів", "Львів"), L(3, "Франківський район", "Львів"),
        L(4, "Залізничний вокзал", "Львів"), L(5, "Левандівка", "Львів"), L(6, "Рясне", "Львів"),
        L(7, "Підзамче", "Львів"), L(8, "Наукова", "Львів"), L(9, "Винники", "Львівська громада"),
        L(10, "Брюховичі", "Львівська громада"), L(11, "Рудне", "Львівська громада"),
        L(12, "Сокільники", "Львівська область"), L(13, "Зимна Вода", "Львівська область"),
        L(14, "Дубляни", "Львівська громада"), L(15, "Городок", "Львівська область"),
        L(16, "Жовква", "Львівська область"), L(17, "Пустомити", "Львівська область"), L(18, "Личаків", "Львів") ];
    private static Location L(int id, string name, string area) => new()
    {
        Id = Guid.Parse($"10000000-0000-0000-0000-{id:000000000000}"), Name = name, Area = area,
        Latitude = LocationCoordinates.Get(id)?.Latitude, Longitude = LocationCoordinates.Get(id)?.Longitude,
        CoordinateSource = LocationCoordinates.Get(id)?.Source
        , District = id switch { 18 => District.Lychakivskyi, 1 => District.Halytskyi, 2 => District.Sykhivskyi, 3 or 8 => District.Frankivskyi,
            4 or 5 => District.Zaliznychnyi, 6 or 7 => District.Shevchenkivskyi, _ => null }
    };
}
public sealed class TripConfiguration : IEntityTypeConfiguration<Trip>
{
    public void Configure(EntityTypeBuilder<Trip> b)
    {
        b.ToTable("Trips", t => {
            t.HasCheckConstraint("CK_Trips_Seats", "\"Seats\" BETWEEN 1 AND 8");
            t.HasCheckConstraint("CK_Trips_Price", "\"PricePerSeat\" BETWEEN 0 AND 5000");
            t.HasCheckConstraint("CK_Trips_Route", "\"FromLocationId\" <> \"ToLocationId\"");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.PricePerSeat).HasPrecision(10, 2);
        b.Property(x => x.Notes).HasMaxLength(1000);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.HasOne(x => x.Driver).WithMany().HasForeignKey(x => x.DriverId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.FromLocation).WithMany().HasForeignKey(x => x.FromLocationId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.ToLocation).WithMany().HasForeignKey(x => x.ToLocationId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Vehicle).WithMany().HasForeignKey(x => x.VehicleId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.RoutePlan).WithOne().HasForeignKey<Trip>(x => x.RoutePlanId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.Status, x.DepartureAt });
        b.HasIndex(x => new { x.FromLocationId, x.ToLocationId, x.DepartureAt });
        b.HasIndex(x => new { x.DriverId, x.DepartureAt });
    }
}
public sealed class RideRequestConfiguration : IEntityTypeConfiguration<RideRequest>
{
    public void Configure(EntityTypeBuilder<RideRequest> b)
    {
        b.HasKey(x => x.Id);
        b.Property(x => x.Comment).HasMaxLength(300);
        b.Property(x => x.PricePerSeat).HasPrecision(10, 2);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.HasOne(x => x.Passenger).WithMany().HasForeignKey(x => x.PassengerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.FromLocation).WithMany().HasForeignKey(x => x.FromLocationId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.ToLocation).WithMany().HasForeignKey(x => x.ToLocationId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.Status, x.DepartureAt });
        b.HasIndex(x => new { x.PassengerId, x.DepartureAt });
        b.HasIndex(x => new { x.FromLocationId, x.ToLocationId, x.DepartureAt });
        b.ToTable("RideRequests", t => {
            t.HasCheckConstraint("CK_RideRequests_Seats", "\"Seats\" BETWEEN 1 AND 8");
            t.HasCheckConstraint("CK_RideRequests_Price", "\"PricePerSeat\" BETWEEN 0 AND 5000");
            t.HasCheckConstraint("CK_RideRequests_Route", "\"FromLocationId\" <> \"ToLocationId\"");
            t.HasCheckConstraint("CK_RideRequests_Geo", "\"FromLatitude\" BETWEEN 49.55 AND 50.15 AND \"ToLatitude\" BETWEEN 49.55 AND 50.15 AND \"FromLongitude\" BETWEEN 23.55 AND 24.4 AND \"ToLongitude\" BETWEEN 23.55 AND 24.4");
        });
    }
}
public sealed class SessionConfiguration : IEntityTypeConfiguration<AppSession>
{
    public void Configure(EntityTypeBuilder<AppSession> b)
    {
        b.HasKey(x => x.Id);
        b.Property(x => x.TokenHash).HasMaxLength(64).IsRequired();
        b.HasIndex(x => x.TokenHash).IsUnique();
        b.HasIndex(x => x.AbsoluteExpiresAt);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
