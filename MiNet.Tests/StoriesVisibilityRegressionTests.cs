using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiNet.Data.Models;
using MiNet.Data.Services;
using MiNet.Tests.Infrastructure;

namespace MiNet.Tests;

[Collection(SqlIntegrationCollection.Name)]
[Trait("Category", "SqlIntegration")]
public class StoriesVisibilityRegressionTests(SqlAppFixture app)
{
    [Fact]
    public async Task StoryListExcludesSoftDeletedExpiredAndUnavailableAuthorsOnRealSql()
    {
        var active = await app.CreateUserAsync();
        var deleted = await app.CreateUserAsync();
        var locked = await app.CreateUserAsync();
        var now = DateTime.Now;
        var stories = new[]
        {
            new Story { UserId = active.Id, DateCreated = now.AddMinutes(-1), ImageUrl = "/images/audit-active.png" },
            new Story { UserId = active.Id, DateCreated = now.AddMinutes(-2), IsDeleted = true, ImageUrl = "/images/audit-soft-deleted.png" },
            new Story { UserId = active.Id, DateCreated = now.AddHours(-25), ImageUrl = "/images/audit-expired.png" },
            new Story { UserId = deleted.Id, DateCreated = now.AddMinutes(-3), ImageUrl = "/images/audit-deleted-owner.png" },
            new Story { UserId = locked.Id, DateCreated = now.AddMinutes(-4), ImageUrl = "/images/audit-locked-owner.png" }
        };
        await app.WithDbAsync(async db =>
        {
            await db.Users.Where(u => u.Id == deleted.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsDeleted, true));
            await db.Users.Where(u => u.Id == locked.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.LockoutEnd, new DateTimeOffset(now.AddHours(1))));
            db.Stories.AddRange(stories);
            await db.SaveChangesAsync();
        });
        using var scope = app.Services.CreateScope();
        var actual = await scope.ServiceProvider.GetRequiredService<IStoriesService>().GetAllStoriesAsync();
        var ownedIds = stories.Select(s => s.Id).ToHashSet();
        var visible = actual.Where(s => ownedIds.Contains(s.Id)).ToArray();
        Assert.Single(visible);
        Assert.Equal(stories[0].Id, visible[0].Id);
        Assert.Equal(active.Id, visible[0].User.Id);
    }
}
