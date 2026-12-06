using System;
using System.Collections.Generic;

namespace MiNet.Data.Models
{
    public enum CallKind
    {
        Audio = 0,
        Video = 1
    }

    public enum CallSessionStatus
    {
        Ringing = 0,
        Accepted = 1,
        Connected = 2,
        Declined = 3,
        Cancelled = 4,
        Missed = 5,
        Ended = 6,
        Failed = 7
    }

    public enum CallParticipantStatus
    {
        Invited = 0,
        Accepted = 1,
        Connected = 2,
        Declined = 3,
        Left = 4,
        TimedOut = 5
    }

    public class CallSession
    {
        public int Id { get; set; }
        public int ConversationId { get; set; }
        public int InitiatedByUserId { get; set; }
        public CallKind Kind { get; set; }
        public CallSessionStatus Status { get; set; }
        public DateTime DateCreated { get; set; }
        public DateTime ExpiresAt { get; set; }
        public DateTime? ConnectedAt { get; set; }
        public DateTime? EndedAt { get; set; }
        public string? EndReason { get; set; }

        public Conversation Conversation { get; set; } = null!;
        public ICollection<CallParticipant> Participants { get; set; } = new List<CallParticipant>();
    }
}
