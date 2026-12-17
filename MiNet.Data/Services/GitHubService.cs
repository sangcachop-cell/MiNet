using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Caching.Memory;
using MiNet.Data.Dtos;

namespace MiNet.Data.Services
{
    /// <summary>
    /// Calls the GitHub Search API: GET /search/repositories?q=created:A..B&sort=stars&order=desc
    /// Rate limit: 10 requests/minute without a token, 30 requests/minute with one,
    /// so every successful result is cached in memory.
    /// </summary>
    public class GitHubService : IGitHubService
    {
        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(15);
        private static readonly TimeSpan UserLanguagesCacheDuration = TimeSpan.FromHours(6);
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly HttpClient _httpClient;
        private readonly IMemoryCache _cache;

        public GitHubService(HttpClient httpClient, IMemoryCache cache)
        {
            _httpClient = httpClient;
            _cache = cache;
        }

        public async Task<GitHubRepoSearchResult> SearchTopReposAsync(DateTime from, DateTime to, string? language, int perPage = 25)
        {
            perPage = Math.Clamp(perPage, 1, 100);

            var languageKey = string.IsNullOrWhiteSpace(language) ? "all" : language.Trim().ToLowerInvariant();
            var cacheKey = $"github-top:{from:yyyyMMdd}:{to:yyyyMMdd}:{languageKey}:{perPage}";

            if (_cache.TryGetValue(cacheKey, out GitHubRepoSearchResult? cached) && cached != null)
            {
                // Return a copy so the view cannot mutate the cached instance
                return new GitHubRepoSearchResult
                {
                    Items = cached.Items,
                    TotalCount = cached.TotalCount,
                    RateLimited = cached.RateLimited,
                    Error = cached.Error,
                    RemainingRequests = cached.RemainingRequests,
                    RateLimitResetAt = cached.RateLimitResetAt,
                    FromCache = true
                };
            }

            var query = $"created:{from:yyyy-MM-dd}..{to:yyyy-MM-dd}";
            if (!string.IsNullOrWhiteSpace(language))
                query += $" language:\"{language.Trim()}\"";

            var requestUrl = $"search/repositories?q={Uri.EscapeDataString(query)}&sort=stars&order=desc&per_page={perPage}&page=1";

            HttpResponseMessage response;
            try
            {
                response = await _httpClient.GetAsync(requestUrl);
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException)
            {
                return new GitHubRepoSearchResult
                {
                    Error = "Could not reach GitHub. Check your network connection and try again."
                };
            }

            using (response)
            {
                var result = new GitHubRepoSearchResult
                {
                    RemainingRequests = ReadRemainingQuota(response),
                    RateLimitResetAt = ReadRateLimitReset(response)
                };

                if (response.StatusCode == HttpStatusCode.Forbidden || response.StatusCode == HttpStatusCode.TooManyRequests)
                {
                    result.RateLimited = true;
                    result.Error = "GitHub blocked the request: search rate limit reached.";
                    return result;
                }

                if (!response.IsSuccessStatusCode)
                {
                    result.Error = $"GitHub returned error {(int)response.StatusCode}.";
                    return result;
                }

                GitHubSearchResponse? payload;
                try
                {
                    payload = await response.Content.ReadFromJsonAsync<GitHubSearchResponse>(JsonOptions);
                }
                catch (JsonException)
                {
                    result.Error = "Could not read the response returned by GitHub.";
                    return result;
                }

                if (payload == null)
                {
                    result.Error = "GitHub returned an empty response.";
                    return result;
                }

                result.TotalCount = payload.TotalCount;
                result.Items = payload.Items.Select(MapToDto).ToList();

                _cache.Set(cacheKey, result, CacheDuration);
                return result;
            }
        }

        private static readonly Regex GitHubLoginPattern =
            new(@"\A[A-Za-z0-9](?:[A-Za-z0-9-]{0,37}[A-Za-z0-9])?\z", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        /// <summary>
        /// Fetches the user's 100 most recently updated public repos and derives their top 3 languages.
        /// Forks are ignored so other people's code does not skew the stack.
        /// </summary>
        public async Task<GitHubUserLanguagesResult> GetUserLanguagesAsync(string login)
        {
            login = (login ?? string.Empty).Trim().TrimStart('@');
            if (string.IsNullOrWhiteSpace(login))
                return new GitHubUserLanguagesResult { Error = "Enter a GitHub username." };
            if (!GitHubLoginPattern.IsMatch(login))
                return new GitHubUserLanguagesResult { Error = "Enter a valid GitHub username of up to 39 characters." };

            var cacheKey = $"github-user-languages:{login.ToLowerInvariant()}";

            if (_cache.TryGetValue(cacheKey, out GitHubUserLanguagesResult? cached) && cached != null)
            {
                return new GitHubUserLanguagesResult
                {
                    Login = cached.Login,
                    PublicRepoCount = cached.PublicRepoCount,
                    Languages = cached.Languages,
                    Error = cached.Error
                };
            }

            HttpResponseMessage response;
            try
            {
                response = await _httpClient.GetAsync(
                    $"users/{Uri.EscapeDataString(login)}/repos?per_page=100&sort=updated&type=owner");
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException)
            {
                return new GitHubUserLanguagesResult
                {
                    Error = "Could not reach GitHub. Check your network connection and try again."
                };
            }

            using (response)
            {
                if (response.StatusCode == HttpStatusCode.NotFound)
                    return new GitHubUserLanguagesResult { Error = $"GitHub user '{login}' was not found." };

                if (response.StatusCode == HttpStatusCode.Forbidden || response.StatusCode == HttpStatusCode.TooManyRequests)
                    return new GitHubUserLanguagesResult { Error = "GitHub rate limit reached. Try again in a few minutes." };

                if (!response.IsSuccessStatusCode)
                    return new GitHubUserLanguagesResult { Error = $"GitHub returned error {(int)response.StatusCode}." };

                List<GitHubUserRepoItem>? repos;
                try
                {
                    repos = await response.Content.ReadFromJsonAsync<List<GitHubUserRepoItem>>(JsonOptions);
                }
                catch (JsonException)
                {
                    return new GitHubUserLanguagesResult { Error = "Could not read the response returned by GitHub." };
                }

                if (repos == null)
                    return new GitHubUserLanguagesResult { Error = "GitHub returned an empty response." };

                var languages = repos
                    .Where(r => !r.Fork && !string.IsNullOrWhiteSpace(r.Language))
                    .GroupBy(r => r.Language!)
                    .Select(g => new GitHubUserLanguageDto
                    {
                        Language = g.Key,
                        RepoCount = g.Count(),
                        Stars = g.Sum(r => r.StargazersCount)
                    })
                    .OrderByDescending(l => l.RepoCount)
                    .ThenByDescending(l => l.Stars)
                    .Take(3)
                    .ToList();

                var result = new GitHubUserLanguagesResult
                {
                    Login = login,
                    PublicRepoCount = repos.Count,
                    Languages = languages
                };

                _cache.Set(cacheKey, result, UserLanguagesCacheDuration);
                return result;
            }
        }

        /// <summary>
        /// One repo per day: the 50 most-starred repos created in the last 30 days are ordered by
        /// name and the day's date seed picks one. Ordering by name keeps the choice stable for the
        /// whole day even when GitHub reshuffles the star ranking.
        /// </summary>
        public async Task<GitHubRepoDto?> GetRepoOfTheDayAsync(DateTime today)
        {
            var to = today.Date;
            var from = to.AddDays(-29);

            // Reuses the regular search, so it also hits the 15-minute cache
            var result = await SearchTopReposAsync(from, to, null, 50);
            if (result.Items.Count == 0) return null;

            var ordered = result.Items
                .OrderBy(r => r.FullName, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var hash = 17;
            foreach (var c in to.ToString("yyyyMMdd"))
                hash = unchecked(hash * 31 + c) & 0x7fffffff;

            return ordered[hash % ordered.Count];
        }

        /// <summary>
        /// Compares how many repos of each language were created in the current window vs the previous
        /// one. Five languages × two windows = ten search requests, so the whole result is cached 6h.
        /// A language whose query fails (rate limit) is returned with Available=false.
        /// </summary>
        public async Task<List<LanguageMomentumDto>> GetLanguageMomentumAsync(DateTime today, int windowDays = 30)
        {
            var to = today.Date;
            var currentFrom = to.AddDays(-(windowDays - 1));
            var previousTo = currentFrom.AddDays(-1);
            var previousFrom = previousTo.AddDays(-(windowDays - 1));

            var cacheKey = $"github-language-momentum:{to:yyyyMMdd}:{windowDays}";
            if (_cache.TryGetValue(cacheKey, out List<LanguageMomentumDto>? cached) && cached != null)
                return cached;

            var languages = new[] { "C#", "JavaScript", "TypeScript", "Python", "Rust" };
            var result = new List<LanguageMomentumDto>();

            foreach (var language in languages)
            {
                var current = await SearchTopReposAsync(currentFrom, to, language, 1);
                var previous = await SearchTopReposAsync(previousFrom, previousTo, language, 1);

                // Stop early when GitHub starts rate limiting — the remaining languages stay "n/a"
                var available = string.IsNullOrWhiteSpace(current.Error) && string.IsNullOrWhiteSpace(previous.Error);

                result.Add(new LanguageMomentumDto
                {
                    Language = language,
                    CurrentCount = current.TotalCount,
                    PreviousCount = previous.TotalCount,
                    Available = available
                });

                if (!available && (current.RateLimited || previous.RateLimited))
                {
                    foreach (var rest in languages.SkipWhile(l => l != language).Skip(1))
                        result.Add(new LanguageMomentumDto { Language = rest, Available = false });

                    break;
                }
            }

            if (result.Count == languages.Length && result.All(item => item.Available))
                _cache.Set(cacheKey, result, UserLanguagesCacheDuration);
            return result;
        }

        private static GitHubRepoDto MapToDto(GitHubSearchItem item)
        {
            return new GitHubRepoDto
            {
                FullName = item.FullName ?? string.Empty,
                HtmlUrl = item.HtmlUrl ?? string.Empty,
                Description = item.Description,
                Language = item.Language,
                Stars = item.StargazersCount,
                Forks = item.ForksCount,
                OpenIssues = item.OpenIssuesCount,
                CreatedAt = item.CreatedAt,
                PushedAt = item.PushedAt,
                OwnerLogin = item.Owner?.Login,
                OwnerAvatarUrl = item.Owner?.AvatarUrl,
                Topics = item.Topics ?? new List<string>()
            };
        }

        private static int? ReadRemainingQuota(HttpResponseMessage response)
        {
            if (response.Headers.TryGetValues("X-RateLimit-Remaining", out var values))
            {
                var raw = values.FirstOrDefault();
                if (int.TryParse(raw, out var remaining))
                    return remaining;
            }
            return null;
        }

        private static DateTimeOffset? ReadRateLimitReset(HttpResponseMessage response)
        {
            if (response.Headers.TryGetValues("X-RateLimit-Reset", out var values))
            {
                var raw = values.FirstOrDefault();
                if (long.TryParse(raw, out var unixSeconds))
                    return DateTimeOffset.FromUnixTimeSeconds(unixSeconds).ToLocalTime();
            }
            return null;
        }
    }
}
