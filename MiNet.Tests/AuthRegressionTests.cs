using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Helpers.Constants;
using MiNet.Tests.Infrastructure;

namespace MiNet.Tests;

[Collection(SqlIntegrationCollection.Name)]
[Trait("Category", "SqlIntegration")]
public class AuthRegressionTests(SqlAppFixture app)
{
    [Theory]
    [InlineData("/api/me")]
    [InlineData("/api/feed")]
    [InlineData("/api/favorites")]
    [InlineData("/api/search?q=test")]
    [InlineData("/api/notifications")]
    [InlineData("/api/devices")]
    public async Task AnonymousApiRequestReturnsJson401WithoutLoginRedirect(string path)
    {
        using var client = app.CreateClient();
        using var response = await client.GetAsync(path);
        await ContractAssertions.ProblemAsync(response, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task InvalidBearerReturnsJson401AndAdminCannotCallUserFeed()
    {
        using var invalid = app.CreateClient();
        invalid.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "invalid-test-token");
        using var rejected = await invalid.GetAsync("/api/feed");
        await ContractAssertions.ProblemAsync(rejected, HttpStatusCode.Unauthorized);
        var admin = await app.CreateUserAsync(AppRoles.Admin);
        using var client = await app.AuthenticatedClientAsync(admin);
        using var me = await client.GetAsync("/api/me");
        await ContractAssertions.StatusAsync(me, HttpStatusCode.OK);
        using var feed = await client.GetAsync("/api/feed");
        await ContractAssertions.ProblemAsync(feed, HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task RotatingRefreshStoresOnlyHashesAndReuseRevokesTheActiveChain()
    {
        var user = await app.CreateUserAsync();
        var auth = await app.LoginAsync(user);
        using var client = app.CreateClient();
        using var rotated = await client.PostAsJsonAsync("/api/auth/refresh", new { auth.RefreshToken });
        await ContractAssertions.StatusAsync(rotated, HttpStatusCode.OK);
        var replacement = await rotated.Content.ReadFromJsonAsync<AuthResponseDto>();
        Assert.NotNull(replacement);
        Assert.NotEqual(auth.RefreshToken, replacement.RefreshToken);
        await app.WithDbAsync(async db =>
        {
            var rows = await db.RefreshTokens.AsNoTracking().Where(t => t.UserId == user.Id).ToListAsync();
            Assert.Equal(2, rows.Count);
            var oldHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(auth.RefreshToken)));
            var newHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(replacement.RefreshToken)));
            var old = Assert.Single(rows, t => string.Equals(t.TokenHash, oldHash, StringComparison.OrdinalIgnoreCase));
            Assert.NotNull(old.RevokedAt);
            Assert.Equal(newHash, old.ReplacedByTokenHash, ignoreCase: true);
            Assert.All(rows, t =>
            {
                Assert.Matches("\\A[A-Fa-f0-9]{64}\\z", t.TokenHash);
                Assert.NotEqual(auth.RefreshToken, t.TokenHash);
                Assert.NotEqual(replacement.RefreshToken, t.TokenHash);
            });
        });
        using var replay = await client.PostAsJsonAsync("/api/auth/refresh", new { auth.RefreshToken });
        await ContractAssertions.ProblemAsync(replay, HttpStatusCode.Unauthorized);
        using var revoked = await client.PostAsJsonAsync("/api/auth/refresh", new { replacement.RefreshToken });
        await ContractAssertions.ProblemAsync(revoked, HttpStatusCode.Unauthorized);
        Assert.False(await app.WithDbAsync(db => db.RefreshTokens.AnyAsync(t => t.UserId == user.Id && t.RevokedAt == null)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExistingAccessAndRefreshAreRejectedAfterUserIsLockedOrDeleted(bool deleted)
    {
        var user = await app.CreateUserAsync();
        var auth = await app.LoginAsync(user);
        using var client = app.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        using var before = await client.GetAsync("/api/feed");
        await ContractAssertions.StatusAsync(before, HttpStatusCode.OK);
        if (deleted)
            await app.WithDbAsync(async db =>
            {
                var account = await db.Users.SingleAsync(u => u.Id == user.Id);
                account.IsDeleted = true;
                await db.SaveChangesAsync();
            });
        else
            await app.WithUserManagerAsync(async manager =>
            {
                var account = await manager.FindByIdAsync(user.Id.ToString());
                Assert.NotNull(account);
                Assert.True((await manager.SetLockoutEndDateAsync(account, DateTimeOffset.UtcNow.AddHours(1))).Succeeded);
            });
        using var blocked = await client.GetAsync("/api/feed");
        await ContractAssertions.ProblemAsync(blocked, HttpStatusCode.Unauthorized);
        using var refresh = await client.PostAsJsonAsync("/api/auth/refresh", new { auth.RefreshToken });
        await ContractAssertions.ProblemAsync(refresh, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task FiveWrongPasswordsPersistIdentityLockoutAndBlockAnExistingToken()
    {
        var user = await app.CreateUserAsync();
        var auth = await app.LoginAsync(user);
        using var client = app.CreateClient();
        for (var attempt = 1; attempt <= 5; attempt++)
        {
            using var failed = await client.PostAsJsonAsync("/api/auth/login", new { user.Email, Password = "Incorrect@1234!" });
            await ContractAssertions.ProblemAsync(failed,
                attempt < 5 ? HttpStatusCode.Unauthorized : (HttpStatusCode)423);
        }
        using var correct = await client.PostAsJsonAsync("/api/auth/login", new { user.Email, user.Password });
        await ContractAssertions.ProblemAsync(correct, (HttpStatusCode)423);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        using var existing = await client.GetAsync("/api/me");
        await ContractAssertions.ProblemAsync(existing, HttpStatusCode.Unauthorized);
        await app.WithUserManagerAsync(async manager =>
        {
            var account = await manager.FindByIdAsync(user.Id.ToString());
            Assert.NotNull(account);
            Assert.True(await manager.IsLockedOutAsync(account));
        });
    }

    [Fact]
    public async Task LogoutCannotRevokeAnotherUsersRefreshToken()
    {
        var owner = await app.CreateUserAsync();
        var other = await app.CreateUserAsync();
        var auth = await app.LoginAsync(owner);
        using var client = await app.AuthenticatedClientAsync(other);
        using var denied = await client.PostAsJsonAsync("/api/auth/logout", new { auth.RefreshToken });
        await ContractAssertions.ProblemAsync(denied, HttpStatusCode.NotFound);
        using var anonymous = app.CreateClient();
        using var refreshed = await anonymous.PostAsJsonAsync("/api/auth/refresh", new { auth.RefreshToken });
        await ContractAssertions.StatusAsync(refreshed, HttpStatusCode.OK);
    }
}
