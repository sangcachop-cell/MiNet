namespace MiNet.Data.Dtos.Api
{
    public class StoryAuthorApiDto
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? ProfilePictureUrl { get; set; }
    }

    public class StoryApiDto
    {
        public int Id { get; set; }
        public string ImageUrl { get; set; } = string.Empty;
        public DateTime DateCreated { get; set; }
        public DateTime ExpiresAt { get; set; }
        public bool IsOwner { get; set; }
        public StoryAuthorApiDto Author { get; set; } = new();
    }
}
