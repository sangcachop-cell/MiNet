using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Models;
using MiNet.Tests.Infrastructure;

namespace MiNet.Tests;

[Collection(SqlIntegrationCollection.Name)]
[Trait("Category", "SqlIntegration")]
public class ProfileContractTests(SqlAppFixture app)
{
    [Theory]
    [InlineData("self")]
    [InlineData("none")]
    [InlineData("friends")]
    [InlineData("requestSent")]
    [InlineData("requestReceived")]
    public async Task PublicProfileHasSafeDtoVisibleCountsAndActionableRelationshipIds(string relationship)
    {
        var target = await app.CreateUserAsync();
        var viewer = relationship == "self" ? target : await app.CreateUserAsync();
        await app.SeedPostAsync(target.Id, "Visible profile post");
        await app.SeedPostAsync(target.Id, "Private profile post", isPrivate: true);
        await app.SeedPostAsync(target.Id, "Deleted profile post", isDeleted: true);
        var relationshipId = await app.WithDbAsync(async db =>
        {
            db.UserLanguages.Add(new UserLanguage { UserId = target.Id, Language = "C#", RepoCount = 3 });
            int? id = null;
            if (relationship == "friends")
            {
                var friendship = new Friendship { SenderId = target.Id, ReceiverId = viewer.Id, DateCreated = DateTime.Now };
                db.Friendships.Add(friendship);
                await db.SaveChangesAsync();
                id = friendship.Id;
            }
            else if (relationship.StartsWith("request"))
            {
                var request = new FriendRequest
                {
                    SenderId = relationship == "requestSent" ? viewer.Id : target.Id,
                    ReceiverId = relationship == "requestSent" ? target.Id : viewer.Id,
                    Status = FriendshipStatus.Pending, DateCreated = DateTime.Now, DateUpdated = DateTime.Now
                };
                db.FriendRequests.Add(request);
                await db.SaveChangesAsync();
                id = request.Id;
            }
            await db.SaveChangesAsync();
            return id;
        });
        using var client = await app.AuthenticatedClientAsync(viewer);
        using var response = await client.GetAsync($"/api/users/{target.Id}");
        var profile = await ContractAssertions.JsonAsync(response);
        ContractAssertions.NoPrivateIdentityFields(profile);
        Assert.Equal(target.Id, profile.GetProperty("id").GetInt32());
        Assert.Equal(target.UserName, profile.GetProperty("userName").GetString());
        Assert.Equal(relationship, profile.GetProperty("relationshipStatus").GetString());
        Assert.Equal(relationship == "self" ? 2 : 1, profile.GetProperty("postsCount").GetInt32());
        Assert.Equal(relationship == "friends" ? 1 : 0, profile.GetProperty("friendsCount").GetInt32());
        Assert.Equal(3, Assert.Single(profile.GetProperty("languages").EnumerateArray()).GetProperty("repoCount").GetInt32());
        Assert.Equal(relationship == "friends" ? relationshipId : null, profile.GetProperty("friendshipId").GetInt32OrNull());
        Assert.Equal(relationship.StartsWith("request") ? relationshipId : null, profile.GetProperty("pendingRequestId").GetInt32OrNull());
    }

    [Theory]
    [InlineData("deleted")]
    [InlineData("locked")]
    [InlineData("admin")]
    public async Task UnavailablePublicProfilesReturn404(string state)
    {
        var target = await app.CreateUserAsync(state == "admin" ? AppRoles.Admin : AppRoles.User);
        var viewer = await app.CreateUserAsync();
        if (state == "deleted")
            await app.WithDbAsync(async db =>
            {
                var user = await db.Users.SingleAsync(u => u.Id == target.Id);
                user.IsDeleted = true;
                await db.SaveChangesAsync();
            });
        if (state == "locked")
            await app.WithUserManagerAsync(async manager =>
            {
                var user = await manager.FindByIdAsync(target.Id.ToString());
                Assert.NotNull(user);
                Assert.True((await manager.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddHours(1))).Succeeded);
            });
        using var client = await app.AuthenticatedClientAsync(viewer);
        using var response = await client.GetAsync($"/api/users/{target.Id}");
        await ContractAssertions.ProblemAsync(response, HttpStatusCode.NotFound);
        using var posts = await client.GetAsync($"/api/users/{target.Id}/posts");
        await ContractAssertions.ProblemAsync(posts, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task UpdateProfileChangesOnlyCallerAndRejectsDuplicateUsername()
    {
        var owner = await app.CreateUserAsync();
        var other = await app.CreateUserAsync();
        using var client = await app.AuthenticatedClientAsync(owner);
        using var updated = await client.PutAsJsonAsync("/api/me", new { Name = "Updated Audit Name", UserName = "updated-" + owner.Id, Bio = "Updated bio" });
        await ContractAssertions.StatusAsync(updated, HttpStatusCode.OK);
        await app.WithDbAsync(async db =>
        {
            var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == owner.Id);
            Assert.Equal("Updated Audit Name", user.Name);
            Assert.Equal("Updated bio", user.Bio);
            Assert.Equal("updated-" + owner.Id, user.UserName);
            var untouched = await db.Users.AsNoTracking().SingleAsync(u => u.Id == other.Id);
            Assert.Equal(other.UserName, untouched.UserName);
            Assert.Equal("Audit Test User", untouched.Name);
        });
        var otherPostId = await app.SeedPostAsync(other.Id, "Profile rename notification test");
        using var liked = await client.PostAsync($"/api/posts/{otherPostId}/like", null);
        await ContractAssertions.StatusAsync(liked, HttpStatusCode.OK);
        var notification = await app.WithDbAsync(db => db.Notifications.AsNoTracking()
            .SingleAsync(n => n.UserId == other.Id && n.PostId == otherPostId));
        Assert.Contains("Updated Audit Name", notification.Message);

        using var duplicate = await client.PutAsJsonAsync("/api/me", new { Name = "Duplicate", other.UserName, Bio = "No overwrite" });
        await ContractAssertions.ProblemAsync(duplicate, HttpStatusCode.Conflict);
        using var invalid = await client.PutAsJsonAsync("/api/me", new { Name = " ", UserName = " ", Bio = "Invalid" });
        await ContractAssertions.ProblemAsync(invalid, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task PasswordChangeChecksCurrentPasswordRevokesRefreshAndInvalidatesAccessTokens()
    {
        var user = await app.CreateUserAsync();
        var auth = await app.LoginAsync(user);
        using var client = app.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", auth.AccessToken);
        using var wrong = await client.PutAsJsonAsync("/api/me/password", new
        {
            CurrentPassword = "Wrong@1234!", NewPassword = "ChangedAudit@1234!", ConfirmPassword = "ChangedAudit@1234!"
        });
        await ContractAssertions.ProblemAsync(wrong, HttpStatusCode.BadRequest);
        Assert.True(await app.WithDbAsync(db => db.RefreshTokens.AnyAsync(t => t.UserId == user.Id && t.RevokedAt == null)));
        using var changed = await client.PutAsJsonAsync("/api/me/password", new
        {
            CurrentPassword = user.Password, NewPassword = "ChangedAudit@1234!", ConfirmPassword = "ChangedAudit@1234!"
        });
        await ContractAssertions.StatusAsync(changed, HttpStatusCode.NoContent);
        Assert.False(await app.WithDbAsync(db => db.RefreshTokens.AnyAsync(t => t.UserId == user.Id && t.RevokedAt == null)));
        using var refresh = await client.PostAsJsonAsync("/api/auth/refresh", new { auth.RefreshToken });
        await ContractAssertions.ProblemAsync(refresh, HttpStatusCode.Unauthorized);
        using var me = await client.GetAsync("/api/me");
        await ContractAssertions.ProblemAsync(me, HttpStatusCode.Unauthorized);
        using var oldLogin = await client.PostAsJsonAsync("/api/auth/login", new { user.Email, user.Password });
        await ContractAssertions.ProblemAsync(oldLogin, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task GitHubPublicMetadataSyncAndRemovalNeverChangeExternalIdentityLogins()
    {
        var user = await app.CreateUserAsync();
        await app.WithUserManagerAsync(async manager =>
        {
            var account = await manager.FindByIdAsync(user.Id.ToString());
            Assert.NotNull(account);
            Assert.True((await manager.AddLoginAsync(account, new UserLoginInfo("GitHub", "audit-provider-" + user.Id, "GitHub"))).Succeeded);
        });
        await app.WithDbAsync(async db =>
        {
            var account = await db.Users.SingleAsync(u => u.Id == user.Id);
            account.GitHubId = 1234567;
            await db.SaveChangesAsync();
        });
        using var client = await app.AuthenticatedClientAsync(user);
        using var synced = await client.PostAsJsonAsync("/api/me/github", new { GitHubLogin = "audit-public-profile" });
        await ContractAssertions.StatusAsync(synced, HttpStatusCode.OK);
        await app.WithDbAsync(async db =>
        {
            var account = await db.Users.AsNoTracking().SingleAsync(u => u.Id == user.Id);
            Assert.Equal("audit-public-profile", account.GitHubLogin);
            Assert.Equal(1234567L, account.GitHubId);
            Assert.NotNull(account.GitHubSyncedAt);
            Assert.Equal(3, (await db.UserLanguages.SingleAsync(l => l.UserId == user.Id)).RepoCount);
            Assert.Equal(1, await db.UserLogins.CountAsync(l => l.UserId == user.Id));
        });
        using var removed = await client.DeleteAsync("/api/me/github");
        var removedProfile = await ContractAssertions.JsonAsync(removed);
        Assert.True(removedProfile.GetProperty("gitHubLogin").ValueKind == System.Text.Json.JsonValueKind.Null);
        await app.WithDbAsync(async db =>
        {
            var account = await db.Users.AsNoTracking().SingleAsync(u => u.Id == user.Id);
            Assert.Null(account.GitHubLogin);
            Assert.False(await db.UserLanguages.AnyAsync(l => l.UserId == user.Id));
            Assert.Equal(1, await db.UserLogins.CountAsync(l => l.UserId == user.Id));
        });
    }
}

internal static class JsonElementExtensions
{
    public static int? GetInt32OrNull(this System.Text.Json.JsonElement value) =>
        value.ValueKind == System.Text.Json.JsonValueKind.Null ? null : value.GetInt32();
}
