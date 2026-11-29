using System.ComponentModel.DataAnnotations;

namespace MiNet.Data.Dtos.Api
{
    public class ExploreRepoApiDto
    {
        public string FullName { get; set; } = string.Empty;
        public string HtmlUrl { get; set; } = string.Empty;
        public string? OwnerAvatarUrl { get; set; }
        public string? Description { get; set; }
        public string? Language { get; set; }
        public int Stars { get; set; }
        public int Forks { get; set; }
        public double StarsPerDay { get; set; }
        public DateTime CreatedAt { get; set; }
        public bool IsBookmarked { get; set; }
        public int NetworkShareCount { get; set; }
    }

    public class ExploreResponseApiDto
    {
        public DateTime From { get; set; }
        public DateTime To { get; set; }
        public string? Language { get; set; }
        public string Sort { get; set; } = "stars";
        public int CandidatePool { get; set; }
        public int TotalCount { get; set; }
        public bool RateLimited { get; set; }
        public bool FromCache { get; set; }
        public string? Error { get; set; }
        public int? RemainingRequests { get; set; }
        public DateTimeOffset? RateLimitResetAt { get; set; }
        public ExploreRepoApiDto? RepoOfTheDay { get; set; }
        public List<ExploreRepoApiDto> Items { get; set; } = new();
    }

    public class ShareRepoRequestDto
    {
        [Required]
        [MaxLength(200)]
        public string RepoFullName { get; set; } = string.Empty;

        [Required]
        [MaxLength(500)]
        public string RepoHtmlUrl { get; set; } = string.Empty;

        [MaxLength(500)]
        public string? OwnerAvatarUrl { get; set; }

        [MaxLength(1000)]
        public string? Description { get; set; }

        [MaxLength(100)]
        public string? Language { get; set; }

        public int Stars { get; set; }
        public int Forks { get; set; }

        [MaxLength(2000)]
        public string? Comment { get; set; }
    }

    public class BookmarkRepoRequestDto
    {
        [Required]
        [MaxLength(200)]
        public string RepoFullName { get; set; } = string.Empty;

        [Required]
        [MaxLength(500)]
        public string RepoHtmlUrl { get; set; } = string.Empty;

        [MaxLength(500)]
        public string? OwnerAvatarUrl { get; set; }

        [MaxLength(1000)]
        public string? Description { get; set; }

        [MaxLength(100)]
        public string? Language { get; set; }

        public int Stars { get; set; }
    }

    public class RepoBookmarkApiDto
    {
        public int Id { get; set; }
        public string RepoFullName { get; set; } = string.Empty;
        public string RepoHtmlUrl { get; set; } = string.Empty;
        public string? OwnerAvatarUrl { get; set; }
        public string? Description { get; set; }
        public string? Language { get; set; }
        public int Stars { get; set; }
        public DateTime DateCreated { get; set; }
    }

    public class BookmarkToggleResponseDto
    {
        public bool IsSaved { get; set; }
        public string RepoFullName { get; set; } = string.Empty;
    }
}
