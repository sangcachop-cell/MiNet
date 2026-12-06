using System;
using System.ComponentModel.DataAnnotations;

namespace MiNet.Data.Models
{
    public class ConversationMember
    {
        public int Id { get; set; }
        public int ConversationId { get; set; }
        public int UserId { get; set; }
        public DateTime JoinedDate { get; set; }
        public int? LastReadMessageId { get; set; }
        public DateTime? LastReadAt { get; set; }
        public bool IsMuted { get; set; }

        [MaxLength(20)]
        public string Role { get; set; } = "Member";

        // Navigation properties
        public Conversation Conversation { get; set; } = null!;
        public User User { get; set; } = null!;
    }
}
