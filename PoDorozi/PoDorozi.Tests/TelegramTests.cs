using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using PoDorozi.Application;
using PoDorozi.Infrastructure.Auth;
using Xunit;

namespace PoDorozi.Tests;

internal static class TelegramPayload
{
    // Synthetic test key, never used in application configuration.
    public const string Token = "123456789:synthetic-test-key-not-a-real-bot-token";
    public static string Signed(long id = 10001, DateTimeOffset? at = null, string? user = null, bool signature = false)
    {
        var fields = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["auth_date"] = (at ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds().ToString(),
            ["query_id"] = "test-query",
            ["user"] = user ?? JsonSerializer.Serialize(new { id, first_name = "Олена", last_name = "Тестова", username = $"test_{id}" })
        };
        if (signature) fields["signature"] = "telegram-signature-field";
        var check = string.Join('\n', fields.Select(p => $"{p.Key}={p.Value}"));
        using var keyHmac = new HMACSHA256(Encoding.UTF8.GetBytes("WebAppData"));
        var secret = keyHmac.ComputeHash(Encoding.UTF8.GetBytes(Token));
        using var hashHmac = new HMACSHA256(secret);
        fields["hash"] = Convert.ToHexString(hashHmac.ComputeHash(Encoding.UTF8.GetBytes(check))).ToLowerInvariant();
        return string.Join('&', fields.Select(p => $"{Uri.EscapeDataString(p.Key)}={Uri.EscapeDataString(p.Value)}"));
    }
}
public sealed class TelegramTests
{
    private readonly TelegramIdentityValidator validator = new(Options.Create(new TelegramOptions { BotToken = TelegramPayload.Token }), TimeProvider.System);
    [Fact] public void Valid_payload_returns_verified_provider_identity()
    {
        var identity = validator.Validate(TelegramPayload.Signed(signature: true));
        Assert.Equal("10001", identity.ProviderUserId); Assert.Equal("telegram", identity.Provider);
        Assert.Equal("Олена Тестова", identity.DisplayName);
    }
    [Fact] public void Tampered_payload_is_rejected() => Assert.Throws<IdentityRejectedException>(() => validator.Validate(TelegramPayload.Signed().Replace("test-query", "bad-query")));
    [Fact] public void Expired_payload_is_rejected() => Assert.Throws<IdentityRejectedException>(() => validator.Validate(TelegramPayload.Signed(at: DateTimeOffset.UtcNow.AddMinutes(-6))));
    [Fact] public void Future_payload_is_rejected() => Assert.Throws<IdentityRejectedException>(() => validator.Validate(TelegramPayload.Signed(at: DateTimeOffset.UtcNow.AddMinutes(2))));
    [Theory] [InlineData("")] [InlineData("user=%ZZ&hash=xyz")] [InlineData("auth_date=1&auth_date=2&hash=aaa")]
    public void Malformed_payload_is_rejected(string data) => Assert.Throws<IdentityRejectedException>(() => validator.Validate(data));
    [Theory] [InlineData("{}")] [InlineData("null")] [InlineData("not-json")] [InlineData("{\"id\":1,\"first_name\":\"\"}")]
    [InlineData("{\"id\":1,\"first_name\":\"Bot\",\"is_bot\":true}")]
    public void Signed_but_invalid_identity_is_rejected(string json) => Assert.Throws<IdentityRejectedException>(() => validator.Validate(TelegramPayload.Signed(user: json)));
    [Fact] public void Duplicate_key_is_rejected() => Assert.Throws<IdentityRejectedException>(() => validator.Validate(TelegramPayload.Signed() + "&user=duplicate"));
    [Fact] public void Wrong_bot_token_is_rejected()
    {
        var other = new TelegramIdentityValidator(Options.Create(new TelegramOptions { BotToken = "different" }), TimeProvider.System);
        Assert.Throws<IdentityRejectedException>(() => other.Validate(TelegramPayload.Signed()));
    }
}
