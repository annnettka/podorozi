using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PoDorozi.Api;
using PoDorozi.Application;
using PoDorozi.Infrastructure.Auth;
using Xunit;

namespace PoDorozi.Tests;

public sealed class TelegramAuditValidatorTests
{
    private readonly TelegramIdentityValidator validator = new(Options.Create(new TelegramOptions { BotToken = TelegramPayload.Token }), TimeProvider.System);
    [Fact]
    public void Independent_node_crypto_vector_supports_main_app_without_query_id_and_preserves_unicode_and_plus()
    {
        // Frozen synthetic vector generated with Node crypto, not TelegramPayload.Signed.
        const string raw = "auth_date=1793145600&chat_instance=98234567890123456&chat_type=sender&signature=abc_DEF-123&user=%7B%22id%22%3A1234567890123%2C%22first_name%22%3A%22%D0%9E%D0%BB%D0%B5%D0%BD%D0%B0+%2B+%2F+%F0%9F%9A%97%22%2C%22last_name%22%3A%22%D0%A2%D0%B5%D1%81%D1%82%D0%BE%D0%B2%D0%B0%22%7D&hash=8666d9a8a238af87e1324a0eaf2e97add8c3842704a9c9bb1da54111d04c4b8b";
        var clock = new VectorClock();
        var independent = new TelegramIdentityValidator(Options.Create(new TelegramOptions { BotToken = TelegramPayload.Token }), clock);
        var result = independent.Validate(raw);
        Assert.Equal("1234567890123", result.ProviderUserId); Assert.Equal("Олена + / 🚗 Тестова", result.DisplayName);
    }
    private sealed class VectorClock : TimeProvider { public override DateTimeOffset GetUtcNow() => DateTimeOffset.FromUnixTimeSeconds(1793145600); }
    [Theory]
    [InlineData("{\"id\":123,\"first_name\":\"Олена\"}", "Олена")]
    [InlineData("{\"id\":123,\"first_name\":\"Олена\",\"last_name\":\"Тестова\",\"username\":null,\"photo_url\":null}", "Олена Тестова")]
    public void Username_photo_and_last_name_are_optional(string user, string name)
    {
        var result = validator.Validate(TelegramPayload.Signed(user: user));
        Assert.Equal(name, result.DisplayName); Assert.Null(result.Username); Assert.Null(result.PhotoUrl);
    }
    [Theory]
    [InlineData("{\"id\":123}")]
    [InlineData("{\"first_name\":\"Олена\"}")]
    [InlineData("not-json")]
    public void Signed_missing_required_user_fields_are_reported_after_signature_validation(string user)
    { Assert.Equal("user_payload", Assert.Throws<IdentityRejectedException>(() => validator.Validate(TelegramPayload.Signed(user: user))).Stage); }
    [Fact]
    public void Invalid_signature_does_not_report_expiry_or_allow_session_fallback()
    {
        var invalid = TelegramPayload.Signed(at: DateTimeOffset.UtcNow.AddHours(-1)).Replace("test-query", "tampered");
        var error = Assert.Throws<IdentityRejectedException>(() => validator.Validate(invalid));
        Assert.Equal("signature", error.Stage); Assert.Equal("telegram_data_invalid", error.Code);
    }
    [Fact]
    public void Clock_skew_and_old_launches_have_distinct_private_stages()
    {
        Assert.Equal("auth_date_future", Assert.Throws<IdentityRejectedException>(() => validator.Validate(TelegramPayload.Signed(at: DateTimeOffset.UtcNow.AddMinutes(2)))).Stage);
        Assert.Equal("auth_date_expired", Assert.Throws<IdentityRejectedException>(() => validator.Validate(TelegramPayload.Signed(at: DateTimeOffset.UtcNow.AddMinutes(-6)))).Stage);
    }
    [Fact]
    public void Missing_bot_configuration_is_not_misreported_as_a_forged_user()
    {
        var missing = new TelegramIdentityValidator(Options.Create(new TelegramOptions()), TimeProvider.System);
        Assert.Throws<TelegramConfigurationException>(() => missing.Validate(TelegramPayload.Signed()));
    }
}

[Collection("postgres")]
public sealed class AuthenticationAuditTests(PostgresFixture fixture)
{
    private static long nextId = 995000;
    [PostgresFact]
    public async Task Registration_and_returning_user_use_immutable_id_without_overwriting_preferences()
    {
        var id = Interlocked.Increment(ref nextId);
        using var first = fixture.Client();
        var signed = TelegramPayload.Signed(id, user: System.Text.Json.JsonSerializer.Serialize(new { id, first_name = "Марія", last_name = "Тестова" }));
        var login = await first.PostAsJsonAsync("/api/v1/auth/telegram", new { initData = signed }); login.EnsureSuccessStatusCode();
        var original = (await login.Content.ReadFromJsonAsync<ProfileDto>())!;
        Assert.Null(original.Username); Assert.Null(original.PhotoUrl); Assert.Equal("Марія Тестова", original.DisplayName);
        await using (var db = fixture.Context())
        {
            var user = await db.Users.SingleAsync(x => x.Id == original.Id);
            user.AllowTelegramContact = true; user.NotificationsEnabled = true; user.PreferredNavigation = "Waze";
            await db.SaveChangesAsync();
        }
        using var returning = fixture.Client();
        var changed = TelegramPayload.Signed(id, user: System.Text.Json.JsonSerializer.Serialize(new { id, first_name = "Марія", last_name = "Оновлена", username = "changed_username", photo_url = "https://example.org/verified-photo.jpg" }));
        var response = await returning.PostAsJsonAsync("/api/v1/auth/telegram", new { initData = changed }); response.EnsureSuccessStatusCode();
        var updated = (await response.Content.ReadFromJsonAsync<ProfileDto>())!;
        Assert.Equal(original.Id, updated.Id); Assert.Equal("Марія Оновлена", updated.DisplayName); Assert.Equal("changed_username", updated.Username);
        Assert.Equal("https://example.org/verified-photo.jpg", updated.PhotoUrl);
        Assert.True(updated.AllowTelegramContact); Assert.True(updated.NotificationsEnabled); Assert.Equal("Waze", updated.PreferredNavigation);
        using var reopened = fixture.Factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        reopened.DefaultRequestHeaders.Add("Cookie", response.Headers.GetValues("Set-Cookie").Single().Split(';')[0]);
        var restored = await reopened.GetFromJsonAsync<ProfileDto>("/api/v1/users/me");
        Assert.Equal(original.Id, restored!.Id);
        // A missing/changed username never creates a second account or retains stale metadata.
        var again = await returning.PostAsJsonAsync("/api/v1/auth/telegram", new { initData = signed }); again.EnsureSuccessStatusCode();
        var cleared = (await again.Content.ReadFromJsonAsync<ProfileDto>())!;
        Assert.Equal(original.Id, cleared.Id); Assert.Null(cleared.Username); Assert.Null(cleared.PhotoUrl);
        await using var final = fixture.Context();
        Assert.Equal(1, await final.ExternalLogins.CountAsync(x => x.Provider == "telegram" && x.ProviderUserId == id.ToString()));
    }

    [PostgresFact]
    public async Task Production_rejections_log_only_safe_stage_and_correlation_and_do_not_issue_a_session()
    {
        var logs = new AuthLogCapture();
        await using var factory = fixture.Factory.WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Production");
            b.ConfigureLogging(l => l.AddProvider(logs));
        });
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("X-PoDorozi", "1");
        const string requestId = "abcdef0123456789abcdef0123456789";
        client.DefaultRequestHeaders.Add("X-Correlation-ID", requestId);
        var sensitive = TelegramPayload.Signed(Interlocked.Increment(ref nextId)).Replace("test-query", "DO-NOT-LOG-PAYLOAD");
        var response = await client.PostAsJsonAsync("/api/v1/auth/telegram", new { initData = sensitive });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(requestId, response.Headers.GetValues("X-Correlation-ID").Single());
        Assert.False(response.Headers.Contains("Set-Cookie"));
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains(requestId, body); Assert.DoesNotContain("diagnosticCode", body); Assert.DoesNotContain("TELEGRAM_SIGNATURE_INVALID", body);
        Assert.Contains(logs.Messages, m => m.Contains("TELEGRAM_SIGNATURE_INVALID") && m.Contains("stage=signature") && m.Contains(requestId));
        Assert.All(logs.Messages, m => { Assert.DoesNotContain("DO-NOT-LOG-PAYLOAD", m); Assert.DoesNotContain(TelegramPayload.Token, m); Assert.DoesNotContain(sensitive, m); });
        client.DefaultRequestHeaders.Remove("X-Correlation-ID");
        client.DefaultRequestHeaders.Add("X-Correlation-ID", "not-a-safe-correlation-DO-NOT-LOG");
        var other = await client.GetAsync("/api/v1/users/me");
        Assert.Matches("^[a-f0-9]{32}$", other.Headers.GetValues("X-Correlation-ID").Single());
        Assert.All(logs.Messages, m => Assert.DoesNotContain("not-a-safe-correlation", m));
    }

    private sealed class AuthLogCapture : ILoggerProvider
    {
        public ConcurrentQueue<string> Messages { get; } = new();
        public ILogger CreateLogger(string categoryName) => new Capture(Messages, categoryName);
        public void Dispose() { }
        private sealed class Capture(ConcurrentQueue<string> messages, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel level, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            { if (category == "PoDoroziAuth") messages.Enqueue(formatter(state, exception)); }
        }
    }
}

public sealed class TelegramBotPreflightTests
{
    [Theory]
    [InlineData(401, "TELEGRAM_BOT_CONFIGURATION_INVALID")]
    [InlineData(503, "AUTH_REQUEST_FAILED")]
    public async Task Token_rejection_and_service_outage_are_not_confused(int status, string expected)
    {
        using var client = new HttpClient(new FailureHandler((HttpStatusCode)status));
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Telegram:BotToken"] = TelegramPayload.Token, ["Telegram:BotUsername"] = "PoDoroziLviv_bot" }).Build();
        Assert.Equal(expected, (await TelegramBotPreflight.Check(configuration, client)).Code);
    }
    [Theory]
    [InlineData("PoDoroziLviv_bot", true)]
    [InlineData("Different_bot", false)]
    public async Task Bot_identity_is_checked_against_the_configured_production_bot(string username, bool success)
    {
        using var client = new HttpClient(new BotHandler(username));
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Telegram:BotToken"] = TelegramPayload.Token, ["Telegram:BotUsername"] = "PoDoroziLviv_bot" }).Build();
        var result = await TelegramBotPreflight.Check(configuration, client);
        Assert.Equal(success, result.Success);
        Assert.DoesNotContain(TelegramPayload.Token, result.ToString());
        Assert.DoesNotContain(username, result.ToString());
    }
    private sealed class BotHandler(string username) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { ok = true, result = new { is_bot = true, username } }) });
    }
    private sealed class FailureHandler(HttpStatusCode status) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(new HttpResponseMessage(status));
    }
}
