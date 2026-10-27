using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.AspNetCore.Http;
using PoDorozi.Api;
using Xunit;

namespace PoDorozi.Tests;

public sealed class CookieTests
{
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
