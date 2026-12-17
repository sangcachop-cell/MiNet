using MiNet.Data.Services;

namespace MiNet.Tests;

public sealed class CallSessionTrackerTests
{
    [Fact]
    public void IdleSocketAndUnrelatedReconnectDoNotHideLostMediaSocket()
    {
        var tracker = new CallSessionTracker();
        tracker.Connected(1, "media");
        tracker.Connected(1, "idle");
        tracker.BindCall(42, 1, "media");
        var disconnected = tracker.Disconnected(1, "media");
        Assert.NotNull(disconnected);
        Assert.True(tracker.IsOnline(1));
        tracker.Connected(1, "new-idle");
        Assert.True(tracker.TryGetCallDisconnectedAt(42, 1, DateTime.Now, out var at));
        Assert.Equal(disconnected, at);
        Assert.False(tracker.OwnsCallConnection(42, 1, "idle"));
        Assert.False(tracker.OwnsCallConnection(42, 1, "new-idle"));
        tracker.BindCall(42, 1, "new-idle");
        Assert.False(tracker.TryGetCallDisconnectedAt(42, 1, DateTime.Now, out _));
        Assert.True(tracker.OwnsCallConnection(42, 1, "new-idle"));
    }

    [Fact]
    public void UnknownCallAfterRestartGetsOneStableRecoveryWindow()
    {
        var tracker = new CallSessionTracker();
        var now = new DateTime(2026, 12, 5, 22, 0, 0);
        Assert.True(tracker.TryGetCallDisconnectedAt(42, 1, now, out var first));
        Assert.True(tracker.TryGetCallDisconnectedAt(42, 1, now.AddSeconds(20), out var next));
        Assert.Equal(now, first);
        Assert.Equal(first, next);
        tracker.Connected(1, "recovered");
        Assert.True(tracker.TryGetCallDisconnectedAt(42, 1, now.AddSeconds(21), out _));
        tracker.BindCall(42, 1, "recovered");
        Assert.False(tracker.TryGetCallDisconnectedAt(42, 1, now.AddSeconds(22), out _));
    }

    [Fact]
    public void BindingRejectsForeignOrMissingSocketAndSecondActiveDevice()
    {
        var tracker = new CallSessionTracker();
        tracker.Connected(1, "first");
        tracker.Connected(1, "second");
        Assert.Equal(403, Assert.Throws<CallOperationException>(() => tracker.BindCall(42, 2, "first")).StatusCode);
        Assert.Equal(403, Assert.Throws<CallOperationException>(() => tracker.BindCall(42, 1, "missing")).StatusCode);
        tracker.BindCall(42, 1, "first");
        Assert.Equal(409, Assert.Throws<CallOperationException>(() => tracker.BindCall(42, 1, "second")).StatusCode);
        Assert.Null(tracker.Disconnected(2, "first"));
        Assert.True(tracker.OwnsCallConnection(42, 1, "first"));
    }

    [Fact]
    public void MediaLeaseUsesTheLastHeartbeatAndRejectsAnIdleSocket()
    {
        var tracker = new CallSessionTracker();
        tracker.Connected(1, "media");
        tracker.Connected(1, "idle");
        tracker.BindCall(42, 1, "media");
        tracker.HeartbeatMedia(42, 1, "media");
        Assert.True(tracker.TryGetCallMediaHeartbeat(42, 1, DateTime.Now, out var at));
        Assert.False(tracker.IsCallMediaLeaseExpired(42, 1, at.AddSeconds(29), 30));
        Assert.True(tracker.IsCallMediaLeaseExpired(42, 1, at.AddSeconds(30), 30));
        Assert.Equal(403, Assert.Throws<CallOperationException>(() => tracker.HeartbeatMedia(42, 1, "idle")).StatusCode);
        Assert.Equal("media", tracker.GetCallConnectionId(42, 1));
        tracker.Disconnected(1, "media");
        Assert.Null(tracker.GetCallConnectionId(42, 1));
        Assert.True(tracker.OwnsConnection(1, "idle"));
    }

    [Fact]
    public void EndingCallReleasesOnlyItsOwnMediaBinding()
    {
        var tracker = new CallSessionTracker();
        tracker.Connected(1, "one");
        tracker.Connected(2, "two");
        tracker.BindCall(42, 1, "one");
        tracker.BindCall(43, 2, "two");
        tracker.ReleaseCall(42);
        Assert.False(tracker.OwnsCallConnection(42, 1, "one"));
        Assert.True(tracker.OwnsCallConnection(43, 2, "two"));
        Assert.True(tracker.IsOnline(1));
    }
}
