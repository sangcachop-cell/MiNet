using System.ComponentModel.DataAnnotations;

namespace MiNet.Data.Dtos.Api
{
    public class UserBriefApiDto
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? UserName { get; set; }
        public string? ProfilePictureUrl { get; set; }
    }

    public class FriendItemApiDto
    {
        public int FriendshipId { get; set; }
        public DateTime Since { get; set; }
        public UserBriefApiDto User { get; set; } = new();
    }

    public class FriendRequestApiDto
    {
        public int Id { get; set; }
        public string Status { get; set; } = string.Empty;
        public DateTime DateCreated { get; set; }
        public DateTime DateUpdated { get; set; }
        public UserBriefApiDto Sender { get; set; } = new();
        public UserBriefApiDto Receiver { get; set; } = new();
    }

    public class FriendsRequestsOverviewDto
    {
        public List<FriendRequestApiDto> Received { get; set; } = new();
        public List<FriendRequestApiDto> Sent { get; set; } = new();
    }

    public class SendFriendRequestDto
    {
        [Range(1, int.MaxValue)]
        public int ReceiverId { get; set; }
    }

    public class UpdateFriendRequestDto
    {
        [Required]
        [MaxLength(30)]
        public string Status { get; set; } = string.Empty;
    }

    public class SuggestedFriendApiDto
    {
        public UserBriefApiDto User { get; set; } = new();
        public int FriendsCount { get; set; }
        public int SharedLanguages { get; set; }
    }

    public class NotificationApiDto
    {
        public int Id { get; set; }
        public string Message { get; set; } = string.Empty;
        public bool IsRead { get; set; }
        public string Type { get; set; } = string.Empty;
        public int? PostId { get; set; }
        public DateTime DateCreated { get; set; }
        public DateTime DateUpdated { get; set; }
    }

    public class NotificationsResponseApiDto : PagedResponseDto<NotificationApiDto>
    {
        public int UnreadCount { get; set; }
    }

    public class MarkAllNotificationsReadResponseDto
    {
        public int UnreadCount { get; set; }
    }

    public class MarkNotificationReadResponseDto
    {
        public int NotificationId { get; set; }
        public int UnreadCount { get; set; }
    }
}
