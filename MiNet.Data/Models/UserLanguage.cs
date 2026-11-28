namespace MiNet.Data.Models
{
    /// <summary>
    /// A language found in the user's public GitHub repositories, with how many repos use it.
    /// Refreshed when the user (re)links their GitHub account.
    /// </summary>
    public class UserLanguage
    {
        public int Id { get; set; }

        public int UserId { get; set; }

        public string Language { get; set; } = string.Empty;

        public int RepoCount { get; set; }

        // Navigation property
        public User User { get; set; } = null!;
    }
}
