using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PoDorozi.Domain;
namespace PoDorozi.Infrastructure.Persistence;

public sealed class BookingConfiguration : IEntityTypeConfiguration<Booking>
{
    public void Configure(EntityTypeBuilder<Booking> b)
    {
        b.HasKey(x => x.Id); b.Property(x => x.Status).HasConversion<string>().HasMaxLength(16); b.Property(x => x.Message).HasMaxLength(500);
        b.Property(x => x.PickupState).HasMaxLength(16).HasDefaultValue("Waiting");
        b.HasOne(x => x.Trip).WithMany().HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Passenger).WithMany().HasForeignKey(x => x.PassengerId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TripId, x.PassengerId }).IsUnique();
        b.HasIndex(x => new { x.PassengerId, x.SubmissionKey }).IsUnique();
        b.HasIndex(x => new { x.TripId, x.Status }); b.HasIndex(x => new { x.PassengerId, x.CreatedAt });
        b.ToTable("Bookings", t => t.HasCheckConstraint("CK_Bookings_Seats", "\"Seats\" BETWEEN 1 AND 8"));
    }
}
public sealed class TripOfferConfiguration : IEntityTypeConfiguration<TripOffer>
{
    public void Configure(EntityTypeBuilder<TripOffer> b)
    {
        b.HasKey(x => x.Id); b.Property(x => x.Status).HasConversion<string>().HasMaxLength(16); b.Property(x => x.Message).HasMaxLength(500);
        b.HasOne(x => x.Trip).WithMany().HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.RideRequest).WithMany().HasForeignKey(x => x.RideRequestId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Booking>().WithMany().HasForeignKey(x => x.BookingId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TripId, x.RideRequestId }).IsUnique();
        b.HasIndex(x => new { x.RideRequestId, x.Status });
    }
}
public sealed class ConversationConfiguration : IEntityTypeConfiguration<Conversation>
{
    public void Configure(EntityTypeBuilder<Conversation> b)
    {
        b.HasKey(x => x.Id); b.HasIndex(x => new { x.TripId, x.PassengerId }).IsUnique();
        b.HasOne(x => x.Trip).WithMany().HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Passenger).WithMany().HasForeignKey(x => x.PassengerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.RideRequest).WithMany().HasForeignKey(x => x.RideRequestId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Driver).WithMany().HasForeignKey(x => x.DriverId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.RequestOfferStatus).HasConversion<string>().HasMaxLength(16);
        b.HasIndex(x => new { x.RideRequestId, x.DriverId }).IsUnique();
        b.ToTable("Conversations", t => t.HasCheckConstraint("CK_Conversations_Context",
            "(\"TripId\" IS NOT NULL AND \"RideRequestId\" IS NULL AND \"DriverId\" IS NULL AND \"RequestOfferStatus\" IS NULL) OR (\"TripId\" IS NULL AND \"RideRequestId\" IS NOT NULL AND \"DriverId\" IS NOT NULL AND \"DriverId\" <> \"PassengerId\" AND \"RequestOfferStatus\" IS NOT NULL AND \"RequestOfferStatus\" IN ('Draft','Pending','Accepted','Rejected'))"));
    }
}
public sealed class MessageConfiguration : IEntityTypeConfiguration<Message>
{
    public void Configure(EntityTypeBuilder<Message> b)
    {
        b.HasKey(x => x.Id); b.Property(x => x.Text).HasMaxLength(1000).IsRequired();
        b.HasOne(x => x.Conversation).WithMany().HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Sender).WithMany().HasForeignKey(x => x.SenderId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.ConversationId, x.CreatedAt, x.Id });
        b.HasIndex(x => new { x.SenderId, x.SubmissionKey }).IsUnique(); b.HasIndex(x => new { x.SenderId, x.CreatedAt });
    }
}
public sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> b)
    {
        b.HasKey(x => x.Id); b.Property(x => x.Text).HasMaxLength(300); b.Property(x => x.Target).HasMaxLength(100);
        b.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.UserId, x.CreatedAt });
        b.Property(x => x.DedupKey).HasMaxLength(100); b.HasIndex(x => new { x.UserId, x.DedupKey }).IsUnique();
    }
}
public sealed class NotificationOutboxConfiguration : IEntityTypeConfiguration<NotificationOutbox>
{
    public void Configure(EntityTypeBuilder<NotificationOutbox> b)
    {
        b.HasKey(x => x.Id); b.Property(x => x.PermanentError).HasMaxLength(100);
        b.HasOne(x => x.Notification).WithMany().HasForeignKey(x => x.NotificationId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.NotificationId).IsUnique();
        b.HasIndex(x => x.AvailableAt).HasFilter("\"DeliveredAt\" IS NULL AND \"PermanentError\" IS NULL");
    }
}
public sealed class UserBlockConfiguration : IEntityTypeConfiguration<UserBlock>
{
    public void Configure(EntityTypeBuilder<UserBlock> b)
    {
        b.HasKey(x => new { x.UserId, x.TargetId });
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.TargetId).OnDelete(DeleteBehavior.Restrict);
    }
}
