using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PoDorozi.Infrastructure.Persistence;
namespace PoDorozi.Infrastructure;

public sealed record DeliveryResult(bool Success, string? PermanentError = null, int? RetryAfterSeconds = null);
public sealed partial class TelegramDelivery(HttpClient http, IConfiguration config)
{
    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_]{4,31}$", RegexOptions.CultureInvariant)] private static partial Regex Username();
    public static string? DeepLink(string? bot, string? app, string target)
    {
        var parts = target.Split('_', 2);
        if (bot is null || !Username().IsMatch(bot) || parts.Length != 2 || parts[0] is not ("booking" or "offer" or "conversation") || !Guid.TryParse(parts[1], out var id)) return null;
        if (!string.IsNullOrEmpty(app) && !Regex.IsMatch(app, "^[A-Za-z0-9_]{1,64}$")) return null;
        return $"https://t.me/{Uri.EscapeDataString(bot)}{(string.IsNullOrEmpty(app) ? "" : "/" + Uri.EscapeDataString(app))}?startapp={parts[0]}_{id:D}";
    }
    public async Task<DeliveryResult> Send(string chatId, string text, string target, CancellationToken ct)
    {
        var token = config["Telegram:BotToken"];
        if (string.IsNullOrWhiteSpace(token)) return new(false, "bot_not_configured");
        var link = DeepLink(config["Telegram:BotUsername"], config["Telegram:MiniAppShortName"], target);
        if (link is null) return new(false, "mini_app_link_not_configured");
        try
        {
            using var response = await http.PostAsJsonAsync($"https://api.telegram.org/bot{token}/sendMessage", new {
                chat_id = chatId, text, disable_notification = false,
                reply_markup = new { inline_keyboard = new[] { new[] { new { text = "Відкрити ПоДорозі", url = link } } } }
            }, ct);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            if (response.IsSuccessStatusCode && body.RootElement.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True) return new(true);
            var code = (int)response.StatusCode;
            if (code == 429) {
                var seconds = body.RootElement.TryGetProperty("parameters", out var p) && p.TryGetProperty("retry_after", out var r) && r.TryGetInt32(out var v) ? v : 60;
                return new(false, RetryAfterSeconds: Math.Clamp(seconds, 1, 86400));
            }
            return code is >= 400 and < 500 ? new(false, $"telegram_{code}") : new(false);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException || (e is OperationCanceledException && !ct.IsCancellationRequested)) { return new(false); }
    }
}
public sealed class NotificationWorker(IServiceScopeFactory scopes, IConfiguration config, ILogger<NotificationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Explicit deployment opt-in; integration tests never send real Telegram messages.
        if (!config.GetValue<bool>("Telegram:NotificationsEnabled")) return;
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await DeliverOne(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch { logger.LogWarning("Notification outbox unavailable; retrying. No Telegram credentials or message bodies logged."); }
            try { await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken); } catch (OperationCanceledException) { break; }
        }
    }
    public async Task DeliverOne(CancellationToken ct)
    {
        using var scope = scopes.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var now = DateTimeOffset.UtcNow;
        var row = await db.NotificationOutbox.FromSqlInterpolated($"SELECT * FROM \"NotificationOutbox\" WHERE \"DeliveredAt\" IS NULL AND \"PermanentError\" IS NULL AND \"AvailableAt\" <= {now} ORDER BY \"AvailableAt\", \"Id\" LIMIT 1 FOR UPDATE SKIP LOCKED").SingleOrDefaultAsync(ct);
        if (row is null) return;
        var n = await db.Notifications.Include(n => n.User).SingleAsync(n => n.Id == row.NotificationId, ct);
        DeliveryResult result;
        if (!n.User.NotificationsEnabled || n.User.DeletionRequestedAt != null || n.User.IsDeleted) result = new(false, "notifications_disabled");
        else {
            var chatId = await db.ExternalLogins.Where(l => l.UserId == n.UserId && l.Provider == "telegram").Select(l => l.ProviderUserId).SingleOrDefaultAsync(ct);
            result = chatId is null ? new(false, "telegram_not_linked") : await scope.ServiceProvider.GetRequiredService<TelegramDelivery>().Send(chatId, n.Text, n.Target, ct);
        }
        row.Attempts++;
        if (result.Success) row.DeliveredAt = now;
        else if (result.PermanentError is {} error) row.PermanentError = error;
        else if (row.Attempts >= 8) row.PermanentError = "retry_limit";
        else row.AvailableAt = now.AddSeconds(result.RetryAfterSeconds ?? Math.Min(900, 5 * Math.Pow(2, row.Attempts)));
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
}
