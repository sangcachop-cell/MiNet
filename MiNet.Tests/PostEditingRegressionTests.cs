using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using MiNet.Tests.Infrastructure;

namespace MiNet.Tests;

[Collection(SqlIntegrationCollection.Name)]
[Trait("Category", "SqlIntegration")]
public class PostEditingRegressionTests(SqlAppFixture app)
{
    [Fact]
    public async Task EditingRepoCaptionPreservesRepoLanguageUpdatesDistinctHashtagsAndNoOpTimestamp()
    {
        var owner = await app.CreateUserAsync();
        var oldTag = "old" + Guid.NewGuid().ToString("N");
        var keepTag = "keep" + Guid.NewGuid().ToString("N");
        var newTag = "new" + Guid.NewGuid().ToString("N");
        using var client = await app.AuthenticatedClientAsync(owner);
        using var created = await client.PostAsJsonAsync("/api/explore/share", new
        {
            RepoFullName = "audit/" + Guid.NewGuid().ToString("N"),
            RepoHtmlUrl = "https://github.com/audit/placeholder",
            Language = "C#", Comment = $"#{oldTag} #{keepTag} #{keepTag}"
        });
        // Submit an exact matching GitHub URL: mismatched client snapshots must be rejected.
        await ContractAssertions.ProblemAsync(created, HttpStatusCode.BadRequest);
        var repo = "audit/" + Guid.NewGuid().ToString("N");
        using var shared = await client.PostAsJsonAsync("/api/explore/share", new
        {
            RepoFullName = repo, RepoHtmlUrl = "https://github.com/" + repo,
            Language = "C#", Comment = $"#{oldTag} #{keepTag} #{keepTag}"
        });
        var post = await ContractAssertions.JsonAsync(shared, HttpStatusCode.Created);
        var id = post.GetProperty("id").GetInt32();
        Assert.Equal("csharp", post.GetProperty("language").GetString());
        var content = $"Updated #{keepTag} #{newTag} #{newTag}";
        using var edit = await client.PutAsJsonAsync($"/api/posts/{id}", new { Content = content });
        var updated = await ContractAssertions.JsonAsync(edit);
        Assert.Equal("csharp", updated.GetProperty("language").GetString());
        Assert.Equal(repo, updated.GetProperty("repoShare").GetProperty("repoFullName").GetString());
        var savedTime = await app.WithDbAsync(async db =>
        {
            var hashtags = await db.Hashtags.AsNoTracking().Where(h => h.Name == "#" + oldTag || h.Name == "#" + keepTag || h.Name == "#" + newTag).ToListAsync();
            Assert.Equal(0, hashtags.Where(h => h.Name == "#" + oldTag).Sum(h => h.Count));
            Assert.Equal(1, hashtags.Where(h => h.Name == "#" + keepTag).Sum(h => h.Count));
            Assert.Equal(1, hashtags.Where(h => h.Name == "#" + newTag).Sum(h => h.Count));
            var saved = await db.Posts.AsNoTracking().SingleAsync(p => p.Id == id);
            Assert.Equal(content, saved.Content);
            Assert.Equal("csharp", saved.Language);
            return saved.DateUpdate;
        });
        using var noOp = await client.PutAsJsonAsync($"/api/posts/{id}", new { Content = content });
        await ContractAssertions.StatusAsync(noOp, HttpStatusCode.OK);
        Assert.Equal(savedTime, await app.WithDbAsync(db => db.Posts.Where(p => p.Id == id).Select(p => p.DateUpdate).SingleAsync()));
        using var fenced = await client.PutAsJsonAsync($"/api/posts/{id}", new { Content = $"#{newTag}\n```python\nprint('audit')\n```" });
        Assert.Equal("python", (await ContractAssertions.JsonAsync(fenced)).GetProperty("language").GetString());
        using var plain = await client.PutAsJsonAsync($"/api/posts/{id}", new { Content = "Plain caption" });
        Assert.Equal("csharp", (await ContractAssertions.JsonAsync(plain)).GetProperty("language").GetString());
    }
}
