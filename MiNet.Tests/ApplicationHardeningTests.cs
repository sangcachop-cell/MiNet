using System.Net;
using Microsoft.EntityFrameworkCore;
using MiNet.Tests.Infrastructure;

namespace MiNet.Tests;

[Collection(SqlIntegrationCollection.Name)]
[Trait("Category", "SqlIntegration")]
public sealed class ApplicationHardeningTests(SqlAppFixture fixture)
{
    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task Health_endpoints_are_anonymous_and_do_not_expose_details(string path)
    {
        using var client = fixture.CreateClient();
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString() ?? "");
    }

    [Fact]
    public async Task Anonymous_and_error_responses_receive_safe_headers()
    {
        using var client = fixture.CreateClient();
        foreach (var path in new[] { "/Authentication/Login", "/api/me", "/not-an-endpoint" })
        {
            using var response = await client.GetAsync(path);
            Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
            Assert.Equal("SAMEORIGIN", Assert.Single(response.Headers.GetValues("X-Frame-Options")));
            Assert.Equal("strict-origin-when-cross-origin", Assert.Single(response.Headers.GetValues("Referrer-Policy")));
        }
    }

    [Fact]
    public async Task Non_development_startup_does_not_create_known_demo_accounts()
    {
        await fixture.WithDbAsync(async db =>
            Assert.False(await db.Users.AnyAsync(user =>
                user.Email == "user@gmail.com" || user.Email == "admin@gmail.com")));
    }
}
