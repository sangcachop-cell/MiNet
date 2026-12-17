using System;

namespace MiNet.Data.Models
{
    public enum MessageType
    {
        Text,
        Image,
        File,
        System,
        CallLog = 4
    }

    public class Message
    {
        private string _content = string.Empty;

        public int Id { get; set; }
        public int ConversationId { get; set; }
        public int? SenderId { get; set; }
        public string Content
        {
            get => _content;
            set => _content = value ?? string.Empty;
        }
        public MessageType Type { get; set; }
        public string? FileUrl { get; set; }
        public DateTime DateSent { get; set; }
        public bool IsDeleted { get; set; }
        public DateTime? DateEdited { get; set; }
        public int? CallSessionId { get; set; }

        // Navigation properties
        public Conversation Conversation { get; set; } = null!;
        public User? Sender { get; set; }
        public CallSession? CallSession { get; set; }
    }
}
