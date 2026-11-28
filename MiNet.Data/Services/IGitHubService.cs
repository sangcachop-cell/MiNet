using MiNet.Data.Dtos;

namespace MiNet.Data.Services
{
    public interface IGitHubService
    {
        /// <summary>
        /// Returns repos created within [from, to] (inclusive), ordered by total stars descending.
        /// Results are cached in memory to avoid burning the GitHub Search API rate limit.
        /// </summary>
        /// <param name="language">GitHub language name (e.g. "C#", "TypeScript"); null/empty = all languages.</param>
        Task<GitHubRepoSearchResult> SearchTopReposAsync(DateTime from, DateTime to, string? language, int perPage = 25);

        /// <summary>
        /// Reads a GitHub user's public repositories and returns the languages they use most
        /// (top 3, forks ignored). Cached for 6 hours because it costs a core-API request.
        /// </summary>
        Task<GitHubUserLanguagesResult> GetUserLanguagesAsync(string login);

        /// <summary>
        /// Deterministic "repo of the day": one repo picked from the most-starred repos created
        /// in the last 30 days. Same repo for the whole day, computed on demand (no scheduler).
        /// </summary>
        Task<GitHubRepoDto?> GetRepoOfTheDayAsync(DateTime today);

        /// <summary>
        /// Rough "which language is rising" signal for the admin dashboard: number of repos created
        /// in the current window vs the previous one, per language. Cached for 6 hours because each
        /// language costs two search requests.
        /// </summary>
        Task<List<LanguageMomentumDto>> GetLanguageMomentumAsync(DateTime today, int windowDays = 30);
    }
}
