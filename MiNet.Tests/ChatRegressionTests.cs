using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiNet.Data;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Models;
using MiNet.Data.Services;
using MiNet.Tests.Infrastructure;

namespace MiNet.Tests;

[Collection(SqlIntegrationCollection.Name)]
[Trait("Category", "SqlIntegration")]
public class ChatRegressionTests(SqlAppFixture app)
{
    [Fact]
    public async Task ReadCursorPersistsMonotonicallyAcrossStaleReadsAndRejectsAnotherRoomsMessage()
    {
        var reader = await app.CreateUserAsync();
        var sender = await app.CreateUserAsync();
        var room = await CreateGroupAsync(sender.Id, "Read cursor regression", reader.Id);
        var ids = await SeedMessagesAsync(room, sender.Id, 4, DateTime.Now);
        var otherRoom = await CreateGroupAsync(sender.Id, "Foreign cursor regression", reader.Id);
        var foreign = await ChatAsync(chat => chat.SaveMessageAsync(otherRoom, sender.Id, "Foreign cursor", MessageType.Text));
        using var client = await app.AuthenticatedClientAsync(reader);

        using var firstResponse = await client.PostAsJsonAsync($"/api/conversations/{room}/read", new { LastReadMessageId = ids[2] });
        var first = await ReadJsonAsync<ChatReadReceiptApiDto>(firstResponse);
        Assert.Equal(room, first.ConversationId);
        Assert.Equal(reader.Id, first.UserId);
        Assert.Equal(ids[2], first.LastReadMessageId);
        Assert.NotNull(first.LastReadAt);

        var newer = await ChatAsync(chat => chat.SaveMessageAsync(room, sender.Id, "Arrived after the read", MessageType.Text));
        using var staleResponse = await client.PostAsJsonAsync($"/api/conversations/{room}/read", new { LastReadMessageId = ids[0] });
        var stale = await ReadJsonAsync<ChatReadReceiptApiDto>(staleResponse);
        Assert.Equal(first.LastReadMessageId, stale.LastReadMessageId);
        Assert.Equal(first.LastReadAt, stale.LastReadAt);
        var summary = await ChatAsync(chat => chat.GetConversationSummaryAsync(room, reader.Id));
        Assert.NotNull(summary);
        Assert.Equal(2, summary.UnreadCount);
        Assert.Equal(ids[2], summary.LastReadMessageId);

        using var foreignResponse = await client.PostAsJsonAsync($"/api/conversations/{room}/read", new { LastReadMessageId = foreign.Id });
        await ContractAssertions.ProblemAsync(foreignResponse, HttpStatusCode.BadRequest);
        await app.WithDbAsync(async db =>
        {
            var member = await db.ConversationMembers.AsNoTracking().SingleAsync(m => m.ConversationId == room && m.UserId == reader.Id);
            Assert.Equal(ids[2], member.LastReadMessageId);
            Assert.Equal(first.LastReadAt, member.LastReadAt);
        });

        using var latestResponse = await client.PostAsJsonAsync($"/api/conversations/{room}/read", new { });
        var latest = await ReadJsonAsync<ChatReadReceiptApiDto>(latestResponse);
        Assert.Equal(newer.Id, latest.LastReadMessageId);
        Assert.True(latest.LastReadAt >= first.LastReadAt);
        using var repeatedStaleResponse = await client.PostAsJsonAsync($"/api/conversations/{room}/read", new { LastReadMessageId = ids[1] });
        var repeatedStale = await ReadJsonAsync<ChatReadReceiptApiDto>(repeatedStaleResponse);
        Assert.Equal(latest.LastReadMessageId, repeatedStale.LastReadMessageId);
        Assert.Equal(latest.LastReadAt, repeatedStale.LastReadAt);
        Assert.Equal(0, (await ChatAsync(chat => chat.GetConversationSummaryAsync(room, reader.Id)))!.UnreadCount);
        Assert.Equal(newer.Id, await app.WithDbAsync(db => db.ConversationMembers.AsNoTracking()
            .Where(m => m.ConversationId == room && m.UserId == reader.Id).Select(m => m.LastReadMessageId).SingleAsync()));
    }

    [Fact]
    public async Task ConcurrentReadRequestsFromSeparateSqlScopesCannotMoveTheCursorBackwards()
    {
        var reader = await app.CreateUserAsync();
        var sender = await app.CreateUserAsync();
        var room = await CreateGroupAsync(sender.Id, "Concurrent read regression", reader.Id);
        var ids = await SeedMessagesAsync(room, sender.Id, 6, DateTime.Now);
        var targets = new[] { ids[5], ids[0], ids[3], ids[1], ids[4], ids[5] };

        // Each request resolves a separate scoped DbContext and uses the service's SQL transaction and application lock.
        var receipts = await Task.WhenAll(targets.Select(target => ChatAsync(chat => chat.MarkAsReadAsync(room, reader.Id, target))));
        for (var index = 0; index < targets.Length; index++)
        {
            Assert.True(receipts[index].LastReadMessageId >= targets[index]);
            Assert.NotNull(receipts[index].LastReadAt);
        }
        await app.WithDbAsync(async db =>
        {
            var member = await db.ConversationMembers.AsNoTracking().SingleAsync(m => m.ConversationId == room && m.UserId == reader.Id);
            Assert.Equal(ids[^1], member.LastReadMessageId);
            Assert.NotNull(member.LastReadAt);
        });
        Assert.Equal(0, (await ChatAsync(chat => chat.GetConversationSummaryAsync(room, reader.Id)))!.UnreadCount);
    }

    [Fact]
    public async Task AfterIdDrainsMoreThanOneHundredMissedMessagesWithTiedTimesAndAFixedThroughId()
    {
        var reader = await app.CreateUserAsync();
        var sender = await app.CreateUserAsync();
        var room = await CreateGroupAsync(sender.Id, "Forward history regression", reader.Id);
        var timestamp = DateTime.Now;
        var original = await SeedMessagesAsync(room, sender.Id, 238, timestamp);
        using var client = await app.AuthenticatedClientAsync(reader);
        var cursor = original[0];
        var throughId = 0;
        var observed = new List<int>();
        var distinct = new HashSet<int>();
        var later = Array.Empty<int>();
        var pages = 0;

        while (true)
        {
            var bound = throughId == 0 ? string.Empty : $"&throughId={throughId}";
            var page = await GetMessagesAsync(client, room, $"afterId={cursor}&take=100&skip=10000{bound}");
            if (pages == 0)
            {
                throughId = page.LatestMessageId;
                Assert.Equal(original[^1], throughId);
                // Same timestamp, greater IDs: these belong to a subsequent catch-up cycle.
                later = await SeedMessagesAsync(room, sender.Id, 11, timestamp);
            }
            else
            {
                Assert.Equal(later[^1], page.LatestMessageId);
            }

            var expected = original.Where(id => id > cursor && id <= throughId).Take(100).ToArray();
            var actual = page.Items.Select(message => message.Id).ToArray();
            Assert.Equal(expected, actual);
            Assert.NotEmpty(actual);
            Assert.Equal(0, page.Skip);
            Assert.Equal(100, page.Take);
            Assert.Equal(actual[0], page.NextBeforeId);
            Assert.Equal(actual[^1], page.NextAfterId);
            Assert.Equal(original.Count(id => id > actual[^1] && id <= throughId) > 0, page.HasMore);
            Assert.All(page.Items, message =>
            {
                Assert.Equal(room, message.ConversationId);
                Assert.Equal(timestamp, message.DateSent);
                Assert.True(message.Id <= throughId);
                Assert.True(distinct.Add(message.Id), "Forward pagination returned a duplicate message.");
            });
            observed.AddRange(actual);
            cursor = page.NextAfterId!.Value;
            pages++;
            if (!page.HasMore) break;
            Assert.True(pages < 10, "Forward pagination failed to reach its fixed watermark.");
        }

        Assert.Equal(3, pages);
        Assert.Equal(original.Skip(1).ToArray(), observed.ToArray());
        Assert.Equal(237, distinct.Count);
        Assert.DoesNotContain(observed, id => later.Contains(id));
        var nextCycle = await GetMessagesAsync(client, room, $"afterId={throughId}&throughId={later[^1]}&take=100");
        Assert.Equal(later, nextCycle.Items.Select(message => message.Id).ToArray());
        Assert.False(nextCycle.HasMore);
        var drained = await GetMessagesAsync(client, room, $"afterId={throughId}&throughId={throughId}&take=100");
        Assert.Empty(drained.Items);
        Assert.False(drained.HasMore);
        Assert.Equal(throughId, drained.NextAfterId);
    }

    [Fact]
    public async Task BeforeIdHistoryRemainsStableWhenNewMessagesAreInsertedBetweenPages()
    {
        var reader = await app.CreateUserAsync();
        var sender = await app.CreateUserAsync();
        var room = await CreateGroupAsync(sender.Id, "Backward history regression", reader.Id);
        var timestamp = DateTime.Now;
        var original = await SeedMessagesAsync(room, sender.Id, 235, timestamp);
        using var client = await app.AuthenticatedClientAsync(reader);
        var page = await GetMessagesAsync(client, room, "take=60");
        Assert.Equal(original.TakeLast(60).ToArray(), page.Items.Select(message => message.Id).ToArray());
        var seen = new HashSet<int>();
        var collected = new List<int>();
        var inserted = new List<int>();
        var pages = 0;

        while (true)
        {
            Assert.NotEmpty(page.Items);
            var actual = page.Items.Select(message => message.Id).ToArray();
            Assert.Equal(actual.Order().ToArray(), actual);
            Assert.Equal(actual[0], page.NextBeforeId);
            Assert.Equal(actual[^1], page.NextAfterId);
            Assert.Equal(original.Length + inserted.Count, page.TotalCount);
            Assert.All(actual, id => Assert.True(seen.Add(id), "Backward pagination returned a duplicate message."));
            collected.AddRange(actual);
            pages++;
            if (!page.HasMore) break;
            Assert.True(pages < 10, "Backward pagination did not terminate.");
            var beforeId = page.NextBeforeId!.Value;
            inserted.AddRange(await SeedMessagesAsync(room, sender.Id, 9, timestamp));
            page = await GetMessagesAsync(client, room, $"beforeId={beforeId}&take=60&skip=10000");
            Assert.Equal(0, page.Skip);
            Assert.Equal(inserted[^1], page.LatestMessageId);
            Assert.All(page.Items, message => Assert.True(message.Id < beforeId));
        }

        Assert.Equal(4, pages);
        Assert.Equal(original, collected.Order().ToArray());
        Assert.DoesNotContain(collected, id => inserted.Contains(id));
        var drained = await GetMessagesAsync(client, room, $"beforeId={original[0]}&take=60");
        Assert.Empty(drained.Items);
        Assert.False(drained.HasMore);
        Assert.Equal(original[0], drained.NextBeforeId);
    }

    [Theory]
    [InlineData("outsider")]
    [InlineData("removed")]
    [InlineData("locked")]
    public async Task OutsiderRemovedAndLockedUsersCannotMutatePersistedChatState(string state)
    {
        var owner = await app.CreateUserAsync();
        var actor = await app.CreateUserAsync();
        var peer = await app.CreateUserAsync();
        var invitee = await app.CreateUserAsync();
        var memberIds = state == "outsider" ? new[] { peer.Id } : new[] { peer.Id, actor.Id };
        var room = await CreateGroupAsync(owner.Id, "Forbidden mutation regression", memberIds);
        var message = await ChatAsync(chat => chat.SaveMessageAsync(room, state == "outsider" ? owner.Id : actor.Id,
            "Original message must survive", MessageType.Text));
        // Acquire a valid JWT before removal/lockout so HTTP checks exercise revocation and current membership.
        using var client = await app.AuthenticatedClientAsync(actor);
        if (state == "removed")
            Assert.True(await ChatAsync(chat => chat.RemoveMemberAsync(room, owner.Id, actor.Id)));
        if (state == "locked")
            await app.WithUserManagerAsync(async manager =>
            {
                var account = await manager.FindByIdAsync(actor.Id.ToString());
                Assert.NotNull(account);
                Assert.True((await manager.SetLockoutEndDateAsync(account, DateTimeOffset.Now.AddHours(1))).Succeeded);
            });
        Assert.False(await ChatAsync(chat => chat.IsActiveMemberAsync(room, actor.Id)));
        var before = await RoomStateAsync(room);

        var operations = new (string Name, Func<IChatService, Task> Call)[]
        {
            ("send", chat => chat.SaveMessageAsync(room, actor.Id, "Forbidden send", MessageType.Text)),
            ("read", chat => chat.MarkAsReadAsync(room, actor.Id, message.Id)),
            ("mute", chat => chat.SetMuteAsync(room, actor.Id, true)),
            ("rename", chat => chat.RenameGroupAsync(room, actor.Id, "Forbidden rename")),
            ("add member", chat => chat.AddMembersAsync(room, actor.Id, new[] { invitee.Id })),
            ("remove member", chat => chat.RemoveMemberAsync(room, actor.Id, peer.Id)),
            ("transfer owner", chat => chat.TransferOwnershipAsync(room, actor.Id, peer.Id)),
            ("leave", chat => chat.LeaveConversationAsync(actor.Id, room)),
            ("edit", chat => chat.EditMessageAsync(message.Id, actor.Id, "Forbidden edit")),
            ("delete", chat => chat.DeleteMessageAsync(message.Id, actor.Id))
        };
        foreach (var operation in operations)
        {
            var error = await Assert.ThrowsAsync<ChatOperationException>(() => ChatAsync(async chat =>
            {
                await operation.Call(chat);
                return true;
            }));
            Assert.Equal(403, error.StatusCode);
            Assert.True(before == await RoomStateAsync(room), $"The forbidden {operation.Name} operation changed persisted room state.");
        }

        var requests = new Func<Task<HttpResponseMessage>>[]
        {
            () => client.GetAsync($"/api/conversations/{room}/messages"),
            () => client.PostAsJsonAsync($"/api/conversations/{room}/read", new { LastReadMessageId = message.Id }),
            () => client.PostAsJsonAsync($"/api/conversations/{room}/mute", new { IsMuted = true }),
            () => client.PutAsJsonAsync($"/api/conversations/{room}", new { Title = "Forbidden HTTP rename" }),
            () => client.PostAsJsonAsync($"/api/conversations/{room}/members", new { MemberIds = new[] { invitee.Id } }),
            () => client.DeleteAsync($"/api/conversations/{room}/members/{peer.Id}"),
            () => client.PutAsJsonAsync($"/api/conversations/{room}/owner", new { UserId = peer.Id }),
            () => client.PostAsync($"/api/conversations/{room}/leave", null),
            () => client.PutAsJsonAsync($"/api/messages/{message.Id}", new { Content = "Forbidden HTTP edit" }),
            () => client.DeleteAsync($"/api/messages/{message.Id}")
        };
        foreach (var request in requests)
        {
            using var response = await request();
            await ContractAssertions.ProblemAsync(response, state == "locked" ? HttpStatusCode.Unauthorized : HttpStatusCode.Forbidden);
        }
        Assert.Equal(before, await RoomStateAsync(room));
    }

    [Fact]
    public async Task ActiveMembersCannotManageTheGroupOrChangeOthersMessagesAndAuthorDeletionKeepsATombstone()
    {
        var owner = await app.CreateUserAsync();
        var member = await app.CreateUserAsync();
        var invitee = await app.CreateUserAsync();
        var room = await CreateGroupAsync(owner.Id, "Author and group permissions", member.Id);
        var ownersMessage = await ChatAsync(chat => chat.SaveMessageAsync(room, owner.Id, "Owner message", MessageType.Text));
        var ownMessage = await ChatAsync(chat => chat.SaveMessageAsync(room, member.Id, "Member original", MessageType.Text));
        var before = await RoomStateAsync(room);
        var denied = new Func<IChatService, Task>[]
        {
            chat => chat.RenameGroupAsync(room, member.Id, "Member rename"),
            chat => chat.AddMembersAsync(room, member.Id, new[] { invitee.Id }),
            chat => chat.RemoveMemberAsync(room, member.Id, owner.Id),
            chat => chat.TransferOwnershipAsync(room, member.Id, member.Id),
            chat => chat.EditMessageAsync(ownersMessage.Id, member.Id, "Cross-author edit"),
            chat => chat.DeleteMessageAsync(ownersMessage.Id, member.Id),
            chat => chat.EditMessageAsync(ownMessage.Id, owner.Id, "Owner is not the author"),
            chat => chat.DeleteMessageAsync(ownMessage.Id, owner.Id)
        };
        foreach (var operation in denied)
        {
            var error = await Assert.ThrowsAsync<ChatOperationException>(() => ChatAsync(async chat =>
            {
                await operation(chat);
                return true;
            }));
            Assert.Equal(403, error.StatusCode);
        }
        Assert.Equal(before, await RoomStateAsync(room));

        using var client = await app.AuthenticatedClientAsync(member);
        using var editedResponse = await client.PutAsJsonAsync($"/api/messages/{ownMessage.Id}", new { Content = "  Member edited  " });
        var edited = await ReadJsonAsync<ChatMessageApiDto>(editedResponse);
        Assert.Equal("Member edited", edited.Content);
        Assert.NotNull(edited.DateEdited);
        using var unchangedResponse = await client.PutAsJsonAsync($"/api/messages/{ownMessage.Id}", new { Content = "Member edited" });
        Assert.Equal(edited.DateEdited, (await ReadJsonAsync<ChatMessageApiDto>(unchangedResponse)).DateEdited);
        await app.WithDbAsync(async db =>
        {
            var persisted = await db.Messages.AsNoTracking().SingleAsync(m => m.Id == ownMessage.Id);
            Assert.Equal(edited.Content, persisted.Content);
            Assert.Equal(edited.DateEdited, persisted.DateEdited);
            Assert.False(persisted.IsDeleted);
        });

        using var deletedResponse = await client.DeleteAsync($"/api/messages/{ownMessage.Id}");
        var deleted = await ReadJsonAsync<ChatMessageApiDto>(deletedResponse);
        Assert.Equal(ownMessage.Id, deleted.Id);
        Assert.True(deleted.IsDeleted);
        Assert.Empty(deleted.Content);
        Assert.Null(deleted.FileUrl);
        using var repeatedDelete = await client.DeleteAsync($"/api/messages/{ownMessage.Id}");
        Assert.True((await ReadJsonAsync<ChatMessageApiDto>(repeatedDelete)).IsDeleted);
        using var rejectedEdit = await client.PutAsJsonAsync($"/api/messages/{ownMessage.Id}", new { Content = "Restore deleted content" });
        await ContractAssertions.ProblemAsync(rejectedEdit, HttpStatusCode.Conflict);
        var history = await GetMessagesAsync(client, room, $"afterId={ownersMessage.Id}&throughId={ownMessage.Id}");
        var tombstone = Assert.Single(history.Items);
        Assert.Equal(ownMessage.Id, tombstone.Id);
        Assert.True(tombstone.IsDeleted);
        Assert.Empty(tombstone.Content);
        Assert.Empty((await GetMessagesAsync(client, room, "q=Member%20edited")).Items);
        await app.WithDbAsync(async db =>
        {
            var persisted = await db.Messages.AsNoTracking().SingleAsync(m => m.Id == ownMessage.Id);
            Assert.True(persisted.IsDeleted);
            Assert.Empty(persisted.Content);
            Assert.Null(persisted.FileUrl);
            Assert.Equal("Owner message", await db.Messages.Where(m => m.Id == ownersMessage.Id).Select(m => m.Content).SingleAsync());
        });
    }

    [Fact]
    public async Task LeavingOwnerPromotesTheEarliestActiveMembershipWithIdTieBreakAndCanTransferOwnership()
    {
        var owner = await app.CreateUserAsync();
        var inactive = await app.CreateUserAsync();
        var candidateA = await app.CreateUserAsync();
        var candidateB = await app.CreateUserAsync();
        var laterJoiner = await app.CreateUserAsync();
        var room = await CreateGroupAsync(owner.Id, "Owner succession regression", laterJoiner.Id, inactive.Id, candidateA.Id, candidateB.Id);
        var candidates = await app.WithDbAsync(async db =>
        {
            var members = await db.ConversationMembers.Where(m => m.ConversationId == room).ToListAsync();
            var now = DateTime.Now;
            foreach (var membership in members)
                membership.JoinedDate = membership.UserId == owner.Id ? now.AddDays(-5)
                    : membership.UserId == inactive.Id ? now.AddDays(-4)
                    : membership.UserId == laterJoiner.Id ? now.AddDays(-2) : now.AddDays(-3);
            await db.SaveChangesAsync();
            return members.Where(m => m.UserId == candidateA.Id || m.UserId == candidateB.Id).OrderBy(m => m.Id).Select(m => m.UserId).ToArray();
        });
        await app.WithUserManagerAsync(async manager =>
        {
            var account = await manager.FindByIdAsync(inactive.Id.ToString());
            Assert.NotNull(account);
            Assert.True((await manager.SetLockoutEndDateAsync(account, DateTimeOffset.Now.AddHours(1))).Succeeded);
        });

        Assert.True(await ChatAsync(chat => chat.LeaveConversationAsync(owner.Id, room)));
        await app.WithDbAsync(async db =>
        {
            var members = await db.ConversationMembers.AsNoTracking().Where(m => m.ConversationId == room).ToListAsync();
            Assert.Equal(4, members.Count);
            Assert.DoesNotContain(members, m => m.UserId == owner.Id);
            Assert.Equal(candidates[0], Assert.Single(members, m => m.Role == "Owner").UserId);
            Assert.All(members.Where(m => m.UserId != candidates[0]), m => Assert.Equal("Member", m.Role));
        });
        var renamed = await ChatAsync(chat => chat.RenameGroupAsync(room, candidates[0], "Successor can manage the group"));
        Assert.Equal("Owner", renamed.MyRole);
        var rejected = await Assert.ThrowsAsync<ChatOperationException>(() => ChatAsync(chat => chat.RenameGroupAsync(room, candidates[1], "Not the owner")));
        Assert.Equal(403, rejected.StatusCode);
        var beforeInvalidTransfer = await RoomStateAsync(room);
        var invalidTransfer = await Assert.ThrowsAsync<ChatOperationException>(() => ChatAsync(chat => chat.TransferOwnershipAsync(room, candidates[0], inactive.Id)));
        Assert.Equal(400, invalidTransfer.StatusCode);
        Assert.Equal(beforeInvalidTransfer, await RoomStateAsync(room));

        var transferred = await ChatAsync(chat => chat.TransferOwnershipAsync(room, candidates[0], candidates[1]));
        Assert.Equal("Member", transferred.MyRole);
        Assert.Equal(candidates[1], Assert.Single(transferred.Members, m => m.Role == "Owner").UserId);
        await app.WithDbAsync(async db =>
        {
            var members = await db.ConversationMembers.AsNoTracking().Where(m => m.ConversationId == room).ToListAsync();
            Assert.Equal(candidates[1], Assert.Single(members, m => m.Role == "Owner").UserId);
            Assert.Equal("Member", Assert.Single(members, m => m.UserId == candidates[0]).Role);
        });
        var formerOwnerDenied = await Assert.ThrowsAsync<ChatOperationException>(() => ChatAsync(chat => chat.RenameGroupAsync(room, candidates[0], "Former owner rename")));
        Assert.Equal(403, formerOwnerDenied.StatusCode);
        Assert.Equal("Owner", (await ChatAsync(chat => chat.RenameGroupAsync(room, candidates[1], "Transferred owner can manage"))).MyRole);
    }

    [Fact]
    public async Task MutePersistsPerMemberAndGlobalUnreadIncludesRoomsOutsidePagedAndFilteredResults()
    {
        var reader = await app.CreateUserAsync();
        var sender = await app.CreateUserAsync();
        var firstRoom = await CreateGroupAsync(sender.Id, "badge-first", reader.Id);
        var mutedRoom = await CreateGroupAsync(sender.Id, "badge-muted", reader.Id);
        var newestRoom = await CreateGroupAsync(sender.Id, "badge-newest", reader.Id);
        var timestamp = DateTime.Now;
        await SeedMessagesAsync(firstRoom, sender.Id, 2, timestamp);
        var muteRoomMessages = await SeedMessagesAsync(mutedRoom, sender.Id, 3, timestamp);
        await SeedMessagesAsync(newestRoom, sender.Id, 4, timestamp);
        await app.WithDbAsync(async db =>
        {
            // Own messages, deleted messages, and system messages must not inflate the unread badge.
            db.Messages.AddRange(
                new Message { ConversationId = firstRoom, SenderId = reader.Id, Content = "Own message", Type = MessageType.Text, DateSent = timestamp },
                new Message { ConversationId = firstRoom, SenderId = sender.Id, Content = string.Empty, Type = MessageType.Text, IsDeleted = true, DateSent = timestamp },
                new Message { ConversationId = firstRoom, Content = "System event", Type = MessageType.System, DateSent = timestamp });
            var rooms = await db.Conversations.Where(c => c.Id == firstRoom || c.Id == mutedRoom || c.Id == newestRoom).ToListAsync();
            foreach (var room in rooms)
                room.UpdatedAt = room.Id == newestRoom ? timestamp : room.Id == mutedRoom ? timestamp.AddMinutes(-1) : timestamp.AddMinutes(-2);
            await db.SaveChangesAsync();
        });
        using var client = await app.AuthenticatedClientAsync(reader);
        using var firstResponse = await client.GetAsync("/api/conversations/paged?skip=0&take=1");
        var page = await ReadJsonAsync<ChatConversationsPageApiDto>(firstResponse);
        Assert.Equal(3, page.TotalCount);
        Assert.Equal(9, page.TotalUnreadCount);
        Assert.True(page.HasMore);
        var visible = Assert.Single(page.Items);
        Assert.Equal(newestRoom, visible.Id);
        Assert.Equal(4, visible.UnreadCount);
        Assert.Equal(9, visible.TotalUnreadCount);
        using var searchedResponse = await client.GetAsync("/api/conversations/paged?q=badge-first&take=1");
        var searched = await ReadJsonAsync<ChatConversationsPageApiDto>(searchedResponse);
        Assert.Equal(1, searched.TotalCount);
        Assert.False(searched.HasMore);
        Assert.Equal(9, searched.TotalUnreadCount);
        Assert.Equal(2, Assert.Single(searched.Items).UnreadCount);
        using var emptyResponse = await client.GetAsync("/api/conversations/paged?skip=10000&take=1");
        var empty = await ReadJsonAsync<ChatConversationsPageApiDto>(emptyResponse);
        Assert.Empty(empty.Items);
        Assert.Equal(3, empty.TotalCount);
        Assert.False(empty.HasMore);
        Assert.Equal(9, empty.TotalUnreadCount);

        Assert.True(await ChatAsync(chat => chat.CanDeliverPushAsync(mutedRoom, muteRoomMessages[0], reader.Id)));
        using var muteResponse = await client.PostAsJsonAsync($"/api/conversations/{mutedRoom}/mute", new { IsMuted = true });
        var muted = await ReadJsonAsync<ConversationSummaryApiDto>(muteResponse);
        Assert.True(muted.IsMuted);
        Assert.Equal(3, muted.UnreadCount);
        Assert.Equal(9, muted.TotalUnreadCount);
        await app.WithDbAsync(async db =>
        {
            var members = await db.ConversationMembers.AsNoTracking().Where(m => m.ConversationId == mutedRoom).ToListAsync();
            Assert.True(Assert.Single(members, m => m.UserId == reader.Id).IsMuted);
            Assert.False(Assert.Single(members, m => m.UserId == sender.Id).IsMuted);
        });
        Assert.True((await ChatAsync(chat => chat.GetConversationSummaryAsync(mutedRoom, reader.Id)))!.IsMuted);
        Assert.False(await ChatAsync(chat => chat.CanDeliverPushAsync(mutedRoom, muteRoomMessages[0], reader.Id)));
        using var unmuteResponse = await client.PostAsJsonAsync($"/api/conversations/{mutedRoom}/mute", new { IsMuted = false });
        Assert.False((await ReadJsonAsync<ConversationSummaryApiDto>(unmuteResponse)).IsMuted);
        Assert.False(await app.WithDbAsync(db => db.ConversationMembers.AsNoTracking()
            .Where(m => m.ConversationId == mutedRoom && m.UserId == reader.Id).Select(m => m.IsMuted).SingleAsync()));
        Assert.True(await ChatAsync(chat => chat.CanDeliverPushAsync(mutedRoom, muteRoomMessages[0], reader.Id)));
        await ChatAsync(chat => chat.MarkAsReadAsync(mutedRoom, reader.Id, muteRoomMessages[^1]));
        Assert.False(await ChatAsync(chat => chat.CanDeliverPushAsync(mutedRoom, muteRoomMessages[0], reader.Id)));
        using var afterResponse = await client.GetAsync("/api/conversations/paged?take=1");
        var after = await ReadJsonAsync<ChatConversationsPageApiDto>(afterResponse);
        Assert.Equal(6, after.TotalUnreadCount);
        Assert.Equal(6, Assert.Single(after.Items).TotalUnreadCount);
        Assert.Equal(0, (await ChatAsync(chat => chat.GetConversationSummaryAsync(mutedRoom, reader.Id)))!.UnreadCount);
    }

    private async Task<int> CreateGroupAsync(int ownerId, string title, params int[] memberIds) =>
        (await ChatAsync(chat => chat.CreateConversationAsync(new[] { ownerId }.Concat(memberIds).Distinct().ToList(), title, ownerId))).Id;

    private Task<int[]> SeedMessagesAsync(int room, int senderId, int count, DateTime timestamp) => app.WithDbAsync(async db =>
    {
        var messages = Enumerable.Range(0, count).Select(index => new Message
        {
            ConversationId = room, SenderId = senderId, Content = $"History message {index}", Type = MessageType.Text, DateSent = timestamp
        }).ToArray();
        db.Messages.AddRange(messages);
        await db.SaveChangesAsync();
        return messages.Select(message => message.Id).Order().ToArray();
    });

    private async Task<T> ChatAsync<T>(Func<IChatService, Task<T>> action)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var connection = new SqlConnectionStringBuilder(db.Database.GetConnectionString());
        OwnedLocalDb.ValidateOwnedName(connection.InitialCatalog, app.DatabaseName);
        Assert.Equal(OwnedLocalDb.Server, connection.DataSource, ignoreCase: true);
        Assert.Equal("Microsoft.EntityFrameworkCore.SqlServer", db.Database.ProviderName);
        return await action(scope.ServiceProvider.GetRequiredService<IChatService>());
    }

    private Task<string> RoomStateAsync(int room) => app.WithDbAsync(async db =>
    {
        var conversation = await db.Conversations.AsNoTracking().Include(c => c.Members).Include(c => c.Messages).SingleAsync(c => c.Id == room);
        return JsonSerializer.Serialize(new
        {
            conversation.Id, conversation.Title, conversation.IsGroup, conversation.DateCreated, conversation.UpdatedAt,
            Members = conversation.Members.OrderBy(member => member.Id).Select(member => new
            {
                member.Id, member.UserId, member.JoinedDate, member.LastReadMessageId, member.LastReadAt, member.IsMuted, member.Role
            }).ToArray(),
            Messages = conversation.Messages.OrderBy(message => message.Id).Select(message => new
            {
                message.Id, message.SenderId, message.Content, message.Type, message.FileUrl, message.DateSent, message.IsDeleted, message.DateEdited
            }).ToArray()
        });
    });

    private static async Task<ChatMessagesPageApiDto> GetMessagesAsync(HttpClient client, int room, string query)
    {
        using var response = await client.GetAsync($"/api/conversations/{room}/messages?{query}");
        return await ReadJsonAsync<ChatMessagesPageApiDto>(response);
    }

    private static async Task<T> ReadJsonAsync<T>(HttpResponseMessage response) where T : class
    {
        var json = await ContractAssertions.JsonAsync(response);
        ContractAssertions.NoPrivateIdentityFields(json);
        var value = json.Deserialize<T>(new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.NotNull(value);
        return value;
    }
}
