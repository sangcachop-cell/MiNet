namespace MiNet.Data.Dtos.Api
{
    public class PagedResponseDto<T>
    {
        public List<T> Items { get; set; } = new();
        public int Skip { get; set; }
        public int Take { get; set; }
        public int TotalCount { get; set; }
        public bool HasMore => (long)Skip + Items.Count < TotalCount;
    }

    public class PostAuthorApiDto
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? UserName { get; set; }
        public string? ProfilePictureUrl { get; set; }
    }

    public class PostCommentApiDto
    {
        public int Id { get; set; }
        public string Content { get; set; } = string.Empty;
        public DateTime DateCreated { get; set; }
        public DateTime DateUpdated { get; set; }
        public PostAuthorApiDto Author { get; set; } = new();
    }

    public class PostRepoShareApiDto
    {
        public string RepoFullName { get; set; } = string.Empty;
        public string RepoHtmlUrl { get; set; } = string.Empty;
        public string? OwnerAvatarUrl { get; set; }
        public string? Description { get; set; }
        public string? Language { get; set; }
        public int Stars { get; set; }
        public int Forks { get; set; }
        public DateTime DateCreated { get; set; }
    }

    public class PostApiDto
    {
        public int Id { get; set; }
        public string Content { get; set; } = string.Empty;
        public string? ImageUrl { get; set; }
        public string? Language { get; set; }
        public string? LanguageLabel { get; set; }
        public bool IsPrivate { get; set; }
        public bool IsEdited { get; set; }
        public DateTime DateCreated { get; set; }
        public DateTime DateUpdate { get; set; }
        public int LikesCount { get; set; }
        public int CommentsCount { get; set; }
        public int FavoritesCount { get; set; }
        public bool IsLikedByMe { get; set; }
        public bool IsFavoritedByMe { get; set; }
        public bool IsOwner { get; set; }
        public PostAuthorApiDto Author { get; set; } = new();
        public PostRepoShareApiDto? RepoShare { get; set; }
        public List<PostCommentApiDto> Comments { get; set; } = new();
    }
}
