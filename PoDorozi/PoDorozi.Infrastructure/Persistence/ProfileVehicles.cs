using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using PoDorozi.Application;
using PoDorozi.Domain;
namespace PoDorozi.Infrastructure.Persistence;

public sealed partial class ProfileVehicles(AppDbContext db, IIdentityService identity, TimeProvider clock) : IProfileVehicles
{
    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_]{4,31}$", RegexOptions.CultureInvariant)] private static partial Regex UsernamePattern();
    public static string? ContactUrl(string? username, bool permitted) => permitted && username is not null && UsernamePattern().IsMatch(username)
        ? "https://t.me/" + Uri.EscapeDataString(username) : null;
    public async Task<ProfileDto> Preferences(Guid userId, PreferencesInput input, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await AccountGuard.Lock(db, [userId], false, ct);
        District? district = null;
        if (input.PreferredDistrict is not null)
        {
            if (!Enum.TryParse<District>(input.PreferredDistrict, out var parsed) || !Enum.IsDefined(parsed) || parsed.ToString() != input.PreferredDistrict)
                throw new OperationException(400, "Оберіть район зі списку.");
            district = parsed;
        }
        var user = await db.Users.SingleAsync(x => x.Id == userId, ct);
        if (input.PreferredNavigation is not (null or "GoogleMaps" or "Waze")) throw new OperationException(400,"Оберіть Google Maps або Waze.");
        if (input.PreferredNavigation != null) user.PreferredNavigation = input.PreferredNavigation;
        user.PreferredDistrict = district; user.AllowTelegramContact = input.AllowTelegramContact;
        user.NotificationsEnabled = input.NotificationsEnabled; user.UpdatedAt = clock.GetUtcNow(); await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct); return (await identity.Profile(userId, ct))!;
    }
    public async Task<PublicProfileDto> PublicProfile(Guid viewer, Guid target, CancellationToken ct)
    {
        var u = await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Id == target, ct) ?? throw new OperationException(404, "Профіль не знайдено.");
        if (u.IsDeleted || (u.DeletionRequestedAt != null && target != viewer)) return new(u.Id, u.IsDeleted ? "Видалений користувач" : "Профіль недоступний", null, null, [], false);
        var blocked = await db.UserBlocks.AnyAsync(b => (b.UserId == viewer && b.TargetId == target) || (b.UserId == target && b.TargetId == viewer), ct);
        var vehicles = await db.Vehicles.Where(v => v.OwnerId == target && !v.Archived).Select(v => new VehicleDto(v.Make, v.Model, v.Color, v.Year)).ToListAsync(ct);
        return new(u.Id, u.DisplayName, u.PhotoUrl, ContactUrl(u.Username, u.AllowTelegramContact && !blocked), vehicles, blocked);
    }
    public async Task<IReadOnlyList<OwnedVehicleDto>> Vehicles(Guid owner, CancellationToken ct) =>
        (await db.Vehicles.AsNoTracking().Where(x => x.OwnerId == owner).OrderBy(x => x.Archived).ThenBy(x => x.CreatedAt).ToListAsync(ct)).Select(Dto).ToList();
    private static OwnedVehicleDto Dto(Vehicle v) => new(v.Id, v.Make, v.Model, v.Color, v.Year, v.LicensePlate, v.PassengerSeats, v.Archived, v.CreatedAt, v.UpdatedAt);
    public async Task<OwnedVehicleDto> SaveVehicle(Guid owner, Guid? id, VehicleInput input, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(input.Make) || input.Make.Trim().Length > 80 || string.IsNullOrWhiteSpace(input.Model) || input.Model.Trim().Length > 80 || input.Color?.Trim().Length > 40 || input.LicensePlate?.Trim().Length > 20 || input.PassengerSeats is < 1 or > 8 || (input.Year.HasValue && (input.Year < 1950 || input.Year > clock.GetUtcNow().Year + 1)))
            throw new OperationException(400, "Перевірте марку, модель, рік (від 1950), колір, номер (до 20 символів) і кількість місць (1–8).");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await AccountGuard.Lock(db, [owner], false, ct);
        var v = id is {} key ? await db.Vehicles.FromSqlInterpolated($"SELECT * FROM \"Vehicles\" WHERE \"Id\" = {key} FOR UPDATE").SingleOrDefaultAsync(ct) : new Vehicle { OwnerId = owner, CreatedAt = clock.GetUtcNow() };
        if (v is null || v.OwnerId != owner || v.Archived) throw new OperationException(404, "Активне авто не знайдено.");
        if (id.HasValue && await db.Trips.AnyAsync(t => t.VehicleId == id && t.Status == TripStatus.Published && t.DepartureAt > clock.GetUtcNow() && t.Seats > input.PassengerSeats, ct))
            throw new OperationException(409, "У майбутній поїздці запропоновано більше місць. Не можна зменшити місткість авто.");
        v.Make = input.Make.Trim(); v.Model = input.Model.Trim(); v.Color = MobilityRules.Text(input.Color, 40);
        v.Year = input.Year; v.LicensePlate = MobilityRules.Text(input.LicensePlate, 20); v.PassengerSeats = input.PassengerSeats; v.UpdatedAt = clock.GetUtcNow();
        if (!id.HasValue) db.Vehicles.Add(v); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return Dto(v);
    }
    public async Task ArchiveVehicle(Guid owner, Guid id, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await AccountGuard.Lock(db, [owner], true, ct);
        var v = await db.Vehicles.FromSqlInterpolated($"SELECT * FROM \"Vehicles\" WHERE \"Id\" = {id} FOR UPDATE").SingleOrDefaultAsync(ct);
        if (v is null || v.OwnerId != owner) throw new OperationException(404, "Авто не знайдено.");
        v.Archived = true; v.UpdatedAt = clock.GetUtcNow(); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
    public async Task Block(Guid owner, Guid target, bool blocked, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await AccountGuard.Lock(db, [owner, target], true, ct);
        if (owner == target || !await db.Users.AnyAsync(u => u.Id == target, ct)) throw new OperationException(400, "Оберіть іншого учасника.");
        // Conflict-safe insert for repeated taps.
        if (blocked) await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO \"UserBlocks\" (\"UserId\", \"TargetId\") VALUES ({owner}, {target}) ON CONFLICT DO NOTHING", ct);
        else await db.UserBlocks.Where(b => b.UserId == owner && b.TargetId == target).ExecuteDeleteAsync(ct);
        await tx.CommitAsync(ct);
    }
}
internal static class MobilityRules
{
    public static string? Text(string? value, int max)
    {
        var text = value?.Trim(); if (text?.Length > max) throw new OperationException(400, $"Текст має містити не більше {max} символів.");
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }
    public static void Page(int page) { if (page is < 1 or > 10000) throw new OperationException(400, "Некоректна сторінка."); }
    public static void Notify(AppDbContext db, Guid user, string text, string target, DateTimeOffset now)
    {
        var n = new Notification { UserId = user, Text = text, Target = target, CreatedAt = now };
        db.Notifications.Add(n); db.NotificationOutbox.Add(new NotificationOutbox { Notification = n, AvailableAt = now });
    }
    public static async Task Unblocked(AppDbContext db, Guid a, Guid b, CancellationToken ct)
    {
        if (await db.UserBlocks.AnyAsync(x => (x.UserId == a && x.TargetId == b) || (x.UserId == b && x.TargetId == a), ct))
            throw new OperationException(403, "Взаємодія з цим учасником обмежена.");
    }
}
