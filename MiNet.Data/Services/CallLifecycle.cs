using MiNet.Data.Models;

namespace MiNet.Data.Services
{
    public enum CallAction { Accept, Decline, Cancel, End, Connect }

    public static class CallLifecycle
    {
        public static bool IsActive(CallSessionStatus status) => status is
            CallSessionStatus.Ringing or CallSessionStatus.Accepted or CallSessionStatus.Connected;

        public static bool Apply(CallSession call, int userId, CallAction action, DateTime now, int setupTimeoutSeconds = 30)
        {
            var participant = call.Participants.SingleOrDefault(p => p.UserId == userId)
                ?? throw Error(404, "Call was not found.");
            if (!IsActive(call.Status)) throw Error(409, "This call has already ended.");
            if (call.Status is CallSessionStatus.Ringing or CallSessionStatus.Accepted && call.ExpiresAt <= now)
                throw Error(409, "This call has expired.");

            switch (action)
            {
                case CallAction.Accept:
                    RequireRinging(call);
                    RequireCallee(call, userId);
                    participant.Status = CallParticipantStatus.Accepted;
                    participant.JoinedAt = now;
                    call.Status = CallSessionStatus.Accepted;
                    call.ExpiresAt = now.AddSeconds(Math.Clamp(setupTimeoutSeconds, 10, 60));
                    return false;
                case CallAction.Decline:
                    RequireRinging(call);
                    RequireCallee(call, userId);
                    participant.Status = CallParticipantStatus.Declined;
                    participant.LeftAt = now;
                    Terminate(call, CallSessionStatus.Declined, "declined", now);
                    return true;
                case CallAction.Cancel:
                    RequireRinging(call);
                    if (call.InitiatedByUserId != userId) throw Error(403, "Only the caller can cancel before acceptance.");
                    Terminate(call, CallSessionStatus.Cancelled, "cancelled", now);
                    return true;
                case CallAction.End:
                    RequireAccepted(call);
                    Terminate(call, CallSessionStatus.Ended, "ended", now);
                    return true;
                case CallAction.Connect:
                    RequireAccepted(call);
                    if (participant.Status is not (CallParticipantStatus.Accepted or CallParticipantStatus.Connected))
                        throw Error(403, "This participant has not accepted the call.");
                    participant.Status = CallParticipantStatus.Connected;
                    participant.JoinedAt ??= now;
                    if (call.Participants.All(p => p.Status == CallParticipantStatus.Connected))
                    {
                        call.Status = CallSessionStatus.Connected;
                        call.ConnectedAt ??= now;
                    }
                    return false;
                default:
                    throw Error(400, "Unsupported call action.");
            }
        }

        public static void Terminate(CallSession call, CallSessionStatus status, string reason, DateTime now)
        {
            if (!IsActive(call.Status)) throw Error(409, "This call has already ended.");
            if (IsActive(status)) throw new ArgumentOutOfRangeException(nameof(status));
            call.Status = status;
            call.EndedAt = now;
            call.EndReason = reason;
            foreach (var participant in call.Participants.Where(p => p.Status is
                         CallParticipantStatus.Invited or CallParticipantStatus.Accepted or CallParticipantStatus.Connected))
            {
                participant.Status = status == CallSessionStatus.Missed ? CallParticipantStatus.TimedOut : CallParticipantStatus.Left;
                participant.LeftAt = now;
            }
        }

        private static void RequireRinging(CallSession call)
        {
            if (call.Status != CallSessionStatus.Ringing) throw Error(409, "This call is no longer ringing.");
        }

        private static void RequireAccepted(CallSession call)
        {
            if (call.Status is not (CallSessionStatus.Accepted or CallSessionStatus.Connected))
                throw Error(409, "The call has not been accepted.");
        }

        private static void RequireCallee(CallSession call, int userId)
        {
            if (call.InitiatedByUserId == userId) throw Error(403, "Only the invited participant can respond to this call.");
        }

        private static CallOperationException Error(int status, string message) => new(status, message);
    }
}
