using System.ComponentModel.DataAnnotations;

namespace MiNet.Data.Dtos.Api
{
    public class ConversationMemberApiDto
    {
        public int UserId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? UserName { get; set; }
        public string? ProfilePictureUrl { get; set; }
        public bool IsDeleted { get; set; }
        public DateTime JoinedDate { get; set; }
        public string Role { get; set; } = "Member";
        public int? LastReadMessageId { get; set; }
        public DateTime? LastReadAt { get; set; }
        public bool IsOnline { get; set; }
    }

    public class ChatMessageApiDto
    {
        public int Id { get; set; }
        public int ConversationId { get; set; }
        public int? SenderId { get; set; }
        public string SenderName { get; set; } = string.Empty;
        public string? SenderProfilePicture { get; set; }
        public string Content { get; set; } = string.Empty;
        public int Type { get; set; }
        public string? FileUrl { get; set; }
        public DateTime DateSent { get; set; }
        public bool IsDeletedUser { get; set; }
        public bool IsDeleted { get; set; }
        public DateTime? DateEdited { get; set; }
    }

    public class ConversationSummaryApiDto
    {
        public int Id { get; set; }
        public string? Title { get; set; }
        public bool IsGroup { get; set; }
        public DateTime DateCreated { get; set; }
        public DateTime UpdatedAt { get; set; }
        public List<ConversationMemberApiDto> Members { get; set; } = new();
        public ChatMessageApiDto? LastMessage { get; set; }
        public int UnreadCount { get; set; }
        public int TotalUnreadCount { get; set; }
        public bool IsMuted { get; set; }
        public int? LastReadMessageId { get; set; }
        public DateTime? LastReadAt { get; set; }
        public string MyRole { get; set; } = "Member";
    }

    public class ChatConversationsPageApiDto
    {
        public List<ConversationSummaryApiDto> Items { get; set; } = new();
        public int Skip { get; set; }
        public int Take { get; set; }
        public int TotalCount { get; set; }
        public bool HasMore { get; set; }
        public int TotalUnreadCount { get; set; }
    }

    public class ChatMessagesPageApiDto
    {
        public List<ChatMessageApiDto> Items { get; set; } = new();
        public int Skip { get; set; }
        public int Take { get; set; }
        public int TotalCount { get; set; }
        public bool HasMore { get; set; }
        public int? NextBeforeId { get; set; }
        public int? NextAfterId { get; set; }
        public int LatestMessageId { get; set; }
    }

    public class ChatReadReceiptApiDto
    {
        public int ConversationId { get; set; }
        public int UserId { get; set; }
        public int? LastReadMessageId { get; set; }
        public DateTime? LastReadAt { get; set; }
    }

    public class MarkChatReadRequestDto
    {
        [Range(1, int.MaxValue)]
        public int? LastReadMessageId { get; set; }
    }

    public class MuteConversationRequestDto
    {
        public bool IsMuted { get; set; }
    }

    public class EditChatMessageRequestDto
    {
        [Required, MaxLength(4000)]
        public string Content { get; set; } = string.Empty;
    }

    public class RenameGroupRequestDto
    {
        [Required, MaxLength(100)]
        public string Title { get; set; } = string.Empty;
    }

    public class AddConversationMembersRequestDto
    {
        [Required, MinLength(1), MaxLength(100)]
        public List<int> MemberIds { get; set; } = new();
    }

    public class TransferChatOwnershipRequestDto
    {
        [Range(1, int.MaxValue)]
        public int UserId { get; set; }
    }

    public class StartPrivateChatRequestDto
    {
        [Range(1, int.MaxValue)]
        public int TargetUserId { get; set; }
    }

    public class CreateGroupConversationRequestDto
    {
        [Required, MaxLength(100)]
        public string Title { get; set; } = string.Empty;

        [Required, MaxLength(100)]
        public List<int> MemberIds { get; set; } = new();
    }
}
