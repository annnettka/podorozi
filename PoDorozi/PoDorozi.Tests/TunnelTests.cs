using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using PoDorozi.Application;
using Xunit;

namespace PoDorozi.Tests;

[Collection("postgres")]
public sealed class TunnelTests(PostgresFixture fixture)
{
    private const string Tunnel = "https://calm-route.trycloudflare.com";

    private WebApplicationFactory<Program> Proxy(IPAddress remote) => fixture.Factory.WithWebHostBuilder(builder =>
        builder.ConfigureServices(services => services.AddSingleton<IStartupFilter>(new RemoteAddress(remote))));

    private static HttpClient Client(WebApplicationFactory<Program> factory)
    {
        // This models Vite -> Kestrel over HTTP after the browser used HTTPS -> Cloudflare.
        var client = factory.CreateClient(new() { BaseAddress = new Uri(Tunnel.Replace("https:", "http:")), HandleCookies = false });
        client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");
        client.DefaultRequestHeaders.Add("X-PoDorozi", "1");
        client.DefaultRequestHeaders.Add("Origin", Tunnel);
        return client;
    }

    [PostgresFact] public async Task Https_tunnel_login_loads_verified_profile_and_refreshes_and_revokes_secure_cookie()
    {
        using var factory = Proxy(IPAddress.Loopback); using var client = Client(factory);
        var signedUser = "{\"id\":400001,\"first_name\":\"Марія\",\"last_name\":\"Перевірена\",\"username\":\"mariia_test\"}";
        var login = await client.PostAsJsonAsync("/api/v1/auth/telegram", new { initData = TelegramPayload.Signed(user: signedUser) });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var cookie = login.Headers.GetValues("Set-Cookie").Single();
        Assert.Equal("__Host-podorozi_session", cookie.Split('=')[0]);
        foreach (var attribute in new[] { "secure", "httponly", "samesite=none", "partitioned", "path=/" })
            Assert.True(cookie.Contains(attribute, StringComparison.OrdinalIgnoreCase));
        Assert.False(cookie.Contains("domain=", StringComparison.OrdinalIgnoreCase));
        client.DefaultRequestHeaders.Add("Cookie", cookie.Split(';')[0]);
        var me = await client.GetFromJsonAsync<ProfileDto>("/api/v1/users/me");
        Assert.Equal("Марія Перевірена", me!.DisplayName); Assert.Equal("mariia_test", me.Username); Assert.True(me.TelegramLinked);
        var refresh = await client.PostAsync("/api/v1/auth/refresh", null);
        Assert.Equal(HttpStatusCode.NoContent, refresh.StatusCode);
        client.DefaultRequestHeaders.Remove("Cookie");
        client.DefaultRequestHeaders.Add("Cookie", refresh.Headers.GetValues("Set-Cookie").Single().Split(';')[0]);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/users/me")).StatusCode);
        var logout = await client.PostAsync("/api/v1/auth/logout", null);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal("__Host-podorozi_session", logout.Headers.GetValues("Set-Cookie").Single().Split('=')[0]);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/users/me")).StatusCode);
    }

    [PostgresFact] public async Task Other_tunnel_origin_and_untrusted_forwarded_scheme_are_rejected()
    {
        using var trusted = Proxy(IPAddress.Loopback); using var client = Client(trusted);
        client.DefaultRequestHeaders.Remove("Origin"); client.DefaultRequestHeaders.Add("Origin", "https://other.trycloudflare.com");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync("/api/v1/auth/logout", null)).StatusCode);
        using var untrusted = Proxy(IPAddress.Parse("192.0.2.50")); using var remoteClient = Client(untrusted);
        Assert.Equal(HttpStatusCode.Forbidden, (await remoteClient.PostAsync("/api/v1/auth/logout", null)).StatusCode);
    }

    [PostgresFact] public async Task Development_has_no_demo_login_or_unsigned_profile_authentication()
    {
        using var factory = Proxy(IPAddress.Loopback); using var client = Client(factory);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync("/api/v1/auth/demo", new { displayName = "Demo" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/auth/telegram", new { initData = "preview" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/users/me")).StatusCode);
    }
    [PostgresFact] public async Task Ngrok_https_origin_accepts_canonical_default_port_and_rejects_other_origins()
    {
        using var factory = Proxy(IPAddress.Loopback); using var client = Client(factory);
        client.BaseAddress = new Uri("http://podorozi.ngrok-free.app");
        client.DefaultRequestHeaders.Remove("Origin"); client.DefaultRequestHeaders.Add("Origin", "https://podorozi.ngrok-free.app:443");
        var response = await client.PostAsync("/api/v1/auth/logout", null); Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("__Host-podorozi_session", response.Headers.GetValues("Set-Cookie").Single().Split('=')[0]);
        client.DefaultRequestHeaders.Remove("Origin"); client.DefaultRequestHeaders.Add("Origin", "https://other.ngrok-free.app");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync("/api/v1/auth/logout", null)).StatusCode);
    }

    private sealed class RemoteAddress(IPAddress address) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, continuation) => { context.Connection.RemoteIpAddress = address; return continuation(context); });
            next(app);
        };
    }
}
