using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NpgsqlTypes;
using PoDorozi.Domain;
namespace PoDorozi.Infrastructure.Persistence;

public sealed class RoutePlanConfiguration : IEntityTypeConfiguration<RoutePlan>
{
    public void Configure(EntityTypeBuilder<RoutePlan> b)
    {
        b.HasKey(x => x.Id); b.Property(x => x.Provider).HasMaxLength(32); b.Property(x => x.GeometryJson).HasColumnType("jsonb");
        b.HasOne<User>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Waypoints).WithOne().HasForeignKey(x => x.RoutePlanId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(x => x.Segments).WithOne().HasForeignKey(x => x.RoutePlanId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => x.ExpiresAt); b.HasIndex(x => x.OwnerId);
        b.ToTable("RoutePlans", t => t.HasCheckConstraint("CK_RoutePlans_Estimates", "\"DistanceMeters\" > 0 AND \"DurationSeconds\" > 0 AND \"MaxDetourMinutes\" BETWEEN 0 AND 30"));
    }
}
public sealed class RouteWaypointConfiguration : IEntityTypeConfiguration<RouteWaypoint>
{
    public void Configure(EntityTypeBuilder<RouteWaypoint> b) { b.HasKey(x => new { x.RoutePlanId, x.Order }); b.Property(x => x.Label).HasMaxLength(120); }
}
public sealed class RouteSegmentConfiguration : IEntityTypeConfiguration<RouteSegment>
{
    public void Configure(EntityTypeBuilder<RouteSegment> b)
    {
        b.HasKey(x => new { x.RoutePlanId, x.Order });
        b.Property<NpgsqlBox>("Bounds").HasColumnType("box").HasComputedColumnSql("box(point(\"MinLongitude\", \"MinLatitude\"), point(\"MaxLongitude\", \"MaxLatitude\"))", stored: true);
        b.HasIndex("Bounds").HasMethod("gist");
    }
}
public sealed class TripPositionConfiguration : IEntityTypeConfiguration<TripPosition>
{
    public void Configure(EntityTypeBuilder<TripPosition> b) { b.HasKey(x => x.TripId); b.HasOne<Trip>().WithOne().HasForeignKey<TripPosition>(x => x.TripId).OnDelete(DeleteBehavior.Cascade); b.HasIndex(x => x.ReceivedAt); }
}
