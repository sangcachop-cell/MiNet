using System.Net;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiNet.Data;
using MiNet.Data.Helpers.Options;
using MiNet.Data.Hubs;
using MiNet.Data.Models;
using MiNet.Data.Services;
using MiNet.Tests.Infrastructure;

namespace MiNet.Tests;

[Collection(SqlIntegrationCollection.Name)]
[Trait("Category", "SqlIntegration")]
public sealed class CallBackendSecurityRegressionTests(SqlAppFixture app)
{
    [Fact]
    public async Task HeartbeatRequiresLiveStateCurrentAccountsMembershipAndTheBoundSocket()
    {
        var (caller, callee, conversation, tracker) = await PairAsync();
        var call = await CallsAsync(c => c.StartAsync(conversation, caller.Id, CallKind.Video, Socket(caller)));
        await DeniedAsync(409, () => CallsAsync(c => c.HeartbeatAsync(call.Id, caller.Id, Socket(caller))));
        await CallsAsync(c => c.AcceptAsync(call.Id, callee.Id, Socket(callee)));
        tracker.Connected(caller.Id, "idle-" + call.Id);
        await DeniedAsync(403, () => CallsAsync(c => c.HeartbeatAsync(call.Id, caller.Id, "idle-" + call.Id)));
        await CallsAsync(c => c.HeartbeatAsync(call.Id, caller.Id, Socket(caller)));
        Assert.True(tracker.TryGetCallMediaHeartbeat(call.Id, caller.Id, DateTime.Now, out var before));
        await app.WithDbAsync(db => db.Users.Where(u => u.Id == caller.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsDeleted, true)));
        await DeniedAsync(403, () => CallsAsync(c => c.HeartbeatAsync(call.Id, caller.Id, Socket(caller))));
        Assert.True(tracker.TryGetCallMediaHeartbeat(call.Id, caller.Id, DateTime.Now, out var after));
        Assert.Equal(before, after);
        await app.WithDbAsync(db => db.Users.Where(u => u.Id == caller.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsDeleted, false)));
        await app.WithDbAsync(db => db.ConversationMembers.Where(m => m.ConversationId == conversation && m.UserId == callee.Id).ExecuteDeleteAsync());
        await DeniedAsync(403, () => CallsAsync(c => c.HeartbeatAsync(call.Id, caller.Id, Socket(caller))));
        await CallsAsync(c => c.SweepExpiredAsync());
        await AssertTerminalAsync(call.Id, "participant_unavailable");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task MediaAndLifecycleOperationsRejectNullOrBlankConnectionId(string? badConnection)
    {
        var (caller, callee, conversation, tracker) = await PairAsync();
        await DeniedAsync(403, () => CallsAsync(c => c.StartAsync(conversation, caller.Id, CallKind.Audio, badConnection!)));
        var call = await CallsAsync(c => c.StartAsync(conversation, caller.Id, CallKind.Audio, Socket(caller)));
        await DeniedAsync(403, () => CallsAsync(c => c.AcceptAsync(call.Id, callee.Id, badConnection!)));
        await CallsAsync(c => c.AcceptAsync(call.Id, callee.Id, Socket(callee)));
        await DeniedAsync(403, () => CallsAsync(c => c.MarkConnectedAsync(call.Id, caller.Id, badConnection!)));
        await DeniedAsync(403, () => CallsAsync(c => c.RelaySignalAsync(call.Id, caller.Id, "offer", "{}", badConnection!)));
        await DeniedAsync(403, () => CallsAsync(c => c.HeartbeatAsync(call.Id, caller.Id, badConnection!)));
        await DeniedAsync(403, () => CallsAsync(c => c.ResumeAsync(call.Id, caller.Id, badConnection!)));
        tracker.Connected(caller.Id, "other-" + call.Id);
        await DeniedAsync(403, () => CallsAsync(c => c.MarkConnectedAsync(call.Id, caller.Id, Socket(callee))));
        await DeniedAsync(403, () => CallsAsync(c => c.MarkConnectedAsync(call.Id, caller.Id, "other-" + call.Id)));
        await CallsAsync(c => c.EndAsync(call.Id, caller.Id));
    }

    [Fact]
    public async Task FailedSocketBindingDoesNotPersistAnAcceptedCallOrNewInvite()
    {
        var (caller, callee, conversation, _) = await PairAsync();
        await DeniedAsync(403, () => CallsAsync(c => c.StartAsync(conversation, caller.Id, CallKind.Audio, "missing")));
        Assert.Equal(0, await app.WithDbAsync(db => db.CallSessions.CountAsync(c => c.ConversationId == conversation)));
        var call = await CallsAsync(c => c.StartAsync(conversation, caller.Id, CallKind.Audio, Socket(caller)));
        await DeniedAsync(403, () => CallsAsync(c => c.AcceptAsync(call.Id, callee.Id, "missing")));
        Assert.Equal(CallSessionStatus.Ringing, await app.WithDbAsync(db => db.CallSessions.Where(c => c.Id == call.Id).Select(c => c.Status).SingleAsync()));
        await CallsAsync(c => c.AcceptAsync(call.Id, callee.Id, Socket(callee)));
        await CallsAsync(c => c.EndAsync(call.Id, caller.Id));
        await DeniedAsync(409, () => CallsAsync(c => c.HeartbeatAsync(call.Id, caller.Id, Socket(caller))));
        await DeniedAsync(409, () => CallsAsync(c => c.ResumeAsync(call.Id, caller.Id, Socket(caller))));
        await AssertTerminalAsync(call.Id, "ended");
    }

    [Fact]
    public async Task SignalTargetsOnlyTheParticipantsBoundMediaSocketAndEnforcesRoleAndUtf8Limit()
    {
        var (caller, callee, conversation, tracker) = await PairAsync();
        var call = await CallsAsync(c => c.StartAsync(conversation, caller.Id, CallKind.Video, Socket(caller)));
        await CallsAsync(c => c.AcceptAsync(call.Id, callee.Id, Socket(callee)));
        tracker.Connected(callee.Id, "unrelated-" + call.Id);
        tracker.Connected(caller.Id, "sender-idle-" + call.Id);
        var hub = new CallHubRecorder();
        await WithServiceAsync(tracker, hub, c => c.RelaySignalAsync(call.Id, caller.Id, "offer", "test-offer", Socket(caller)));
        var delivery = Assert.Single(hub.Deliveries);
        Assert.Equal(("client:" + Socket(callee), "CallSignal"), delivery);
        await DeniedAsync(403, () => WithServiceAsync(tracker, hub, c => c.RelaySignalAsync(call.Id, caller.Id, "ice", "{}", "sender-idle-" + call.Id)));
        await DeniedAsync(403, () => WithServiceAsync(tracker, hub, c => c.RelaySignalAsync(call.Id, callee.Id, "offer", "test", Socket(callee))));
        await DeniedAsync(400, () => WithServiceAsync(tracker, hub, c => c.RelaySignalAsync(call.Id, caller.Id, "ice", new string('\u00e9', 8193), Socket(caller))));
        await DeniedAsync(400, () => WithServiceAsync(tracker, hub, c => c.RelaySignalAsync(call.Id, caller.Id, "other", "test", Socket(caller))));
        tracker.Disconnected(callee.Id, Socket(callee));
        await DeniedAsync(409, () => WithServiceAsync(tracker, hub, c => c.RelaySignalAsync(call.Id, caller.Id, "ice", "{}", Socket(caller))));
        Assert.Single(hub.Deliveries);
        await CallsAsync(c => c.EndAsync(call.Id, caller.Id));
    }

    [Theory]
    [InlineData("media_timeout")]
    [InlineData("disconnected")]
    public async Task ExpiredMediaOrDisconnectCannotBeRevivedAndSweepsProduceOneTerminalLog(string reason)
    {
        var (caller, callee, conversation, realTracker) = await PairAsync();
        var tracker = new ExpiringTracker(realTracker);
        var hub = new CallHubRecorder();
        var call = await CallsAsync(c => c.StartAsync(conversation, caller.Id, CallKind.Audio, Socket(caller)));
        await CallsAsync(c => c.AcceptAsync(call.Id, callee.Id, Socket(callee)));
        await CallsAsync(c => c.MarkConnectedAsync(call.Id, caller.Id, Socket(caller)));
        await CallsAsync(c => c.MarkConnectedAsync(call.Id, callee.Id, Socket(callee)));
        tracker.ExpiredCallId = call.Id;
        tracker.MediaExpired = reason == "media_timeout";
        tracker.DisconnectExpired = reason == "disconnected";
        await DeniedAsync(409, () => WithServiceAsync(tracker, hub, c => c.HeartbeatAsync(call.Id, caller.Id, Socket(caller))));
        await DeniedAsync(409, () => WithServiceAsync(tracker, hub, async c => { await c.ResumeAsync(call.Id, caller.Id, Socket(caller)); }));
        await DeniedAsync(409, () => WithServiceAsync(tracker, hub, c => c.RelaySignalAsync(call.Id, caller.Id, "ice", "{}", Socket(caller))));
        await WithServiceAsync(tracker, hub, c => c.SweepExpiredAsync());
        await WithServiceAsync(tracker, hub, c => c.SweepExpiredAsync());
        await AssertTerminalAsync(call.Id, reason);
        var next = await CallsAsync(c => c.StartAsync(conversation, caller.Id, CallKind.Video, Socket(caller)));
        await CallsAsync(c => c.CancelAsync(next.Id, caller.Id));
    }

    [Fact]
    public async Task RingingCallerDisconnectExpiresWithoutWaitingForTheInvitationDeadline()
    {
        var (caller, _, conversation, realTracker) = await PairAsync();
        var call = await CallsAsync(c => c.StartAsync(conversation, caller.Id, CallKind.Audio, Socket(caller)));
        var tracker = new ExpiringTracker(realTracker) { ExpiredCallId = call.Id, DisconnectExpired = true };
        await WithServiceAsync(tracker, new CallHubRecorder(), c => c.SweepExpiredAsync());
        await AssertTerminalAsync(call.Id, "disconnected");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AConversationThatBecomesGroupOrGainsAThirdMemberCannotKeepItsCall(bool addMember)
    {
        var (caller, _, conversation, _) = await PairAsync();
        var call = await CallsAsync(c => c.StartAsync(conversation, caller.Id, CallKind.Audio, Socket(caller)));
        if (addMember)
        {
            var third = await app.CreateUserAsync();
            await app.WithDbAsync(async db =>
            {
                db.ConversationMembers.Add(new ConversationMember { ConversationId = conversation, UserId = third.Id, JoinedDate = DateTime.Now });
                await db.SaveChangesAsync();
            });
        }
        else await app.WithDbAsync(db => db.Conversations.Where(c => c.Id == conversation).ExecuteUpdateAsync(s => s.SetProperty(c => c.IsGroup, true)));
        await CallsAsync(c => c.SweepExpiredAsync());
        await AssertTerminalAsync(call.Id, "participant_unavailable");
        await DeniedAsync(403, () => CallsAsync(c => c.StartAsync(conversation, caller.Id, CallKind.Audio, Socket(caller))));
    }

    [Fact]
    public async Task ProgramAcceptsCookieAndHubQueryJwtButNeverAnApiQueryJwt()
    {
        var user = await app.CreateUserAsync();
        using var anonymous = app.CreateClient();
        // .NET 10 marks SignalR negotiate endpoints with IDisableCookieRedirectMetadata -> 401 instead of 302.
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync("/callHub/negotiate?negotiateVersion=1", null)).StatusCode);
        var auth = await app.LoginAsync(user);
        var token = Uri.EscapeDataString(auth.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.PostAsync("/callHub/negotiate?negotiateVersion=1&access_token=" + token, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/calls/ice-servers?access_token=" + token)).StatusCode);
        using var cookie = app.CreateClient();
        using var login = await ContractAssertions.MvcLoginAsync(cookie, user);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cookie.PostAsync("/callHub/negotiate?negotiateVersion=1", null)).StatusCode);
        var ice = await cookie.GetAsync("/Calls/IceServers");
        Assert.Equal(HttpStatusCode.OK, ice.StatusCode);
        Assert.True(ice.Headers.CacheControl?.NoStore);
        await app.WithDbAsync(db => db.Users.Where(u => u.Id == user.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.LockoutEnd, DateTimeOffset.Now.AddMinutes(5))));
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync("/callHub/negotiate?negotiateVersion=1&access_token=" + token, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await cookie.GetAsync("/Calls/IceServers")).StatusCode);
    }

    [Fact]
    public async Task AppliedP2SchemaMatchesModelSnapshotAndUsesNoActionForTheCallLogForeignKey()
    {
        await app.WithDbAsync(async db =>
        {
            Assert.False(db.Database.HasPendingModelChanges());
            var migrations = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
            Assert.Equal(31, migrations.Length);
            Assert.Contains("20261205121718_Add_P2_Call_Sessions", migrations);
            Assert.Equal("20261205181313_Add_DeviceTokenRegistrationSequence", migrations[^1]);
            var fk = Assert.Single(db.Model.FindEntityType(typeof(Message))!.GetForeignKeys(),
                key => key.Properties.Any(p => p.Name == nameof(Message.CallSessionId)));
            Assert.Equal(DeleteBehavior.NoAction, fk.DeleteBehavior);
            var behavior = await db.Database.SqlQueryRaw<string>("SELECT delete_referential_action_desc AS [Value] FROM sys.foreign_keys WHERE name = N'FK_Messages_CallSessions_CallSessionId'").SingleAsync();
            Assert.Equal("NO_ACTION", behavior);
        });
    }

    private static string Socket(TestAccount account) => "call-security-" + account.Id;
    private async Task<(TestAccount Caller, TestAccount Callee, int Conversation, ICallSessionTracker Tracker)> PairAsync()
    {
        var caller = await app.CreateUserAsync();
        var callee = await app.CreateUserAsync();
        using var scope = app.Services.CreateScope();
        var conversation = await scope.ServiceProvider.GetRequiredService<IChatService>().GetOrCreatePrivateConversationAsync(caller.Id, callee.Id);
        var tracker = app.Services.GetRequiredService<ICallSessionTracker>();
        tracker.Connected(caller.Id, Socket(caller));
        tracker.Connected(callee.Id, Socket(callee));
        return (caller, callee, conversation.Conversation.Id, tracker);
    }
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
    private async Task WithServiceAsync(ICallSessionTracker tracker, IHubContext<CallHub> hub, Func<CallService, Task> action)
    {
        using var scope = app.Services.CreateScope();
        var services = scope.ServiceProvider;
        await action(new CallService(services.GetRequiredService<AppDbContext>(), tracker, hub,
            services.GetRequiredService<IChatService>(), services.GetRequiredService<IOptions<CallOptions>>(),
            services.GetRequiredService<ILogger<CallService>>()));
    }
    private static async Task DeniedAsync(int status, Func<Task> action) =>
        Assert.Equal(status, (await Assert.ThrowsAsync<CallOperationException>(action)).StatusCode);
    private Task AssertTerminalAsync(int callId, string reason) => app.WithDbAsync(async db =>
    {
        var call = await db.CallSessions.Include(c => c.Participants).SingleAsync(c => c.Id == callId);
        Assert.False(CallLifecycle.IsActive(call.Status));
        Assert.Equal(reason, call.EndReason);
        Assert.All(call.Participants, participant => Assert.NotNull(participant.LeftAt));
        Assert.Equal(1, await db.Messages.CountAsync(m => m.CallSessionId == callId && m.Type == MessageType.CallLog));
    });

    private sealed class ExpiringTracker(ICallSessionTracker inner) : ICallSessionTracker
    {
        public int ExpiredCallId { get; set; }
        public bool MediaExpired { get; set; }
        public bool DisconnectExpired { get; set; }
        public void Connected(int userId, string connectionId) => inner.Connected(userId, connectionId);
        public DateTime? Disconnected(int userId, string connectionId) => inner.Disconnected(userId, connectionId);
        public void BindCall(int callId, int userId, string connectionId, bool allowExpiredTransfer = false, int mediaLeaseSeconds = 30) => inner.BindCall(callId, userId, connectionId, allowExpiredTransfer, mediaLeaseSeconds);
        public bool OwnsConnection(int userId, string connectionId) => inner.OwnsConnection(userId, connectionId);
        public string? GetCallConnectionId(int callId, int userId) => inner.GetCallConnectionId(callId, userId);
        public bool OwnsCallConnection(int callId, int userId, string connectionId) => inner.OwnsCallConnection(callId, userId, connectionId);
        public void HeartbeatMedia(int callId, int userId, string connectionId) => inner.HeartbeatMedia(callId, userId, connectionId);
        public bool TryGetCallMediaHeartbeat(int callId, int userId, DateTime now, out DateTime lastHeartbeat) => inner.TryGetCallMediaHeartbeat(callId, userId, now, out lastHeartbeat);
        public bool IsCallMediaLeaseExpired(int callId, int userId, DateTime now, int leaseSeconds) => callId == ExpiredCallId && MediaExpired || inner.IsCallMediaLeaseExpired(callId, userId, now, leaseSeconds);
        public bool TryGetCallDisconnectedAt(int callId, int userId, DateTime now, out DateTime disconnectedAt)
        {
            if (callId == ExpiredCallId && DisconnectExpired) { disconnectedAt = now.AddMinutes(-1); return true; }
            return inner.TryGetCallDisconnectedAt(callId, userId, now, out disconnectedAt);
        }
        public void ReleaseCall(int callId) => inner.ReleaseCall(callId);
        public bool IsOnline(int userId) => inner.IsOnline(userId);
    }

    private sealed class CallHubRecorder : IHubContext<CallHub>
    {
        public List<(string Target, string Event)> Deliveries { get; } = new();
        public IHubClients Clients => new RecordingClients(Deliveries);
        public IGroupManager Groups => new NoGroups();
        private sealed class Proxy(List<(string, string)> deliveries, string target) : IClientProxy
        {
            public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default)
            { deliveries.Add((target, method)); return Task.CompletedTask; }
        }
        private sealed class RecordingClients(List<(string, string)> deliveries) : IHubClients
        {
            public IClientProxy All => new Proxy(deliveries, "all");
            public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => All;
            public IClientProxy Client(string connectionId) => new Proxy(deliveries, "client:" + connectionId);
            public IClientProxy Clients(IReadOnlyList<string> connectionIds) => All;
            public IClientProxy Group(string groupName) => All;
            public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => All;
            public IClientProxy Groups(IReadOnlyList<string> groupNames) => All;
            public IClientProxy User(string userId) => new Proxy(deliveries, "user:" + userId);
            public IClientProxy Users(IReadOnlyList<string> userIds) => All;
        }
        private sealed class NoGroups : IGroupManager
        {
            public Task AddToGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default) => Task.CompletedTask;
            public Task RemoveFromGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default) => Task.CompletedTask;
        }
    }
}
