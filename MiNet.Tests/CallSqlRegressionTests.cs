using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Models;
using MiNet.Data.Services;
using MiNet.Tests.Infrastructure;

namespace MiNet.Tests;

[Collection(SqlIntegrationCollection.Name)]
[Trait("Category", "SqlIntegration")]
public sealed class CallSqlRegressionTests(SqlAppFixture app)
{
    [Fact]
    public async Task PersistsLifecycleWithExactlyOneCallLogAndImmutableTerminalState()
    {
        var (caller, callee, conversation) = await PairAsync();
        var call = await CallsAsync(c => c.StartAsync(conversation, caller.Id, CallKind.Video, Socket(caller)));
        Assert.Equal(CallSessionStatus.Ringing, call.Status);
        Assert.Equal(2, call.Participants.Count);
        await CallsAsync(c => c.AcceptAsync(call.Id, callee.Id, Socket(callee)));
        var partial = await CallsAsync(c => c.MarkConnectedAsync(call.Id, caller.Id, Socket(caller)));
        Assert.Equal(CallSessionStatus.Accepted, partial.Status);
        var connected = await CallsAsync(c => c.MarkConnectedAsync(call.Id, callee.Id, Socket(callee)));
        Assert.Equal(CallSessionStatus.Connected, connected.Status);
        Assert.NotNull(connected.ConnectedAt);
        await CallsAsync(c => c.EndAsync(call.Id, caller.Id));
        Assert.Equal(409, (await Assert.ThrowsAsync<CallOperationException>(() => CallsAsync(c => c.EndAsync(call.Id, callee.Id)))).StatusCode);
        await AssertOneTerminalLogAsync(call.Id, CallSessionStatus.Ended);
        var callLogId = await app.WithDbAsync(db => db.Messages.Where(m => m.CallSessionId == call.Id).Select(m => m.Id).SingleAsync());
        Assert.Equal(403, (await Assert.ThrowsAsync<ChatOperationException>(() => ChatAsync(c => c.DeleteMessageAsync(callLogId, caller.Id)))).StatusCode);
        await AssertOneTerminalLogAsync(call.Id, CallSessionStatus.Ended);
        var history = await CallsAsync(c => c.GetHistoryAsync(conversation, callee.Id, -10, 500));
        Assert.Equal(0, history.Skip);
        Assert.Equal(50, history.Take);
        Assert.Contains(history.Items, item => item.Id == call.Id);
        using var client = await app.AuthenticatedClientAsync(callee);
        using var response = await client.GetAsync($"/api/calls/{call.Id}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.False(json.RootElement.TryGetProperty("conversation", out _));
        Assert.False(json.RootElement.TryGetProperty("initiatedByUser", out _));
        Assert.Equal(2, json.RootElement.GetProperty("participants").GetArrayLength());
    }

    [Fact]
    public async Task OutsiderWrongRoleAndStaleMembershipCannotOperateOrSignal()
    {
        var (caller, callee, conversation) = await PairAsync();
        var outsider = await app.CreateUserAsync();
        var call = await CallsAsync(c => c.StartAsync(conversation, caller.Id, CallKind.Audio, Socket(caller)));
        Assert.Equal(403, (await Assert.ThrowsAsync<CallOperationException>(() => CallsAsync(c => c.AcceptAsync(call.Id, caller.Id, Socket(caller))))).StatusCode);
        Assert.Equal(404, (await Assert.ThrowsAsync<CallOperationException>(() => CallsAsync(c => c.AcceptAsync(call.Id, outsider.Id, Socket(outsider))))).StatusCode);
        await CallsAsync(c => c.AcceptAsync(call.Id, callee.Id, Socket(callee)));
        await app.WithDbAsync(db => db.ConversationMembers.Where(m => m.ConversationId == conversation && m.UserId == callee.Id).ExecuteDeleteAsync());
        Assert.Equal(403, (await Assert.ThrowsAsync<CallOperationException>(() => CallsAsync(c => c.MarkConnectedAsync(call.Id, callee.Id, Socket(callee))))).StatusCode);
        Assert.Equal(403, (await Assert.ThrowsAsync<CallOperationException>(() => CallsAsync(c => c.RelaySignalAsync(call.Id, callee.Id, "ice", "{}", Socket(callee))))).StatusCode);
        Assert.Equal(403, (await Assert.ThrowsAsync<CallOperationException>(() => CallsAsync(c => c.GetHistoryAsync(conversation, callee.Id, 0, 20)))).StatusCode);
        Assert.Equal(403, (await Assert.ThrowsAsync<CallOperationException>(() => CallsAsync(c => c.GetAsync(call.Id, callee.Id)))).StatusCode);
        await CallsAsync(c => c.SweepExpiredAsync());
        await AssertOneTerminalLogAsync(call.Id, CallSessionStatus.Failed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InactiveCounterpartDoesNotPermanentlyReserveActiveUsersSlot(bool softDelete)
    {
        var (caller, callee, conversation) = await PairAsync();
        var call = await CallsAsync(c => c.StartAsync(conversation, caller.Id, CallKind.Audio, Socket(caller)));
        await app.WithDbAsync(async db =>
        {
            if (softDelete) await db.Users.Where(u => u.Id == callee.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsDeleted, true));
            else await db.Users.Where(u => u.Id == callee.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.LockoutEnd, DateTimeOffset.Now.AddMinutes(5)));
        });
        await CallsAsync(c => c.SweepExpiredAsync());
        await AssertOneTerminalLogAsync(call.Id, CallSessionStatus.Failed);
        await app.WithDbAsync(db => db.Users.Where(u => u.Id == callee.Id).ExecuteUpdateAsync(s => s
            .SetProperty(u => u.IsDeleted, false).SetProperty(u => u.LockoutEnd, (DateTimeOffset?)null)));
        var next = await CallsAsync(c => c.StartAsync(conversation, caller.Id, CallKind.Audio, Socket(caller)));
        Assert.NotEqual(call.Id, next.Id);
        await CallsAsync(c => c.CancelAsync(next.Id, caller.Id));
    }

    [Theory]
    [InlineData(false, CallSessionStatus.Missed)]
    [InlineData(true, CallSessionStatus.Failed)]
    public async Task RingAndAcceptedSetupDeadlinesProduceOneLog(bool accept, CallSessionStatus terminal)
    {
        var (caller, callee, conversation) = await PairAsync();
        var call = await CallsAsync(c => c.StartAsync(conversation, caller.Id, CallKind.Audio, Socket(caller)));
        if (accept) await CallsAsync(c => c.AcceptAsync(call.Id, callee.Id, Socket(callee)));
        await app.WithDbAsync(db => db.CallSessions.Where(c => c.Id == call.Id).ExecuteUpdateAsync(s => s.SetProperty(c => c.ExpiresAt, DateTime.Now.AddSeconds(-1))));
        await Task.WhenAll(CallsAsync(c => c.SweepExpiredAsync()), CallsAsync(c => c.SweepExpiredAsync()));
        await AssertOneTerminalLogAsync(call.Id, terminal);
    }

    [Fact]
    public async Task ConcurrentTerminalRequestsAndWorkerProduceOnePersistedLog()
    {
        var (caller, callee, conversation) = await PairAsync();
        var call = await CallsAsync(c => c.StartAsync(conversation, caller.Id, CallKind.Audio, Socket(caller)));
        await CallsAsync(c => c.AcceptAsync(call.Id, callee.Id, Socket(callee)));
        var results = await Task.WhenAll(AttemptAsync(() => CallsAsync(c => c.EndAsync(call.Id, caller.Id))),
            AttemptAsync(() => CallsAsync(c => c.EndAsync(call.Id, callee.Id))));
        Assert.Single(results, code => code == 200);
        Assert.Single(results, code => code == 409);
        await AssertOneTerminalLogAsync(call.Id, CallSessionStatus.Ended);
    }

    [Fact]
    public async Task DifferentConversationsCannotStartConcurrentCallsForTheSameUser()
    {
        var (caller, callee, conversation) = await PairAsync();
        var third = await app.CreateUserAsync();
        var other = await ChatAsync(c => c.GetOrCreatePrivateConversationAsync(caller.Id, third.Id));
        var results = await Task.WhenAll(AttemptAsync(() => CallsAsync(c => c.StartAsync(conversation, caller.Id, CallKind.Audio, Socket(caller)))),
            AttemptAsync(() => CallsAsync(c => c.StartAsync(other.Conversation.Id, caller.Id, CallKind.Video, Socket(caller)))));
        Assert.Single(results, code => code == 200);
        Assert.Single(results, code => code == 409);
        var activeId = await app.WithDbAsync(db => db.CallParticipants.Where(p => p.UserId == caller.Id && p.CallSession.Status == CallSessionStatus.Ringing)
            .Select(p => p.CallSessionId).SingleAsync());
        await CallsAsync(c => c.CancelAsync(activeId, caller.Id));
    }

    [Fact]
    public async Task AuthenticatedIceAndHistoryEndpointsRespectJwtAndOwnership()
    {
        var (caller, callee, conversation) = await PairAsync();
        var outsider = await app.CreateUserAsync();
        using var anon = app.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/calls/ice-servers")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsync("/callHub/negotiate?negotiateVersion=1&access_token=invalid", null)).StatusCode);
        using var owner = await app.AuthenticatedClientAsync(caller);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync("/api/calls/ice-servers")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync($"/api/calls/history?conversationId={conversation}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.PostAsync("/callHub/negotiate?negotiateVersion=1", null)).StatusCode);
        using var other = await app.AuthenticatedClientAsync(outsider);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync($"/api/calls/history?conversationId={conversation}")).StatusCode);
    }

    private static string Socket(TestAccount account) => "call-sql-" + account.Id;

    private async Task<(TestAccount Caller, TestAccount Callee, int Conversation)> PairAsync()
    {
        var caller = await app.CreateUserAsync();
        var callee = await app.CreateUserAsync();
        var result = await ChatAsync(c => c.GetOrCreatePrivateConversationAsync(caller.Id, callee.Id));
        var tracker = app.Services.GetRequiredService<ICallSessionTracker>();
        tracker.Connected(caller.Id, Socket(caller));
        tracker.Connected(callee.Id, Socket(callee));
        return (caller, callee, result.Conversation.Id);
    }

    private Task AssertOneTerminalLogAsync(int callId, CallSessionStatus status) => app.WithDbAsync(async db =>
    {
        var call = await db.CallSessions.Include(c => c.Participants).SingleAsync(c => c.Id == callId);
        Assert.Equal(status, call.Status);
        Assert.NotNull(call.EndedAt);
        Assert.All(call.Participants, p => Assert.NotNull(p.LeftAt));
        Assert.Equal(1, await db.Messages.CountAsync(m => m.CallSessionId == callId && m.Type == MessageType.CallLog));
    });

    private async Task<T> CallsAsync<T>(Func<ICallService, Task<T>> action)
    {
        using var scope = app.Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<ICallService>());
    }
    private async Task CallsAsync(Func<ICallService, Task> action)
    {
        using var scope = app.Services.CreateScope();
        await action(scope.ServiceProvider.GetRequiredService<ICallService>());
    }
    private async Task<T> ChatAsync<T>(Func<IChatService, Task<T>> action)
    {
        using var scope = app.Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<IChatService>());
    }
    private static async Task<int> AttemptAsync(Func<Task> action)
    {
        try { await action(); return 200; }
        catch (CallOperationException ex) { return ex.StatusCode; }
    }
}
