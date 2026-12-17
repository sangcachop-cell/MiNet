using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiNet.Data;
using MiNet.Data.Models;
using MiNet.Data.Services;
using MiNet.Tests.Infrastructure;

namespace MiNet.Tests;

[Collection(SqlIntegrationCollection.Name)]
[Trait("Category", "SqlIntegration")]
public class OracleCompatibilityRegressionTests(SqlAppFixture app)
{
    [Fact]
    public async Task EmptyAndLongNclobContentAndVietnameseRoundTripCleanly()
    {
        var user = await app.CreateUserAsync(name: "Nguyễn Tấn Sang");
        var longPost = "Đoạn mã dài " + new string('A', 4500) + " TiếngViệtUniqueToken99";
        var longMsg = "Tin nhắn dài " + new string('B', 3200) + " ChatToken88";

        var emptyPostId = await app.SeedPostAsync(user.Id, string.Empty);
        var longPostId = await app.SeedPostAsync(user.Id, longPost);

        var other = await app.CreateUserAsync(name: "Trần Minh Tuấn");
        int convId;
        int emptyMsgId;
        int longMsgId;
        using (var scope = app.Services.CreateScope())
        {
            var chat = scope.ServiceProvider.GetRequiredService<IChatService>();
            convId = (await chat.GetOrCreatePrivateConversationAsync(user.Id, other.Id)).Conversation.Id;
            emptyMsgId = (await chat.SaveMessageAsync(convId, user.Id, string.Empty, MessageType.Image, "/attachments/chat/sample.png")).Id;
            longMsgId = (await chat.SaveMessageAsync(convId, user.Id, longMsg, MessageType.Text)).Id;
        }

        await app.WithDbAsync(async db =>
        {
            var savedEmptyPost = await db.Posts.AsNoTracking().SingleAsync(p => p.Id == emptyPostId);
            Assert.Equal(string.Empty, savedEmptyPost.Content);

            var savedLongPost = await db.Posts.AsNoTracking().SingleAsync(p => p.Id == longPostId);
            Assert.Equal(longPost, savedLongPost.Content);

            var savedEmptyMsg = await db.Messages.AsNoTracking().SingleAsync(m => m.Id == emptyMsgId);
            Assert.Equal(string.Empty, savedEmptyMsg.Content);

            var savedLongMsg = await db.Messages.AsNoTracking().SingleAsync(m => m.Id == longMsgId);
            Assert.Equal(longMsg, savedLongMsg.Content);
        });

        // Verify case-insensitive search on NCLOB & NVARCHAR2 in Oracle.
        using (var scope = app.Services.CreateScope())
        {
            var search = scope.ServiceProvider.GetRequiredService<ISearchService>();
            var foundPosts = await search.SearchPostsAsync(user.Id, query: "tiếngviệtuniquetoken99", take: 10);
            Assert.Contains(foundPosts.Items, p => p.Id == longPostId);

            var chat = scope.ServiceProvider.GetRequiredService<IChatService>();
            var foundMsgs = await chat.GetMessagesPageAsync(convId, user.Id, search: "chattoken88");
            Assert.Contains(foundMsgs.Items, m => m.Id == longMsgId);
        }
    }

    [Fact]
    public async Task OracleAppLockIsReentrantWithinSameTransaction()
    {
        await app.WithDbAsync(async db =>
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            await ParityQueries.LockAsync(db, "minet:oracle-reentrant-test");
            await ParityQueries.LockAsync(db, "minet:oracle-reentrant-test");
            await tx.CommitAsync();
        });
    }
}
