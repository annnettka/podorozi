using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PoDorozi.Api;
using PoDorozi.Application;
using Xunit;

namespace PoDorozi.Tests;

public sealed class PersistentProtectionTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "PoDorozi-deployment-tests");
    private readonly string id = Guid.NewGuid().ToString("N");
    private string Keys => Path.Combine(root, id);
    private static IConfiguration Config(Dictionary<string, string?> values) => new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    [Fact]
    public void Keys_can_decrypt_after_services_are_recreated_for_a_new_release()
    {
        var config = Config(new() { ["DataProtection:KeysPath"] = Keys, ["DataProtection:RequirePersistentKeys"] = "true" });
        using var first = new ServiceCollection().AddLogging().AddPersistentDataProtection(config).BuildServiceProvider();
        var protectedValue = first.GetRequiredService<IDataProtectionProvider>().CreateProtector("deployment-test").Protect("test-value");
        using var second = new ServiceCollection().AddLogging().AddPersistentDataProtection(config).BuildServiceProvider();
        Assert.Equal("test-value", second.GetRequiredService<IDataProtectionProvider>().CreateProtector("deployment-test").Unprotect(protectedValue));
        Assert.NotEmpty(Directory.GetFiles(Keys, "key-*.xml"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("relative-keys")]
    public void Required_key_storage_fails_closed_when_missing_or_relative(string? path)
    {
        var config = Config(new() { ["DataProtection:KeysPath"] = path, ["DataProtection:RequirePersistentKeys"] = "true" });
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddPersistentDataProtection(config));
    }

    [Theory]
    [InlineData("127.0.0.1", 5432, "production", "app", "configured-test-token", true)]
    [InlineData("remote.example", 5432, "production", "app", "configured-test-token", false)]
    [InlineData("127.0.0.1", 55432, "production", "app", "configured-test-token", false)]
    [InlineData("127.0.0.1", 5432, "development", "app", "configured-test-token", false)]
    [InlineData("127.0.0.1", 5432, "production", "owner", "configured-test-token", false)]
    [InlineData("127.0.0.1", 5432, "production", "app", "REPLACE_BOT_TOKEN", false)]
    [InlineData("127.0.0.1", 5432, "production", "app", "", false)]
    public void Preflight_rejects_wrong_database_role_server_and_unconfigured_secrets(string host, int port, string database, string role, string token, bool expected)
    {
        var config = Config(new() { ["ConnectionStrings:DefaultConnection"] = $"Host={host};Port={port};Database={database};Username={role}", ["Telegram:BotToken"] = token });
        Assert.Equal(expected, DeploymentPreflight.Matches(config, "production", "app"));
    }

    public void Dispose()
    {
        var path = Path.GetFullPath(Keys);
        if (path.StartsWith(Path.GetFullPath(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && Directory.Exists(path)) Directory.Delete(path, true);
    }
}

[Collection("postgres")]
public sealed class ProductionProxyTests(PostgresFixture fixture)
{
    private static long nextId = 990000;
    private WebApplicationFactory<Program> Factory(IPAddress address) => fixture.Factory.WithWebHostBuilder(b =>
    {
        b.UseEnvironment("Production");
        b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["AllowedHosts"] = "podorozi.online", ["ReverseProxy:KnownProxies:0"] = "127.0.0.1", ["HTTPS_PORT"] = "443"
        }));
        b.ConfigureServices(s => s.AddSingleton<IStartupFilter>(new RemoteAddressFilter(address)));
    });
    private static HttpClient Client(WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient(new() { BaseAddress = new Uri("http://podorozi.online"), AllowAutoRedirect = false, HandleCookies = false });
        client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");
        client.DefaultRequestHeaders.Add("Origin", "https://podorozi.online");
        client.DefaultRequestHeaders.Add("X-PoDorozi", "1");
        return client;
    }
    [PostgresFact]
    public async Task Trusted_tls_proxy_preserves_verified_login_secure_cookie_csrf_and_host_filtering()
    {
        await using var factory = Factory(IPAddress.Loopback);
        using var client = Client(factory);
        var telegramId = Interlocked.Increment(ref nextId);
        var response = await client.PostAsJsonAsync("/api/v1/auth/telegram", new { initData = TelegramPayload.Signed(telegramId) });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var profile = await response.Content.ReadFromJsonAsync<ProfileDto>();
        Assert.Equal(telegramId.ToString(), profile!.TelegramUserId);
        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"));
        Assert.StartsWith("__Host-podorozi_session=", cookie);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=none", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("partitioned", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("domain=", cookie, StringComparison.OrdinalIgnoreCase);
        client.DefaultRequestHeaders.Add("Cookie", cookie.Split(';')[0]);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/users/me")).StatusCode);
        client.DefaultRequestHeaders.Remove("Origin");
        client.DefaultRequestHeaders.Add("Origin", "https://attacker.example");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync("/api/v1/auth/logout", null)).StatusCode);
        client.DefaultRequestHeaders.Remove("Origin");
        client.DefaultRequestHeaders.Add("Origin", "https://podorozi.online");
        client.DefaultRequestHeaders.Remove("X-PoDorozi");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync("/api/v1/auth/logout", null)).StatusCode);
        client.DefaultRequestHeaders.Host = "attacker.example";
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/health/live")).StatusCode);
    }
    [PostgresFact]
    public async Task Untrusted_proxy_cannot_upgrade_http_with_a_forged_forwarded_header()
    {
        await using var factory = Factory(IPAddress.Parse("203.0.113.7"));
        using var client = Client(factory);
        var response = await client.PostAsJsonAsync("/api/v1/auth/telegram", new { initData = TelegramPayload.Signed(Interlocked.Increment(ref nextId)) });
        Assert.Equal(HttpStatusCode.TemporaryRedirect, response.StatusCode);
        Assert.Equal("https://podorozi.online/api/v1/auth/telegram", response.Headers.Location!.AbsoluteUri);
    }
    private sealed class RemoteAddressFilter(IPAddress address) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, continuation) => { context.Connection.RemoteIpAddress = address; return continuation(context); });
            next(app);
        };
    }
}
