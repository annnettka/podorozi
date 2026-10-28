using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using PoDorozi.Application;

namespace PoDorozi.Infrastructure.Auth;

public sealed class TelegramOptions
{
    public string BotToken { get; set; } = "";
    public int MaxAgeSeconds { get; set; } = 300;
}

public sealed class TelegramIdentityValidator(IOptions<TelegramOptions> options, TimeProvider clock) : IExternalIdentityValidator
{
    public VerifiedIdentity Validate(string initData)
    {
        if (string.IsNullOrWhiteSpace(options.Value.BotToken))
            throw new TelegramConfigurationException();
        try
        {
            if (string.IsNullOrWhiteSpace(initData)) throw new IdentityRejectedException(stage: "init_data");
            if (initData.Length > 16384 || initData.StartsWith('?')) throw new IdentityRejectedException(stage: "format");
            // Reject malformed percent escapes, ambiguous duplicate keys and embedded line breaks.
            for (var i = 0; i < initData.Length; i++)
                if (initData[i] == '%' && (i + 2 >= initData.Length || !Uri.IsHexDigit(initData[i + 1]) || !Uri.IsHexDigit(initData[i + 2])))
                    throw new IdentityRejectedException(stage: "format");
            var fields = QueryHelpers.ParseQuery(initData);
            if (fields.Count > 32 || fields.Any(x => x.Value.Count != 1 || x.Key.Contains('\n') || x.Key.Contains('\r') ||
                x.Value.ToString().Contains('\n') || x.Value.ToString().Contains('\r'))) throw new IdentityRejectedException(stage: "format");
            if (!fields.TryGetValue("hash", out var hash) || hash.ToString().Length != 64) throw new IdentityRejectedException();
            // Bot-token HMAC includes every field except hash (including signature, if present).
            var check = string.Join('\n', fields.Where(x => x.Key != "hash").OrderBy(x => x.Key, StringComparer.Ordinal)
                .Select(x => $"{x.Key}={x.Value}"));
            var secret = HMACSHA256.HashData(Encoding.UTF8.GetBytes("WebAppData"), Encoding.UTF8.GetBytes(options.Value.BotToken));
            var expected = HMACSHA256.HashData(secret, Encoding.UTF8.GetBytes(check));
            if (!CryptographicOperations.FixedTimeEquals(expected, Convert.FromHexString(hash.ToString()))) throw new IdentityRejectedException();
            if (!fields.TryGetValue("auth_date", out var date) || !long.TryParse(date, NumberStyles.None, CultureInfo.InvariantCulture, out var unix))
                throw new IdentityRejectedException(stage: "auth_date_invalid");
            DateTimeOffset authenticatedAt;
            try { authenticatedAt = DateTimeOffset.FromUnixTimeSeconds(unix); }
            catch (ArgumentOutOfRangeException) { throw new IdentityRejectedException(stage: "auth_date_invalid"); }
            var age = clock.GetUtcNow() - authenticatedAt;
            if (age.TotalSeconds < -30) throw new IdentityRejectedException(stage: "auth_date_future");
            if (age.TotalSeconds > options.Value.MaxAgeSeconds) throw new IdentityRejectedException("telegram_data_expired", "auth_date_expired");
            if (!fields.TryGetValue("user", out var rawUser)) throw new IdentityRejectedException(stage: "user_payload");
            TelegramUser? user;
            try { user = JsonSerializer.Deserialize<TelegramUser>(rawUser.ToString()); }
            catch (JsonException) { throw new IdentityRejectedException(stage: "user_payload"); }
            if (user is null || user.Id <= 0 || user.Id > 4503599627370495 || user.IsBot || string.IsNullOrWhiteSpace(user.FirstName) ||
                user.FirstName.Length > 100 || user.LastName?.Length > 100 || user.Username?.Length > 64 || user.PhotoUrl?.Length > 2048)
                throw new IdentityRejectedException(stage: "user_payload");
            var photo = Uri.TryCreate(user.PhotoUrl, UriKind.Absolute, out var url) && url.Scheme == "https" ? url.AbsoluteUri : null;
            return new("telegram", user.Id.ToString(CultureInfo.InvariantCulture),
                string.Join(' ', new[] { user.FirstName.Trim(), user.LastName?.Trim() }.Where(x => !string.IsNullOrEmpty(x))), user.Username, photo);
        }
        catch (Exception e) when (e is FormatException or JsonException or ArgumentException or OverflowException)
        { throw new IdentityRejectedException(); }
    }
    private sealed record TelegramUser(
        [property: JsonPropertyName("id")] long Id,
        [property: JsonPropertyName("first_name")] string? FirstName,
        [property: JsonPropertyName("last_name")] string? LastName,
        [property: JsonPropertyName("username")] string? Username,
        [property: JsonPropertyName("photo_url")] string? PhotoUrl,
        [property: JsonPropertyName("is_bot")] bool IsBot);
}
