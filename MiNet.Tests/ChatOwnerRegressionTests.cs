using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Services;
using MiNet.Tests.Infrastructure;

namespace MiNet.Tests;

[Collection(SqlIntegrationCollection.Name)]
[Trait("Category", "SqlIntegration")]
public class ChatOwnerRegressionTests(SqlAppFixture app)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InactiveOwnerSummaryProjectsSuccessorBeforeAnyWriteAndUnlockDoesNotUndoPersistedSuccession(bool deleted)
    {
        var owner = await app.CreateUserAsync();
        var skipped = await app.CreateUserAsync();
        var first = await app.CreateUserAsync();
        var second = await app.CreateUserAsync();
        var group = await ChatAsync(service => service.CreateConversationAsync(
            new List<int> { owner.Id, skipped.Id, first.Id, second.Id }, "Inactive owner projection", owner.Id));
        var candidates = await app.WithDbAsync(async db =>
        {
            var members = await db.ConversationMembers.Where(m => m.ConversationId == group.Id).ToListAsync();
            foreach (var member in members)
                member.JoinedDate = DateTime.Now.Date.AddDays(member.UserId == owner.Id ? -5 : member.UserId == skipped.Id ? -4 : -3);
            await db.Users.Where(u => u.Id == skipped.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsDeleted, true));
            if (deleted) await db.Users.Where(u => u.Id == owner.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsDeleted, true));
            else await db.Users.Where(u => u.Id == owner.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.LockoutEnd, DateTimeOffset.Now.AddDays(1)));
            await db.SaveChangesAsync();
            return members.Where(m => m.UserId == first.Id || m.UserId == second.Id).OrderBy(m => m.Id).Select(m => m.UserId).ToArray();
        });
        var successor = candidates[0];
        var ordinary = candidates[1];
        var summary = await ChatAsync(service => service.GetConversationSummaryAsync(group.Id, successor));
        AssertOwner(summary!, successor, "Owner");
        var list = await ChatAsync(service => service.GetConversationPageAsync(successor));
        AssertOwner(Assert.Single(list.Items), successor, "Owner");
        await AssertPersistedOwnerAsync(group.Id, owner.Id);
        await app.WithDbAsync(db => db.Users.Where(u => u.Id == owner.Id).ExecuteUpdateAsync(s => s
            .SetProperty(u => u.IsDeleted, false).SetProperty(u => u.LockoutEnd, (DateTimeOffset?)null)));
        AssertOwner((await ChatAsync(service => service.GetConversationSummaryAsync(group.Id, successor)))!, owner.Id, "Member");
        if (deleted) await app.WithDbAsync(db => db.Users.Where(u => u.Id == owner.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsDeleted, true)));
        else await app.WithDbAsync(db => db.Users.Where(u => u.Id == owner.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.LockoutEnd, DateTimeOffset.Now.AddDays(1))));
        var denied = await Assert.ThrowsAsync<ChatOperationException>(() => ChatAsync(service => service.RenameGroupAsync(group.Id, ordinary, "Unauthorized rename")));
        Assert.Equal(403, denied.StatusCode);
        await AssertPersistedOwnerAsync(group.Id, owner.Id);
        AssertOwner(await ChatAsync(service => service.RenameGroupAsync(group.Id, successor, "Successor can manage")), successor, "Owner");
        await AssertPersistedOwnerAsync(group.Id, successor);
        await app.WithDbAsync(db => db.Users.Where(u => u.Id == owner.Id).ExecuteUpdateAsync(s => s
            .SetProperty(u => u.IsDeleted, false).SetProperty(u => u.LockoutEnd, (DateTimeOffset?)null)));
        AssertOwner((await ChatAsync(service => service.GetConversationSummaryAsync(group.Id, successor)))!, successor, "Owner");
        var transferred = await ChatAsync(service => service.TransferOwnershipAsync(group.Id, successor, ordinary));
        AssertOwner(transferred, ordinary, "Member");
        await AssertPersistedOwnerAsync(group.Id, ordinary);
    }
    private static void AssertOwner(ConversationSummaryApiDto summary, int ownerId, string myRole)
    {
        Assert.Equal(myRole, summary.MyRole);
        Assert.Equal(ownerId, Assert.Single(summary.Members, member => member.Role == "Owner").UserId);
    }
    private Task AssertPersistedOwnerAsync(int room, int expected) => app.WithDbAsync(async db =>
        Assert.Equal(expected, await db.ConversationMembers.Where(m => m.ConversationId == room && m.Role == "Owner").Select(m => m.UserId).SingleAsync()));
    private async Task<T> ChatAsync<T>(Func<IChatService, Task<T>> action)
    {
        using var scope = app.Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<IChatService>());
    }
}
