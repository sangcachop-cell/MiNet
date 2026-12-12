using System.ComponentModel.DataAnnotations;

namespace MiNet.Data.Dtos.Api
{
    public class PublicUserSummaryApiDto
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? UserName { get; set; }
        public string? ProfilePictureUrl { get; set; }
        public string? Bio { get; set; }
        public string? GitHubLogin { get; set; }
        public List<UserLanguageItemDto> Languages { get; set; } = new();
    }

    public class PublicUserProfileApiDto : PublicUserSummaryApiDto
    {
        public long? GitHubId { get; set; }
        public DateTime? GitHubSyncedAt { get; set; }
        public int PostsCount { get; set; }
        public int FriendsCount { get; set; }
        public string RelationshipStatus { get; set; } = "none";
        public int? FriendshipId { get; set; }
        public int? PendingRequestId { get; set; }
    }

    public class UpdateProfileRequestDto
    {
        [Required, MaxLength(100)]
        public string Name { get; set; } = string.Empty;

        [Required, MaxLength(50)]
        public string UserName { get; set; } = string.Empty;

        [MaxLength(1000)]
        public string? Bio { get; set; }
    }

    public class ChangePasswordRequestDto
    {
        [Required, MaxLength(256)]
        public string CurrentPassword { get; set; } = string.Empty;

        [Required, MinLength(4), MaxLength(256)]
        public string NewPassword { get; set; } = string.Empty;

        [Required, Compare(nameof(NewPassword), ErrorMessage = "The passwords do not match.")]
        public string ConfirmPassword { get; set; } = string.Empty;
    }

    public class SyncGitHubProfileRequestDto
    {
        [Required, MaxLength(40)]
        public string GitHubLogin { get; set; } = string.Empty;
    }
}
