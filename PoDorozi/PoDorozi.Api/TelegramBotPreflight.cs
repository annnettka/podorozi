using System.Text.Json;

namespace PoDorozi.Api;

public static class TelegramBotPreflight
{
    public sealed record Result(bool Success, string Code, string Stage);
    public static async Task<Result> Check(IConfiguration configuration, HttpClient client)
    {
        var token = configuration["Telegram:BotToken"];
        var expected = configuration["Telegram:BotUsername"]?.TrimStart('@');
        if (string.IsNullOrWhiteSpace(token) || !System.Text.RegularExpressions.Regex.IsMatch(token, @"^[0-9]+:[A-Za-z0-9_-]+$", System.Text.RegularExpressions.RegexOptions.CultureInvariant) ||
            string.IsNullOrWhiteSpace(expected) || expected.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_'))
            return new(false, "TELEGRAM_BOT_CONFIGURATION_INVALID", "configuration");
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            // Fresh HttpClient without HTTP loggers. Never print this URI or the response body.
            using var response = await client.GetAsync(new Uri($"https://api.telegram.org/bot{token}/getMe"), HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (response.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.BadRequest)
                return new(false, "TELEGRAM_BOT_CONFIGURATION_INVALID", "bot_token_rejected");
            if (!response.IsSuccessStatusCode) return new(false, "AUTH_REQUEST_FAILED", "bot_api_unavailable");
            if (response.Content.Headers.ContentLength > 65536) return new(false, "AUTH_REQUEST_FAILED", "bot_response");
            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            var buffer = new byte[65537];
            var length = 0;
            while (length < buffer.Length)
            {
                var read = await stream.ReadAsync(buffer.AsMemory(length), timeout.Token);
                if (read == 0) break;
                length += read;
            }
            if (length > 65536) return new(false, "AUTH_REQUEST_FAILED", "bot_response");
            using var body = JsonDocument.Parse(buffer.AsMemory(0, length));
            var ok = body.RootElement.TryGetProperty("ok", out var flag) && flag.ValueKind == JsonValueKind.True;
            var matches = ok && body.RootElement.TryGetProperty("result", out var result) &&
                result.TryGetProperty("is_bot", out var isBot) && isBot.ValueKind == JsonValueKind.True &&
                result.TryGetProperty("username", out var username) && string.Equals(username.GetString(), expected, StringComparison.OrdinalIgnoreCase);
            return matches ? new(true, "BOT_IDENTITY_VERIFIED", "bot_identity") : new(false, "TELEGRAM_BOT_CONFIGURATION_INVALID", "bot_identity_mismatch");
        }
        catch (Exception)
        { return new(false, "AUTH_REQUEST_FAILED", "bot_api_unavailable"); }
    }
}
