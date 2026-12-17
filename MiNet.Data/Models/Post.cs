using System.ComponentModel.DataAnnotations;

namespace MiNet.Data.Models
{
    public class Post
    {
        private string _content = string.Empty;

        [Key]
        public int Id { get; set; }
        public String Content
        {
            get => _content;
            set => _content = value ?? string.Empty;
        }
        public String? ImageUrl { get; set; }

        // Canonical language tag ("csharp", "python"...): from the code fence the post holds
        // or from the GitHub repo it shares. Null when the post has neither.
        [MaxLength(30)]
        public string? Language { get; set; }
        public int NrOfReports { get; set; }
        public bool IsPrivate { get; set; }
        public DateTime DateCreated { get; set; }
        public DateTime DateUpdate { get; set; }
        public bool IsDeleted { get; set; }

        //Foreign key
        public int UserId { get; set; }

        //Navigation properties
        public User User { get; set; } = null!;
        public ICollection<Like> Likes { get; set; } = new List<Like>();
        public ICollection<Comment> Comments { get; set; } = new List<Comment>();
        public ICollection<Favorite> Favorites { get; set; } = new List<Favorite>();
        public ICollection<Report> Reports { get; set; } = new List<Report>();

        // Repo share attached to this post (0..1)
        public PostRepoShare? RepoShare { get; set; }
    }
}
