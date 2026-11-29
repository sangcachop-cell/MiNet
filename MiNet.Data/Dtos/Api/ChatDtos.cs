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
    }

    public class ConversationSummaryApiDto
    {
        public int Id { get; set; }
        public string? Title { get; set; }
        public bool IsGroup { get; set; }
        public DateTime DateCreated { get; set; }
        public List<ConversationMemberApiDto> Members { get; set; } = new();
        public ChatMessageApiDto? LastMessage { get; set; }
    }

    public class StartPrivateChatRequestDto
    {
        [Range(1, int.MaxValue)]
        public int TargetUserId { get; set; }
    }

    public class CreateGroupConversationRequestDto
    {
        [Required]
        [MaxLength(100)]
        public string Title { get; set; } = string.Empty;

        [Required]
        [MaxLength(100)]
        public List<int> MemberIds { get; set; } = new();
    }
}
