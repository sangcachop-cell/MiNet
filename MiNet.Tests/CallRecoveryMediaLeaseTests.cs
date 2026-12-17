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
using Xunit.Abstractions;

namespace MiNet.Tests;

public sealed class CallRecoveryMediaLeaseTrackerTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RecoveredBindingHasOneFiniteInitialLeaseWithoutInventingAMediaHeartbeat(bool mediaLookupFirst)
    {
        var tracker = new CallSessionTracker();
        var observedAt = DateTime.Now;
        if (mediaLookupFirst)
            Assert.False(tracker.TryGetCallMediaHeartbeat(42, 1, observedAt, out _));
        Assert.True(tracker.TryGetCallDisconnectedAt(42, 1, observedAt, out var disconnectedAt));
        Assert.Equal(observedAt, disconnectedAt);
        tracker.Connected(1, "recovered");
        tracker.BindCall(42, 1, "recovered", allowExpiredTransfer: true);
        tracker.BindCall(42, 1, "recovered", allowExpiredTransfer: true);
        Assert.True(tracker.OwnsCallConnection(42, 1, "recovered"));
        Assert.False(tracker.TryGetCallDisconnectedAt(42, 1, observedAt.AddSeconds(29), out _));
        Assert.False(tracker.TryGetCallMediaHeartbeat(42, 1, observedAt.AddSeconds(29), out _));
        Assert.False(tracker.IsCallMediaLeaseExpired(42, 1, observedAt.AddSeconds(29), 30));
        Assert.True(tracker.IsCallMediaLeaseExpired(42, 1, observedAt.AddSeconds(30), 30));
        Assert.True(tracker.IsCallMediaLeaseExpired(42, 1, observedAt.AddMinutes(10), 30));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RebindingPreservesTheLastActualHeartbeat(bool replaceDisconnectedSocket)
    {
        var tracker = new CallSessionTracker();
        tracker.Connected(1, "media");
        tracker.BindCall(42, 1, "media");
        tracker.HeartbeatMedia(42, 1, "media");
        Assert.True(tracker.TryGetCallMediaHeartbeat(42, 1, DateTime.Now, out var heartbeatAt));
        await Task.Delay(25);
        var socket = "media";
        if (replaceDisconnectedSocket)
        {
            tracker.Disconnected(1, socket);
            socket = "recovered";
            tracker.Connected(1, socket);
        }
        tracker.BindCall(42, 1, socket, allowExpiredTransfer: true);
        Assert.True(tracker.TryGetCallMediaHeartbeat(42, 1, DateTime.Now, out var afterResume));
        Assert.Equal(heartbeatAt, afterResume);
        Assert.True(tracker.IsCallMediaLeaseExpired(42, 1, heartbeatAt.AddSeconds(30), 30));
    }

    [Fact]
    public void OnlyAnActualHeartbeatRenewsTheRecoveredLease()
    {
        var tracker = new CallSessionTracker();
        var observedAt = DateTime.Now.AddSeconds(-5);
        Assert.True(tracker.TryGetCallDisconnectedAt(42, 1, observedAt, out _));
        tracker.Connected(1, "recovered");
        tracker.BindCall(42, 1, "recovered");
        tracker.HeartbeatMedia(42, 1, "recovered");
        Assert.True(tracker.TryGetCallMediaHeartbeat(42, 1, DateTime.Now, out var heartbeatAt));
        Assert.True(heartbeatAt > observedAt);
        Assert.False(tracker.IsCallMediaLeaseExpired(42, 1, observedAt.AddSeconds(30), 30));
        Assert.True(tracker.IsCallMediaLeaseExpired(42, 1, heartbeatAt.AddSeconds(30), 30));
    }
}

[Collection(SqlIntegrationCollection.Name)]
[Trait("Category", "SqlIntegration")]
public sealed class CallRecoveryMediaLeaseTests(SqlAppFixture app, ITestOutputHelper output)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConnectedCallAfterTrackerRestartHasAFiniteMediaLeaseDespiteResumeAndRelay(bool renewWithMediaHeartbeat)
    {
        var caller = await app.CreateUserAsync();
        var callee = await app.CreateUserAsync();
        int conversationId;
        using (var scope = app.Services.CreateScope())
            conversationId = (await scope.ServiceProvider.GetRequiredService<IChatService>()
                .GetOrCreatePrivateConversationAsync(caller.Id, callee.Id)).Conversation.Id;
        var oldTracker = new CallSessionTracker();
        oldTracker.Connected(caller.Id, "old-caller");
        oldTracker.Connected(callee.Id, "old-callee");
        var call = await WithCallsAsync(oldTracker, c => c.StartAsync(conversationId, caller.Id, CallKind.Audio, "old-caller"));
        await WithCallsAsync(oldTracker, c => c.AcceptAsync(call.Id, callee.Id, "old-callee"));
        await WithCallsAsync(oldTracker, c => c.MarkConnectedAsync(call.Id, caller.Id, "old-caller"));
        await WithCallsAsync(oldTracker, c => c.MarkConnectedAsync(call.Id, callee.Id, "old-callee"));
        await AssertPersistedAsync(call.Id, CallSessionStatus.Connected, null, 0);

        // A new native tracker models losing only in-memory state across a server restart.
        var recovered = new CallSessionTracker();
        recovered.Connected(caller.Id, "new-caller");
        recovered.Connected(callee.Id, "new-callee");
        await ResumeBothAsync();
        var resumedBy = DateTime.Now;
        Assert.False(recovered.TryGetCallMediaHeartbeat(call.Id, caller.Id, resumedBy, out _));
        Assert.False(recovered.TryGetCallMediaHeartbeat(call.Id, callee.Id, resumedBy, out _));
        Assert.False(recovered.TryGetCallDisconnectedAt(call.Id, caller.Id, resumedBy, out _));
        Assert.False(recovered.TryGetCallDisconnectedAt(call.Id, callee.Id, resumedBy, out _));
        output.WriteLine($"Database={app.DatabaseName}; CallId={call.Id}; fresh tracker resumed both by {resumedBy:O}; heartbeat={renewWithMediaHeartbeat}");
        await WithCallsAsync(recovered, c => c.SweepExpiredAsync());
        await AssertPersistedAsync(call.Id, CallSessionStatus.Connected, null, 0);

        await WaitUntilAsync(resumedBy.AddSeconds(3));
        DateTime? heartbeatAt = null;
        if (renewWithMediaHeartbeat)
        {
            await WithCallsAsync(recovered, c => c.HeartbeatAsync(call.Id, caller.Id, "new-caller"));
            await WithCallsAsync(recovered, c => c.HeartbeatAsync(call.Id, callee.Id, "new-callee"));
            Assert.True(recovered.TryGetCallMediaHeartbeat(call.Id, caller.Id, DateTime.Now, out var callerHeartbeat));
            heartbeatAt = callerHeartbeat;
        }
        await ResumeAndRelayAsync();
        await WaitUntilAsync(resumedBy.AddSeconds(6));
        await ResumeAndRelayAsync();
        if (heartbeatAt.HasValue)
        {
            Assert.True(recovered.TryGetCallMediaHeartbeat(call.Id, caller.Id, DateTime.Now, out var afterResume));
            Assert.Equal(heartbeatAt.Value, afterResume);
        }

        await WaitUntilAsync(resumedBy.AddSeconds(10.25));
        await WithCallsAsync(recovered, c => c.SweepExpiredAsync());
        if (heartbeatAt.HasValue)
        {
            await AssertPersistedAsync(call.Id, CallSessionStatus.Connected, null, 0);
            output.WriteLine("Actual bound media heartbeats kept the call alive beyond its initial recovery lease.");
            await WaitUntilAsync(heartbeatAt.Value.AddSeconds(10.25));
            await WithCallsAsync(recovered, c => c.SweepExpiredAsync());
        }
        await WithCallsAsync(recovered, c => c.SweepExpiredAsync());
        await AssertPersistedAsync(call.Id, CallSessionStatus.Ended, "media_timeout", 1);
        Assert.False(recovered.OwnsCallConnection(call.Id, caller.Id, "new-caller"));
        Assert.False(recovered.OwnsCallConnection(call.Id, callee.Id, "new-callee"));
        output.WriteLine("Persisted Ended/media_timeout, both participants left, exactly one CallLog, and media bindings released.");
        var next = await WithCallsAsync(recovered, c => c.StartAsync(conversationId, caller.Id, CallKind.Audio, "new-caller"));
        await WithCallsAsync(recovered, c => c.CancelAsync(next.Id, caller.Id));
        output.WriteLine("Both users' active-call slots were reusable; the follow-up invitation was cancelled.");

        async Task ResumeBothAsync()
        {
            var first = await WithCallsAsync(recovered, c => c.ResumeAsync(call.Id, caller.Id, "new-caller"));
            var second = await WithCallsAsync(recovered, c => c.ResumeAsync(call.Id, callee.Id, "new-callee"));
            Assert.Equal(CallSessionStatus.Connected, first.Status);
            Assert.Equal(CallSessionStatus.Connected, second.Status);
        }
        async Task ResumeAndRelayAsync()
        {
            await ResumeBothAsync();
            await WithCallsAsync(recovered, c => c.RelaySignalAsync(call.Id, caller.Id, "ice", "{}", "new-caller"));
            await WithCallsAsync(recovered, c => c.RelaySignalAsync(call.Id, callee.Id, "ice", "{}", "new-callee"));
            output.WriteLine($"Repeated Resume and service-level relay completed at {DateTime.Now:O}.");
        }
    }

    private Task AssertPersistedAsync(int callId, CallSessionStatus status, string? reason, int logCount) => app.WithDbAsync(async db =>
    {
        var call = await db.CallSessions.AsNoTracking().Include(c => c.Participants).SingleAsync(c => c.Id == callId);
        Assert.Equal(status, call.Status);
        Assert.Equal(reason, call.EndReason);
        Assert.Equal(logCount, await db.Messages.CountAsync(m => m.CallSessionId == callId && m.Type == MessageType.CallLog));
        if (status == CallSessionStatus.Ended)
        {
            Assert.NotNull(call.EndedAt);
            Assert.All(call.Participants, participant =>
            {
                Assert.Equal(CallParticipantStatus.Left, participant.Status);
                Assert.NotNull(participant.LeftAt);
            });
        }
    });

    private async Task<T> WithCallsAsync<T>(ICallSessionTracker tracker, Func<CallService, Task<T>> action)
    {
        using var scope = app.Services.CreateScope();
        return await action(CreateService(scope.ServiceProvider, tracker));
    }

    private async Task WithCallsAsync(ICallSessionTracker tracker, Func<CallService, Task> action)
    {
        using var scope = app.Services.CreateScope();
        await action(CreateService(scope.ServiceProvider, tracker));
    }

    private static CallService CreateService(IServiceProvider services, ICallSessionTracker tracker) => new(
        services.GetRequiredService<AppDbContext>(), tracker, services.GetRequiredService<IHubContext<CallHub>>(),
        services.GetRequiredService<IChatService>(), Options.Create(new CallOptions { MediaLeaseSeconds = 10, DisconnectGraceSeconds = 30 }),
        services.GetRequiredService<ILogger<CallService>>());

    private static async Task WaitUntilAsync(DateTime deadline)
    {
        var remaining = deadline - DateTime.Now;
        if (remaining > TimeSpan.Zero) await Task.Delay(remaining);
    }
}
