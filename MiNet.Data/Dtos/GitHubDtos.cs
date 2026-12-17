using System.Text.Json.Serialization;

namespace MiNet.Data.Dtos
{
    /// <summary>
    /// One GitHub repo mapped from the Search API payload,
    /// keeping only the fields the Explore UI renders.
    /// </summary>
    public class GitHubRepoDto
    {
        public string FullName { get; set; } = string.Empty;
        public string HtmlUrl { get; set; } = string.Empty;
        public string? Description { get; set; }
        public string? Language { get; set; }
        public int Stars { get; set; }
        public int Forks { get; set; }
        public int OpenIssues { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime PushedAt { get; set; }
        public string? OwnerLogin { get; set; }
        public string? OwnerAvatarUrl { get; set; }
        public List<string> Topics { get; set; } = new List<string>();

        /// <summary>
        /// Average stars gained per day since the repository was created.
        /// Derived value for the Explore ranking — it is not part of the GitHub payload,
        /// so it is never written back into the cached response.
        /// </summary>
        [JsonIgnore]
        public double StarsPerDay
        {
            get
            {
                // GitHub API returns CreatedAt in UTC; convert to local time before comparing with DateTime.Now.
                var ageInDays = (DateTime.Now - CreatedAt.ToLocalTime()).TotalDays;
                if (ageInDays < 0.5) ageInDays = 0.5;   // a repo created a few hours ago
                return Stars / ageInDays;
            }
        }
    }

    /// <summary>
    /// Result handed back to the controller. RateLimited/Error are mapped from the HTTP status
    /// so the view can render a message instead of throwing.
    /// </summary>
    public class GitHubRepoSearchResult
    {
        public List<GitHubRepoDto> Items { get; set; } = new List<GitHubRepoDto>();
        public int TotalCount { get; set; }
        public bool RateLimited { get; set; }
        public bool FromCache { get; set; }
        public string? Error { get; set; }

        // Rate limit values from the response headers (null when not available)
        public int? RemainingRequests { get; set; }
        public DateTimeOffset? RateLimitResetAt { get; set; }
    }

    // ===== User stack (languages) derived from their public repos =====

    /// <summary>Result of reading a user's public repositories to derive their tech stack.</summary>
    public class GitHubUserLanguagesResult
    {
        public string? Login { get; set; }
        public int PublicRepoCount { get; set; }
        public List<GitHubUserLanguageDto> Languages { get; set; } = new List<GitHubUserLanguageDto>();
        public string? Error { get; set; }
    }

    public class GitHubUserLanguageDto
    {
        public string Language { get; set; } = string.Empty;
        public int RepoCount { get; set; }
        public int Stars { get; set; }
    }

    /// <summary>How many repos of a language were created in the current vs the previous window.</summary>
    public class LanguageMomentumDto
    {
        public string Language { get; set; } = string.Empty;
        public int CurrentCount { get; set; }
        public int PreviousCount { get; set; }
        public bool Available { get; set; } = true;

        public double? ChangePercent =>
            PreviousCount <= 0 ? null : (CurrentCount - PreviousCount) * 100.0 / PreviousCount;
    }

    internal class GitHubUserRepoItem
    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("language")]
        public string? Language { get; set; }

        [JsonPropertyName("stargazers_count")]
        public int StargazersCount { get; set; }

        [JsonPropertyName("fork")]
        public bool Fork { get; set; }
    }

    // ===== Raw GitHub Search API payload (snake_case) =====

    internal class GitHubSearchResponse
    {
        [JsonPropertyName("total_count")]
        public int TotalCount { get; set; }

        [JsonPropertyName("incomplete_results")]
        public bool IncompleteResults { get; set; }

        [JsonPropertyName("items")]
        public List<GitHubSearchItem> Items { get; set; } = new List<GitHubSearchItem>();
    }

    internal class GitHubSearchItem
    {
        [JsonPropertyName("full_name")]
        public string? FullName { get; set; }

        [JsonPropertyName("html_url")]
        public string? HtmlUrl { get; set; }

        [JsonPropertyName("description")]
        public string? Description { get; set; }

        [JsonPropertyName("language")]
        public string? Language { get; set; }

        [JsonPropertyName("stargazers_count")]
        public int StargazersCount { get; set; }

        [JsonPropertyName("forks_count")]
        public int ForksCount { get; set; }

        [JsonPropertyName("open_issues_count")]
        public int OpenIssuesCount { get; set; }

        [JsonPropertyName("created_at")]
        public DateTime CreatedAt { get; set; }

        [JsonPropertyName("pushed_at")]
        public DateTime PushedAt { get; set; }

        [JsonPropertyName("topics")]
        public List<string> Topics { get; set; } = new List<string>();

        [JsonPropertyName("owner")]
        public GitHubSearchOwner? Owner { get; set; }
    }

    internal class GitHubSearchOwner
    {
        [JsonPropertyName("login")]
        public string? Login { get; set; }

        [JsonPropertyName("avatar_url")]
        public string? AvatarUrl { get; set; }
    }
}
