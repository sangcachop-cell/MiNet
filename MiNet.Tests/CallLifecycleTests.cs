using MiNet.Data.Models;
using MiNet.Data.Services;

namespace MiNet.Tests;

public sealed class CallLifecycleTests
{
    private static readonly DateTime Now = new(2026, 12, 5, 22, 0, 0);

    private static CallSession Ringing() => new()
    {
        Id = 42, InitiatedByUserId = 1, Status = CallSessionStatus.Ringing,
        ExpiresAt = Now.AddSeconds(40), Participants = new List<CallParticipant>
        {
            new() { UserId = 1, Status = CallParticipantStatus.Accepted, JoinedAt = Now },
            new() { UserId = 2, Status = CallParticipantStatus.Invited }
        }
    };

    [Fact]
    public void BothMediaAcknowledgementsAreRequiredBeforeConnected()
    {
        var call = Ringing();
        Assert.False(CallLifecycle.Apply(call, 2, CallAction.Accept, Now));
        Assert.Equal(Now.AddSeconds(30), call.ExpiresAt);
        Assert.False(CallLifecycle.Apply(call, 1, CallAction.Connect, Now.AddSeconds(1)));
        Assert.Equal(CallSessionStatus.Accepted, call.Status);
        Assert.Null(call.ConnectedAt);
        Assert.False(CallLifecycle.Apply(call, 2, CallAction.Connect, Now.AddSeconds(2)));
        Assert.Equal(CallSessionStatus.Connected, call.Status);
        Assert.Equal(Now.AddSeconds(2), call.ConnectedAt);
        CallLifecycle.Apply(call, 2, CallAction.Connect, Now.AddSeconds(3));
        Assert.Equal(Now.AddSeconds(2), call.ConnectedAt);
        Assert.True(CallLifecycle.Apply(call, 1, CallAction.End, Now.AddSeconds(90)));
        Assert.All(call.Participants, p => Assert.Equal(CallParticipantStatus.Left, p.Status));
    }

    [Theory]
    [InlineData(CallAction.Accept, 1, 403)]
    [InlineData(CallAction.Decline, 1, 403)]
    [InlineData(CallAction.Cancel, 2, 403)]
    [InlineData(CallAction.End, 1, 409)]
    [InlineData(CallAction.Connect, 2, 409)]
    [InlineData(CallAction.Accept, 3, 404)]
    public void RejectsUnauthorizedAndOutOfOrderActionsWithoutChangingInvitation(CallAction action, int userId, int status)
    {
        var call = Ringing();
        Assert.Equal(status, Assert.Throws<CallOperationException>(() => CallLifecycle.Apply(call, userId, action, Now)).StatusCode);
        Assert.Equal(CallSessionStatus.Ringing, call.Status);
        Assert.Equal(CallParticipantStatus.Invited, call.Participants.Single(p => p.UserId == 2).Status);
        Assert.Null(call.EndedAt);
    }

    [Theory]
    [InlineData(CallAction.Accept)]
    [InlineData(CallAction.Decline)]
    [InlineData(CallAction.Cancel)]
    public void ExpiryBoundaryRejectsReplayedInvitation(CallAction action)
    {
        var call = Ringing();
        call.ExpiresAt = Now;
        var actor = action == CallAction.Cancel ? 1 : 2;
        Assert.Equal(409, Assert.Throws<CallOperationException>(() => CallLifecycle.Apply(call, actor, action, Now)).StatusCode);
        Assert.Equal(CallSessionStatus.Ringing, call.Status);
    }

    [Fact]
    public void AcceptedButUnconnectedCallCannotBeRevivedAfterSetupDeadline()
    {
        var call = Ringing();
        CallLifecycle.Apply(call, 2, CallAction.Accept, Now);
        Assert.Equal(409, Assert.Throws<CallOperationException>(() => CallLifecycle.Apply(call, 1, CallAction.Connect, Now.AddSeconds(30))).StatusCode);
        CallLifecycle.Terminate(call, CallSessionStatus.Failed, "connection_timeout", Now.AddSeconds(30));
        Assert.Equal("connection_timeout", call.EndReason);
        Assert.All(call.Participants, p => Assert.NotNull(p.LeftAt));
    }

    [Theory]
    [InlineData(CallAction.Cancel, 1, CallSessionStatus.Cancelled)]
    [InlineData(CallAction.Decline, 2, CallSessionStatus.Declined)]
    public void TerminalTransitionOccursOnlyOnce(CallAction action, int actor, CallSessionStatus expected)
    {
        var call = Ringing();
        Assert.True(CallLifecycle.Apply(call, actor, action, Now));
        Assert.Equal(expected, call.Status);
        Assert.Equal(Now, call.EndedAt);
        Assert.Equal(409, Assert.Throws<CallOperationException>(() => CallLifecycle.Apply(call, actor, action, Now.AddSeconds(1))).StatusCode);
        Assert.Equal(Now, call.EndedAt);
    }

    [Theory]
    [InlineData(CallSessionStatus.Declined)]
    [InlineData(CallSessionStatus.Cancelled)]
    [InlineData(CallSessionStatus.Missed)]
    [InlineData(CallSessionStatus.Ended)]
    [InlineData(CallSessionStatus.Failed)]
    public void TerminalCallRejectsEveryParticipantAction(CallSessionStatus state)
    {
        foreach (var action in Enum.GetValues<CallAction>())
        {
            var call = Ringing();
            CallLifecycle.Terminate(call, state, "test", Now);
            Assert.Equal(409, Assert.Throws<CallOperationException>(() => CallLifecycle.Apply(call, 2, action, Now)).StatusCode);
            Assert.Equal(state, call.Status);
        }
    }

    [Fact]
    public void SystemTimeoutDoesNotDependOnParticipantAccountRemainingActive()
    {
        var call = Ringing();
        call.Participants.First().User = new User { IsDeleted = true };
        CallLifecycle.Terminate(call, CallSessionStatus.Missed, "timeout", Now);
        Assert.All(call.Participants, p => Assert.Equal(CallParticipantStatus.TimedOut, p.Status));
        Assert.Equal(409, Assert.Throws<CallOperationException>(() => CallLifecycle.Terminate(call, CallSessionStatus.Missed, "timeout", Now)).StatusCode);
    }
}
