using Microsoft.EntityFrameworkCore.Metadata.Internal;
using Microsoft.AspNetCore.Identity;
using System.ComponentModel.DataAnnotations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MiNet.Data.Models
{
    public class User : IdentityUser<int>
    {
        public String Name { get; set; } = string.Empty;
        public String? ProfilePictureUrl { get; set; }
        public string? Bio { get; set; }
        public bool IsDeleted { get; set; }

        // Existing accounts keep an unknown registration date when this column is added.
        public DateTime? DateCreated { get; set; } = DateTime.Now;

        // GitHub profile linked by the user (login is enough to fetch public repos)
        [MaxLength(100)]
        public string? GitHubLogin { get; set; }
        public long? GitHubId { get; set; }
        public DateTime? GitHubSyncedAt { get; set; }

        //Navigation properties
        public ICollection<Post> Posts { get; set; } = new List<Post>();
        public ICollection<Story> Stories { get; set; } = new List<Story>();
        public ICollection<Like> Likes { get; set; } = new List<Like>();
        public ICollection<Comment> Comments { get; set; } = new List<Comment>();
        public ICollection<Favorite> Favorites { get; set; } = new List<Favorite>();
        public ICollection<Report> Reports { get; set; } = new List<Report>();
        public ICollection<UserLanguage> Languages { get; set; } = new List<UserLanguage>();
    }
}
