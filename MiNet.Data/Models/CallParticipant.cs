using System;

namespace MiNet.Data.Models
{
    public class CallParticipant
    {
        public int Id { get; set; }
        public int CallSessionId { get; set; }
        public int UserId { get; set; }
        public CallParticipantStatus Status { get; set; }
        public DateTime DateCreated { get; set; }
        public DateTime? JoinedAt { get; set; }
        public DateTime? LeftAt { get; set; }

        public CallSession CallSession { get; set; } = null!;
        public User User { get; set; } = null!;
    }
}
