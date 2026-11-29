namespace MiNet.Data.Dtos.Api
{
    public class UserLanguageItemDto
    {
        public string Language { get; set; } = string.Empty;
        public int RepoCount { get; set; }
    }

    public class UserProfileApiDto
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Email { get; set; }
        public string? UserName { get; set; }
        public string? ProfilePictureUrl { get; set; }
        public string? Bio { get; set; }
        public string? GitHubLogin { get; set; }
        public long? GitHubId { get; set; }
        public DateTime? GitHubSyncedAt { get; set; }
        public List<string> Roles { get; set; } = new();
        public List<UserLanguageItemDto> Languages { get; set; } = new();
    }
}
