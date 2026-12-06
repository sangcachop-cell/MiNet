using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using MiNet.Data.Helpers.Constants;
using MiNet.Tests.Infrastructure;

namespace MiNet.Tests;

[Collection(SqlIntegrationCollection.Name)]
[Trait("Category", "SqlIntegration")]
public class CookieAccountSecurityRegressionTests(SqlAppFixture app)
{
    [Theory]
    [InlineData("LockUser")]
    [InlineData("DeleteUser")]
    public async Task ExistingCookieCannotWriteImmediatelyAfterAdminDisablesAccount(string action)
    {
        var actor = await app.CreateUserAsync();
        var admin = await app.CreateUserAsync(AppRoles.Admin);
        using var client = app.CreateClient();
        using var login = await ContractAssertions.MvcLoginAsync(client, actor);
        await ContractAssertions.StatusAsync(login, HttpStatusCode.Redirect);
        var csrf = await ContractAssertions.AntiForgeryAsync(client);
        using var adminClient = app.CreateClient();
        using var adminLogin = await ContractAssertions.MvcLoginAsync(adminClient, admin);
        await ContractAssertions.StatusAsync(adminLogin, HttpStatusCode.Redirect);
        var adminCsrf = await ContractAssertions.AntiForgeryAsync(adminClient);
        using var mutation = await adminClient.PostAsync("/Admin/" + action, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["userId"] = actor.Id.ToString(), ["__RequestVerificationToken"] = adminCsrf
        }));
        await ContractAssertions.StatusAsync(mutation, HttpStatusCode.Redirect);

        var marker = "disabled-cookie-" + Guid.NewGuid().ToString("N");
        using var denied = await client.PostAsync("/Home/CreatePost", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Content"] = marker, ["__RequestVerificationToken"] = csrf
        }));
        await ContractAssertions.StatusAsync(denied, HttpStatusCode.Redirect);
        ContractAssertions.RedirectPath(denied, "/Authentication/Login");
        await app.WithDbAsync(async db => Assert.False(await db.Posts.AnyAsync(p => p.UserId == actor.Id && p.Content == marker)));
    }

    [Fact]
    public async Task CookieIssuedBeforeLockIsRejectedAfterImmediateUnlock()
    {
        var actor = await app.CreateUserAsync();
        var admin = await app.CreateUserAsync(AppRoles.Admin);
        using var client = app.CreateClient();
        using var login = await ContractAssertions.MvcLoginAsync(client, actor);
        await ContractAssertions.StatusAsync(login, HttpStatusCode.Redirect);
        var csrf = await ContractAssertions.AntiForgeryAsync(client);
        var originalStamp = await app.WithDbAsync(db => db.Users.Where(u => u.Id == actor.Id)
            .Select(u => u.SecurityStamp).SingleAsync());

        using var adminClient = app.CreateClient();
        using var adminLogin = await ContractAssertions.MvcLoginAsync(adminClient, admin);
        await ContractAssertions.StatusAsync(adminLogin, HttpStatusCode.Redirect);
        var adminCsrf = await ContractAssertions.AntiForgeryAsync(adminClient);
        using var locked = await adminClient.PostAsync("/Admin/LockUser", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["userId"] = actor.Id.ToString(), ["__RequestVerificationToken"] = adminCsrf
        }));
        await ContractAssertions.StatusAsync(locked, HttpStatusCode.Redirect);
        using var unlocked = await adminClient.PostAsync("/Admin/UnlockUser", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["userId"] = actor.Id.ToString(), ["__RequestVerificationToken"] = adminCsrf
        }));
        await ContractAssertions.StatusAsync(unlocked, HttpStatusCode.Redirect);
        await app.WithDbAsync(async db =>
        {
            var current = await db.Users.AsNoTracking().SingleAsync(u => u.Id == actor.Id);
            Assert.False(current.IsDeleted);
            Assert.True(current.LockoutEnd == null || current.LockoutEnd <= DateTimeOffset.Now);
            Assert.NotEqual(originalStamp, current.SecurityStamp);
        });

        var marker = "stale-cookie-after-unlock-" + Guid.NewGuid().ToString("N");
        using var denied = await client.PostAsync("/Home/CreatePost", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Content"] = marker, ["__RequestVerificationToken"] = csrf
        }));
        await ContractAssertions.StatusAsync(denied, HttpStatusCode.Redirect);
        ContractAssertions.RedirectPath(denied, "/Authentication/Login");
        Assert.False(await app.WithDbAsync(db => db.Posts.AnyAsync(p => p.UserId == actor.Id && p.Content == marker)));

        using var freshLogin = await ContractAssertions.MvcLoginAsync(client, actor);
        await ContractAssertions.StatusAsync(freshLogin, HttpStatusCode.Redirect);
        var freshCsrf = await ContractAssertions.AntiForgeryAsync(client);
        using var allowed = await client.PostAsync("/Home/CreatePost", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Content"] = marker, ["__RequestVerificationToken"] = freshCsrf
        }));
        await ContractAssertions.StatusAsync(allowed, HttpStatusCode.Redirect);
        Assert.True(await app.WithDbAsync(db => db.Posts.AnyAsync(p => p.UserId == actor.Id && p.Content == marker)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MvcPasswordChangeRevokesRefreshOnlyWhenPasswordChangeSucceeds(bool correctPassword)
    {
        var actor = await app.CreateUserAsync();
        var tokens = await app.LoginAsync(actor);
        using var client = app.CreateClient();
        using var login = await ContractAssertions.MvcLoginAsync(client, actor);
        await ContractAssertions.StatusAsync(login, HttpStatusCode.Redirect);
        var csrf = await ContractAssertions.AntiForgeryAsync(client);
        using var changed = await client.PostAsync("/Authentication/UpdatePassword", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["CurrentPassword"] = correctPassword ? actor.Password : "WrongPassword!",
            ["NewPassword"] = "NewAuditPassword@2345!", ["ConfirmPassword"] = "NewAuditPassword@2345!",
            ["__RequestVerificationToken"] = csrf
        }));
        await ContractAssertions.StatusAsync(changed, HttpStatusCode.Redirect);
        ContractAssertions.RedirectPath(changed, "/Settings");
        var activeTokens = await app.WithDbAsync(db => db.RefreshTokens.CountAsync(t => t.UserId == actor.Id && t.RevokedAt == null));
        Assert.Equal(correctPassword ? 0 : 1, activeTokens);
        using var api = app.CreateClient();
        using var refresh = await api.PostAsJsonAsync("/api/auth/refresh", new { tokens.RefreshToken });
        if (correctPassword) await ContractAssertions.ProblemAsync(refresh, HttpStatusCode.Unauthorized);
        else await ContractAssertions.StatusAsync(refresh, HttpStatusCode.OK);
        using var settings = await client.GetAsync("/Settings");
        await ContractAssertions.StatusAsync(settings, HttpStatusCode.OK);
    }
}
