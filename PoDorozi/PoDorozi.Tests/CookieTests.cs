using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.AspNetCore.Http;
using PoDorozi.Api;
using Xunit;

namespace PoDorozi.Tests;

public sealed class CookieTests
{
    [Fact] public void Development_https_tunnel_uses_secure_embedded_cookie()
    {
        var env = new EnvironmentStub { EnvironmentName = "Development" };
        var options = SessionCookie.Options(env, isHttps: true);
        Assert.True(options.Secure); Assert.True(options.HttpOnly); Assert.Null(options.Domain);
        Assert.Equal(SameSiteMode.None, options.SameSite); Assert.Contains("Partitioned", options.Extensions);
        Assert.StartsWith("__Host-", SessionCookie.Name(env, isHttps: true));
    }
    [Fact] public void Development_http_localhost_keeps_working_without_secure_cookie()
    {
        var env = new EnvironmentStub { EnvironmentName = "Development" };
        var options = SessionCookie.Options(env);
        Assert.False(options.Secure); Assert.True(options.HttpOnly);
        Assert.Equal(SameSiteMode.Lax, options.SameSite); Assert.Empty(options.Extensions);
        Assert.Equal("podorozi_session", SessionCookie.Name(env));
    }
    [Fact] public void Production_cookie_is_secure_http_only_host_scoped_and_partitioned()
    {
        var env = new EnvironmentStub { EnvironmentName = "Production" };
        var options = SessionCookie.Options(env);
        Assert.True(options.Secure); Assert.True(options.HttpOnly); Assert.Null(options.Domain);
        Assert.Equal("/", options.Path); Assert.Equal(SameSiteMode.None, options.SameSite);
        Assert.Contains("Partitioned", options.Extensions); Assert.StartsWith("__Host-", SessionCookie.Name(env));
    }
    private sealed class EnvironmentStub : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Production";
        public string ApplicationName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
