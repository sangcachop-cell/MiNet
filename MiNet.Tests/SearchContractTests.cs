using System.Net;
using Microsoft.EntityFrameworkCore;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Models;
using MiNet.Tests.Infrastructure;

namespace MiNet.Tests;

[Collection(SqlIntegrationCollection.Name)]
[Trait("Category", "SqlIntegration")]
public class SearchContractTests(SqlAppFixture app)
{
    [Fact]
    public async Task SearchReturnsPagedSafeUsersAndVisiblePostsWithoutLeakingHiddenCounts()
    {
        var marker = "search" + Guid.NewGuid().ToString("N");
        var target = await app.CreateUserAsync(name: marker);
        var deleted = await app.CreateUserAsync(name: marker + " deleted");
        var locked = await app.CreateUserAsync(name: marker + " locked");
        await app.CreateUserAsync(AppRoles.Admin, marker + " admin");
        var viewer = await app.CreateUserAsync();
        var visible1 = await app.SeedPostAsync(target.Id, marker + " public one");
        var visible2 = await app.SeedPostAsync(target.Id, marker + " public two");
        await app.SeedPostAsync(target.Id, marker + " private", isPrivate: true);
        await app.SeedPostAsync(target.Id, marker + " removed", isDeleted: true);
        await app.SeedPostAsync(deleted.Id, marker + " deleted author");
        await app.SeedPostAsync(locked.Id, marker + " locked author");
        await app.WithDbAsync(async db =>
        {
            var user = await db.Users.SingleAsync(u => u.Id == deleted.Id);
            user.IsDeleted = true;
            await db.SaveChangesAsync();
        });
        await app.WithUserManagerAsync(async manager =>
        {
            var user = await manager.FindByIdAsync(locked.Id.ToString());
            Assert.NotNull(user);
            Assert.True((await manager.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddHours(1))).Succeeded);
        });
        using var client = await app.AuthenticatedClientAsync(viewer);
        using var response = await client.GetAsync($"/api/search?q={marker}&type=all&skip=0&take=1");
        var result = await ContractAssertions.JsonAsync(response);
        Assert.Equal(new[] { "hashtag", "posts", "query", "users" }, result.EnumerateObject().Select(p => p.Name).Order().ToArray());
        Assert.Equal(marker, result.GetProperty("query").GetString());
        ContractAssertions.Page(result.GetProperty("posts"), 2, 0, 1, visible2);
        ContractAssertions.Page(result.GetProperty("users"), 1, 0, 1, target.Id);
        ContractAssertions.NoPrivateIdentityFields(result);
        using var page2 = await client.GetAsync($"/api/search?q={marker}&type=all&skip=1&take=1");
        var second = await ContractAssertions.JsonAsync(page2);
        ContractAssertions.Page(second.GetProperty("posts"), 2, 1, 1, visible1);
        ContractAssertions.Page(second.GetProperty("users"), 1, 1, 1);
    }

    [Fact]
    public async Task HashtagSearchMatchesWholeTagAndMaintainsVisibility()
    {
        var owner = await app.CreateUserAsync();
        var viewer = await app.CreateUserAsync();
        var tag = "tag" + Guid.NewGuid().ToString("N");
        var exact = await app.SeedPostAsync(owner.Id, $"Exact #{tag}!");
        await app.SeedPostAsync(owner.Id, $"Longer #{tag}sharp");
        await app.SeedPostAsync(owner.Id, $"Private #{tag}", isPrivate: true);
        await app.SeedPostAsync(owner.Id, $"Deleted #{tag}", isDeleted: true);
        using var client = await app.AuthenticatedClientAsync(viewer);
        foreach (var query in new[] { "hashtag=" + tag.ToUpperInvariant(), "q=" + Uri.EscapeDataString("#" + tag) })
        {
            using var response = await client.GetAsync($"/api/search?{query}&type=posts&take=50");
            var result = await ContractAssertions.JsonAsync(response);
            Assert.Equal("#" + tag, result.GetProperty("hashtag").GetString());
            ContractAssertions.Page(result.GetProperty("posts"), 1, 0, 50, exact);
            ContractAssertions.NoPrivateIdentityFields(result);
        }
    }

    [Theory]
    [InlineData("type=invalid")]
    [InlineData("hashtag=bad-tag")]
    public async Task InvalidSearchInputReturnsProblemDetails(string query)
    {
        var user = await app.CreateUserAsync();
        using var client = await app.AuthenticatedClientAsync(user);
        using var response = await client.GetAsync("/api/search?q=test&" + query);
        await ContractAssertions.ProblemAsync(response, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task EmptySearchHasEmptyPagesAndOverlongQueryIsRejected()
    {
        var user = await app.CreateUserAsync();
        using var client = await app.AuthenticatedClientAsync(user);
        using var empty = await client.GetAsync("/api/search?q=%20%20&take=2");
        var result = await ContractAssertions.JsonAsync(empty);
        ContractAssertions.Page(result.GetProperty("posts"), 0, 0, 2);
        ContractAssertions.Page(result.GetProperty("users"), 0, 0, 2);
        using var longQuery = await client.GetAsync("/api/search?q=" + new string('a', 201));
        await ContractAssertions.ProblemAsync(longQuery, HttpStatusCode.BadRequest);
    }
}
