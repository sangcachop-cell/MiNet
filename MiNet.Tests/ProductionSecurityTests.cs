using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MiNet.Security;

namespace MiNet.Tests;

public sealed class ProductionSecurityTests
{
    [Theory]
    [InlineData("Production", 12, true)]
    [InlineData("Staging", 12, true)]
    [InlineData("Development", 4, false)]
    [InlineData("Testing", 4, false)]
    public void Password_policy_is_environment_specific(string environmentName, int length, bool complex)
    {
        var environment = new EnvironmentStub { EnvironmentName = environmentName };
        var options = new PasswordOptions();
        ApplicationSecurity.ConfigurePassword(options, environment);
        Assert.Equal(length, options.RequiredLength);
        Assert.Equal(complex, options.RequireDigit);
        Assert.Equal(complex, options.RequireLowercase);
        Assert.Equal(complex, options.RequireUppercase);
        Assert.Equal(complex, options.RequireNonAlphanumeric);
    }

    [Fact]
    public async Task Production_redirects_http_and_emits_hsts_over_https()
    {
        await using var app = await StartAsync();
        using var client = app.GetTestClient();
        using var redirect = await client.GetAsync("http://minet.test/health/live");
        Assert.Equal(HttpStatusCode.PermanentRedirect, redirect.StatusCode);
        Assert.Equal("https://minet.test/health/live", redirect.Headers.Location?.ToString());
        using var secure = await client.GetAsync("https://minet.test/health/live");
        Assert.Equal(HttpStatusCode.OK, secure.StatusCode);
        Assert.Contains("max-age=15552000", Assert.Single(secure.Headers.GetValues("Strict-Transport-Security")));
        Assert.DoesNotContain("includeSubDomains", Assert.Single(secure.Headers.GetValues("Strict-Transport-Security")));
        Assert.Equal("nosniff", Assert.Single(secure.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("SAMEORIGIN", Assert.Single(secure.Headers.GetValues("X-Frame-Options")));
        var csp = Assert.Single(secure.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("default-src 'self'", csp);
        Assert.Contains("connect-src 'self' ws: wss:", csp);
        Assert.Contains("media-src 'self' blob:", csp);
        Assert.Contains("object-src 'none'", csp);
        Assert.Contains("frame-ancestors 'self'", csp);
    }

    [Fact]
    public async Task Credential_limiter_is_shared_across_routes_but_not_health_or_get_requests()
    {
        await using var app = await StartAsync();
        using var client = app.GetTestClient();
        using var first = await client.PostAsync("https://minet.test/api/auth/login", null);
        using var second = await client.PostAsync("https://minet.test/api/auth/refresh", null);
        using var limited = await client.PostAsync("https://minet.test/api/auth/login/", null);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal("application/problem+json", limited.Content.Headers.ContentType?.MediaType);
        Assert.True(limited.Headers.RetryAfter?.Delta > TimeSpan.Zero);
        using var health = await client.GetAsync("https://minet.test/health/live");
        using var loginPage = await client.GetAsync("https://minet.test/api/auth/login");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        Assert.Equal(HttpStatusCode.OK, loginPage.StatusCode);
    }

    [Fact]
    public async Task Untrusted_forwarded_headers_cannot_spoof_https_or_ip_to_evade_limiter()
    {
        await using var app = await StartAsync();
        using var client = app.GetTestClient();
        client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");
        client.DefaultRequestHeaders.Add("X-Forwarded-For", "198.51.100.1");
        using var redirect = await client.GetAsync("http://minet.test/health/live");
        Assert.Equal(HttpStatusCode.PermanentRedirect, redirect.StatusCode);
        using var first = await client.PostAsync("https://minet.test/api/auth/login", null);
        using var second = await client.PostAsync("https://minet.test/api/auth/login", null);
        client.DefaultRequestHeaders.Remove("X-Forwarded-For");
        client.DefaultRequestHeaders.Add("X-Forwarded-For", "198.51.100.2");
        using var third = await client.PostAsync("https://minet.test/api/auth/login", null);
        Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
    }

    [Fact]
    public async Task Password_put_and_destructive_account_routes_use_the_same_credential_budget()
    {
        await using var app = await StartAsync();
        using var client = app.GetTestClient();
        using var first = await client.PostAsync("https://minet.test/api/auth/login", null);
        using var second = await client.PutAsync("https://minet.test/api/me/password", null);
        using var limitedDelete = await client.DeleteAsync("https://minet.test/api/me");
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, limitedDelete.StatusCode);
    }

    [Theory]
    [InlineData("DELETE", "/api/me")]
    [InlineData("DELETE", "/api/me/login-methods/github")]
    [InlineData("POST", "/api/auth/logout-all")]
    [InlineData("POST", "/api/auth/forgot-password")]
    [InlineData("POST", "/api/me/reauthenticate/github/delete-account/start")]
    public async Task Account_security_routes_consume_the_shared_credential_budget(string method, string path)
    {
        await using var app = await StartAsync();
        using var client = app.GetTestClient();
        using var first = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), "https://minet.test" + path));
        using var second = await client.PostAsync("https://minet.test/api/auth/login", null);
        using var limited = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), "https://minet.test" + path));
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
    }

    [Theory]
    [InlineData("Login")]
    [InlineData("Register")]
    [InlineData("UpdatePassword")]
    [InlineData("login")]
    public async Task Selected_credential_action_uses_the_shared_budget(string actionName)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApplicationSecurity(new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Security:AuthPermitLimit"] = "2" }).Build(), new EnvironmentStub());
        await using var provider = services.BuildServiceProvider();
        using var limiter = provider.GetRequiredService<IOptions<RateLimiterOptions>>().Value.GlobalLimiter!;
        var canonical = new DefaultHttpContext();
        canonical.Request.Method = "POST";
        canonical.Request.Path = "/api/auth/login";
        canonical.Connection.RemoteIpAddress = IPAddress.Loopback;
        var selected = ActionContext("POST", "Authentication", actionName);
        using var first = await limiter.AcquireAsync(canonical);
        using var second = await limiter.AcquireAsync(selected);
        using var third = await limiter.AcquireAsync(selected);
        Assert.True(first.IsAcquired);
        Assert.True(second.IsAcquired);
        Assert.False(third.IsAcquired);
    }

    [Theory]
    [InlineData("GET", "Authentication", "Login")]
    [InlineData("POST", "Authentication", "UpdateProfile")]
    [InlineData("POST", "Other", "Login")]
    [InlineData("PUT", "Authentication", "UpdatePassword")]
    public async Task Other_selected_actions_do_not_consume_the_credential_budget(
        string method, string controllerName, string actionName)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApplicationSecurity(new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Security:AuthPermitLimit"] = "1" }).Build(), new EnvironmentStub());
        await using var provider = services.BuildServiceProvider();
        using var limiter = provider.GetRequiredService<IOptions<RateLimiterOptions>>().Value.GlobalLimiter!;
        var context = ActionContext(method, controllerName, actionName);
        using var first = await limiter.AcquireAsync(context);
        using var second = await limiter.AcquireAsync(context);
        Assert.True(first.IsAcquired);
        Assert.True(second.IsAcquired);
    }

    private static DefaultHttpContext ActionContext(string method, string controllerName, string actionName)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = method;
        context.Request.Path = "/selected-action-test";
        context.Connection.RemoteIpAddress = IPAddress.Loopback;
        context.SetEndpoint(new Endpoint(_ => Task.CompletedTask,
            new EndpointMetadataCollection(new ControllerActionDescriptor
            {
                ControllerName = controllerName,
                ActionName = actionName
            }), "Selected MVC action"));
        return context;
    }

    private static async Task<WebApplication> StartAsync()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Security:AuthPermitLimit"] = "2"
        });
        builder.Services.AddApplicationSecurity(builder.Configuration, builder.Environment);
        var app = builder.Build();
        // TestServer has no peer IP by default; model a non-trusted external client explicitly.
        app.Use((context, next) =>
        {
            context.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.10");
            return next(context);
        });
        app.UseApplicationSecurity();
        app.UseRouting();
        app.UseRateLimiter();
        app.MapApplicationHealth();
        app.MapMethods("/api/auth/{action}", ["GET", "POST"], () => "ok");
        app.MapPut("/api/me/password", () => "ok");
        app.MapDelete("/api/me", () => "ok");
        app.MapDelete("/api/me/login-methods/github", () => "ok");
        app.MapPost("/api/me/reauthenticate/github/{action}/start", () => "ok");
        await app.StartAsync();
        return app;
    }

    private sealed class EnvironmentStub : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Production";
        public string ApplicationName { get; set; } = "MiNet";
        public string ContentRootPath { get; set; } = ".";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } =
            new Microsoft.Extensions.FileProviders.NullFileProvider();
    }
}
