using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using MiNet.Data.Models;
using MiNet.Tests.Infrastructure;

namespace MiNet.Tests;

[Collection(SqlIntegrationCollection.Name)]
[Trait("Category", "SqlIntegration")]
public class PostVisibilityRegressionTests(SqlAppFixture app)
{
    [Fact]
    public async Task PrivateAndDeletedPostsAreHiddenFromFeedProfileFavoritesAndSearch()
    {
        var owner = await app.CreateUserAsync();
        var viewer = await app.CreateUserAsync();
        var marker = "visibility" + Guid.NewGuid().ToString("N");
        var visible = await app.SeedPostAsync(owner.Id, marker + " public");
        var privateId = await app.SeedPostAsync(owner.Id, marker + " private", isPrivate: true);
        var deletedId = await app.SeedPostAsync(owner.Id, marker + " deleted", isDeleted: true);
        await app.WithDbAsync(async db =>
        {
            db.Favorites.AddRange(new[] { visible, privateId, deletedId }.Select(id =>
                new Favorite { UserId = viewer.Id, PostId = id, DateCreated = DateTime.Now }));
            await db.SaveChangesAsync();
        });
        using var client = await app.AuthenticatedClientAsync(viewer);
        using var privateResponse = await client.GetAsync($"/api/posts/{privateId}");
        await ContractAssertions.ProblemAsync(privateResponse, HttpStatusCode.Forbidden);
        using var deletedResponse = await client.GetAsync($"/api/posts/{deletedId}");
        await ContractAssertions.ProblemAsync(deletedResponse, HttpStatusCode.NotFound);
        using var profileResponse = await client.GetAsync($"/api/users/{owner.Id}/posts?skip=0&take=1");
        ContractAssertions.Page(await ContractAssertions.JsonAsync(profileResponse), 1, 0, 1, visible);
        using var favoritesResponse = await client.GetAsync("/api/favorites?skip=0&take=1");
        ContractAssertions.Page(await ContractAssertions.JsonAsync(favoritesResponse), 1, 0, 1, visible);
        using var searchResponse = await client.GetAsync($"/api/search?q={marker}&type=posts&take=50");
        var search = await ContractAssertions.JsonAsync(searchResponse);
        ContractAssertions.Page(search.GetProperty("posts"), 1, 0, 50, visible);
        using var feedResponse = await client.GetAsync("/api/feed?take=50");
        var feed = await ContractAssertions.JsonAsync(feedResponse);
        var feedIds = feed.GetProperty("items").EnumerateArray().Select(p => p.GetProperty("id").GetInt32()).ToArray();
        Assert.Contains(visible, feedIds);
        Assert.DoesNotContain(privateId, feedIds);
        Assert.DoesNotContain(deletedId, feedIds);
        using var ownerClient = await app.AuthenticatedClientAsync(owner);
        using var ownResponse = await ownerClient.GetAsync($"/api/users/{owner.Id}/posts?take=50");
        ContractAssertions.Page(await ContractAssertions.JsonAsync(ownResponse), 2, 0, 50, privateId, visible);
    }

    [Fact]
    public async Task ProfileAndFavoritesPagesHaveStableTieBreakerCountsAndSafeBounds()
    {
        var owner = await app.CreateUserAsync();
        var viewer = await app.CreateUserAsync();
        var first = await app.SeedPostAsync(owner.Id, "First page fixture");
        var second = await app.SeedPostAsync(owner.Id, "Second page fixture");
        var third = await app.SeedPostAsync(owner.Id, "Third page fixture");
        var timestamp = DateTime.Now.AddMinutes(-1);
        await app.WithDbAsync(async db =>
        {
            await db.Posts.Where(p => p.UserId == owner.Id).ExecuteUpdateAsync(s => s.SetProperty(p => p.DateCreated, timestamp));
            db.Favorites.AddRange(new[] { first, second, third }.Select(id =>
                new Favorite { UserId = viewer.Id, PostId = id, DateCreated = timestamp }));
            await db.SaveChangesAsync();
        });
        using var client = await app.AuthenticatedClientAsync(viewer);
        foreach (var route in new[] { $"/api/users/{owner.Id}/posts", "/api/favorites" })
        {
            using var page1 = await client.GetAsync(route + "?skip=0&take=2");
            ContractAssertions.Page(await ContractAssertions.JsonAsync(page1), 3, 0, 2, third, second);
            using var page2 = await client.GetAsync(route + "?skip=2&take=2");
            ContractAssertions.Page(await ContractAssertions.JsonAsync(page2), 3, 2, 2, first);
            using var bounded = await client.GetAsync(route + "?skip=-1&take=1000");
            ContractAssertions.Page(await ContractAssertions.JsonAsync(bounded), 3, 0, 50, third, second, first);
            using var defaultTake = await client.GetAsync(route + "?take=0");
            ContractAssertions.Page(await ContractAssertions.JsonAsync(defaultTake), 3, 0, 20, third, second, first);
            using var pastEnd = await client.GetAsync(route + "?skip=2147483647&take=50");
            ContractAssertions.Page(await ContractAssertions.JsonAsync(pastEnd), 3, int.MaxValue, 50);
        }
    }

    [Fact]
    public async Task OutsiderCannotMutateOwnerPostOrCommentAndPrivateInteractionsWriteNothing()
    {
        var owner = await app.CreateUserAsync();
        var intruder = await app.CreateUserAsync();
        var postId = await app.SeedPostAsync(owner.Id, "Original owner content");
        var privateId = await app.SeedPostAsync(owner.Id, "Private owner content", isPrivate: true);
        var commentId = await app.WithDbAsync(async db =>
        {
            var comment = new Comment { UserId = owner.Id, PostId = postId, Content = "Owner comment",
                DateCreated = DateTime.Now, DateUpdated = DateTime.Now };
            db.Comments.Add(comment);
            await db.SaveChangesAsync();
            return comment.Id;
        });
        using var client = await app.AuthenticatedClientAsync(intruder);
        using var edit = await client.PutAsJsonAsync($"/api/posts/{postId}", new { Content = "Unauthorized edit" });
        await ContractAssertions.ProblemAsync(edit, HttpStatusCode.Forbidden);
        using var delete = await client.DeleteAsync($"/api/posts/{postId}");
        await ContractAssertions.ProblemAsync(delete, HttpStatusCode.Forbidden);
        using var visibility = await client.PostAsync($"/api/posts/{postId}/visibility", null);
        await ContractAssertions.ProblemAsync(visibility, HttpStatusCode.Forbidden);
        using var commentDelete = await client.DeleteAsync($"/api/comments/{commentId}");
        await ContractAssertions.ProblemAsync(commentDelete, HttpStatusCode.Forbidden);
        foreach (var action in new[] { "like", "favorite", "report" })
        {
            using var rejected = await client.PostAsync($"/api/posts/{privateId}/{action}", null);
            await ContractAssertions.ProblemAsync(rejected, HttpStatusCode.Forbidden);
        }
        using var addComment = await client.PostAsJsonAsync($"/api/posts/{privateId}/comments", new { Content = "Unauthorized" });
        await ContractAssertions.ProblemAsync(addComment, HttpStatusCode.Forbidden);
        await app.WithDbAsync(async db =>
        {
            var post = await db.Posts.AsNoTracking().SingleAsync(p => p.Id == postId);
            Assert.Equal("Original owner content", post.Content);
            Assert.False(post.IsDeleted);
            Assert.False(post.IsPrivate);
            Assert.True(await db.Comments.AnyAsync(c => c.Id == commentId));
            Assert.False(await db.Comments.AnyAsync(c => c.PostId == privateId));
            Assert.False(await db.Likes.AnyAsync(l => l.PostId == privateId));
            Assert.False(await db.Favorites.AnyAsync(f => f.PostId == privateId));
            Assert.False(await db.Reports.AnyAsync(r => r.PostId == privateId));
        });
    }
}
