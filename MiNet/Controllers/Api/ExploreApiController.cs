using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiNet.Data.Dtos;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Helpers;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Services;
using MiNet.ViewModels.Explore;
using System.Text.RegularExpressions;

namespace MiNet.Controllers.Api
{
    [Route("api/explore")]
    [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme, Roles = AppRoles.User)]
    public class ExploreApiController : BaseApiController
    {
        private const int DefaultRangeInDays = 7;
        private const int MaxRangeInDays = 366;
        private const int DisplayCount = 25;
        private const int CandidatePoolSize = 100;
        private static readonly DateTime EarliestDate = new(2007, 10, 1);

        private static readonly Regex RepoNamePattern =
            new(@"^[A-Za-z0-9._-]+/[A-Za-z0-9._-]+$", RegexOptions.Compiled);

        internal static readonly Regex LanguageFilterPattern =
            new(@"^[A-Za-z0-9#+.\- ]{1,30}$", RegexOptions.Compiled);

        private readonly IGitHubService _gitHubService;
        private readonly IPostsService _postsService;
        private readonly IRepoBookmarksService _repoBookmarksService;
        private readonly IFriendsService _friendsService;

        public ExploreApiController(
            IGitHubService gitHubService,
            IPostsService postsService,
            IRepoBookmarksService repoBookmarksService,
            IFriendsService friendsService)
        {
            _gitHubService = gitHubService;
            _postsService = postsService;
            _repoBookmarksService = repoBookmarksService;
            _friendsService = friendsService;
        }

        [HttpGet]
        public async Task<ActionResult<ExploreResponseApiDto>> GetExplore(
            [FromQuery] DateTime? from = null,
            [FromQuery] DateTime? to = null,
            [FromQuery] string? language = null,
            [FromQuery] string? sort = null)
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            var (rangeFrom, rangeTo) = NormalizeRange(from, to);
            string? selectedLanguage = null;
            if (!string.IsNullOrWhiteSpace(language))
            {
                var trimmedLang = language.Trim();
                if (!LanguageFilterPattern.IsMatch(trimmedLang))
                    return ApiProblem(StatusCodes.Status400BadRequest, "Bad Request", "Invalid language filter.");
                selectedLanguage = trimmedLang;
            }
            var selectedSort = ExploreSorts.IsValid(sort) ? sort! : ExploreSorts.MostStars;

            var result = await _gitHubService.SearchTopReposAsync(rangeFrom, rangeTo, selectedLanguage, CandidatePoolSize);

            var ranked = selectedSort == ExploreSorts.Rising
                ? result.Items.OrderByDescending(r => r.StarsPerDay).Take(DisplayCount).ToList()
                : result.Items.Take(DisplayCount).ToList();

            var bookmarks = await _repoBookmarksService.GetUserBookmarksAsync(userId.Value);
            var savedRepos = new HashSet<string>(bookmarks.Select(b => b.RepoFullName), StringComparer.OrdinalIgnoreCase);

            var friendships = await _friendsService.GetFriendsAsync(userId.Value);
            var networkUserIds = friendships
                .Select(f => f.SenderId == userId.Value ? f.ReceiverId : f.SenderId)
                .Distinct()
                .ToList();

            // Always use local server DateTime.Today (never UTC)
            var repoOfTheDay = await _gitHubService.GetRepoOfTheDayAsync(DateTime.Today);

            var pageRepoNames = ranked.Select(r => r.FullName).ToList();
            if (repoOfTheDay != null)
                pageRepoNames.Add(repoOfTheDay.FullName);

            var shareCounts = await _postsService.GetRepoShareCountsAsync(pageRepoNames, networkUserIds);

            var response = new ExploreResponseApiDto
            {
                From = rangeFrom,
                To = rangeTo,
                Language = selectedLanguage,
                Sort = selectedSort,
                CandidatePool = result.Items.Count,
                TotalCount = result.TotalCount,
                RateLimited = result.RateLimited,
                FromCache = result.FromCache,
                Error = result.Error,
                RemainingRequests = result.RemainingRequests,
                RateLimitResetAt = result.RateLimitResetAt,
                RepoOfTheDay = repoOfTheDay == null ? null : MapRepo(repoOfTheDay, savedRepos, shareCounts),
                Items = ranked.Select(r => MapRepo(r, savedRepos, shareCounts)).ToList()
            };

            return Ok(response);
        }

        [HttpGet("repo-of-the-day")]
        public async Task<ActionResult<ExploreRepoApiDto>> GetRepoOfTheDay()
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            var repo = await _gitHubService.GetRepoOfTheDayAsync(DateTime.Today);
            if (repo == null)
                return ApiProblem(StatusCodes.Status503ServiceUnavailable, "Service Unavailable", "Repo of the day is currently unavailable.");

            var isBookmarked = await _repoBookmarksService.IsBookmarkedAsync(userId.Value, repo.FullName);
            var friendships = await _friendsService.GetFriendsAsync(userId.Value);
            var networkUserIds = friendships
                .Select(f => f.SenderId == userId.Value ? f.ReceiverId : f.SenderId)
                .Distinct()
                .ToList();

            var shareCounts = await _postsService.GetRepoShareCountsAsync(new[] { repo.FullName }, networkUserIds);
            shareCounts.TryGetValue(repo.FullName, out var networkCount);

            return Ok(new ExploreRepoApiDto
            {
                FullName = repo.FullName,
                HtmlUrl = repo.HtmlUrl,
                OwnerAvatarUrl = ApiUrlHelper.NormalizeRelativePath(repo.OwnerAvatarUrl),
                Description = repo.Description,
                Language = repo.Language,
                Stars = repo.Stars,
                Forks = repo.Forks,
                StarsPerDay = repo.StarsPerDay,
                CreatedAt = repo.CreatedAt,
                IsBookmarked = isBookmarked,
                NetworkShareCount = networkCount
            });
        }

        [HttpPost("share")]
        public async Task<ActionResult<PostApiDto>> ShareRepo([FromBody] ShareRepoRequestDto request)
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            if (!TryBuildRepo(
                request.RepoFullName,
                request.RepoHtmlUrl,
                request.OwnerAvatarUrl,
                request.Description,
                request.Language,
                request.Stars,
                request.Forks,
                out var repo))
            {
                return ApiProblem(StatusCodes.Status400BadRequest, "Bad Request", "That repository data is not valid.");
            }

            if (await _postsService.HasUserSharedRepoSinceAsync(userId.Value, repo.FullName, DateTime.Now.AddHours(-1)))
            {
                return ApiProblem(
                    StatusCodes.Status429TooManyRequests,
                    "Too Many Requests",
                    $"You already shared {repo.FullName} in the last hour.");
            }

            var created = await _postsService.CreateRepoSharePostAsync(userId.Value, repo, request.Comment);
            var hydrated = await _postsService.GetPostByIdAsync(created.Id);
            return StatusCode(StatusCodes.Status201Created, PostApiMapper.ToDto(hydrated ?? created, userId.Value));
        }

        internal static bool TryBuildRepo(
            string? fullName,
            string? htmlUrl,
            string? avatarUrl,
            string? description,
            string? language,
            int stars,
            int forks,
            out GitHubRepoDto repo)
        {
            repo = new GitHubRepoDto();

            if (string.IsNullOrWhiteSpace(fullName))
                return false;

            var trimmedName = fullName.Trim();
            if (!RepoNamePattern.IsMatch(trimmedName))
                return false;

            var segments = trimmedName.Split('/');
            if (segments.Length != 2 ||
                segments[0] is "." or ".." ||
                segments[1] is "." or "..")
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(htmlUrl) || !Uri.TryCreate(htmlUrl.Trim(), UriKind.Absolute, out var uri))
                return false;

            if (uri.Scheme != Uri.UriSchemeHttps ||
                !uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) ||
                !uri.IsDefaultPort ||
                !string.IsNullOrEmpty(uri.UserInfo) ||
                !string.IsNullOrEmpty(uri.Query) ||
                !string.IsNullOrEmpty(uri.Fragment) ||
                !uri.AbsolutePath.Trim('/').Equals(trimmedName, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            string? safeAvatar = null;
            if (!string.IsNullOrWhiteSpace(avatarUrl))
            {
                if (!Uri.TryCreate(avatarUrl.Trim(), UriKind.Absolute, out var avatarUri) ||
                    avatarUri.Scheme != Uri.UriSchemeHttps ||
                    !avatarUri.IsDefaultPort ||
                    !string.IsNullOrEmpty(avatarUri.UserInfo) ||
                    !(avatarUri.Host.Equals("avatars.githubusercontent.com", StringComparison.OrdinalIgnoreCase) ||
                      avatarUri.Host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase)))
                {
                    return false;
                }
                safeAvatar = avatarUri.ToString();
            }

            repo = new GitHubRepoDto
            {
                FullName = trimmedName,
                HtmlUrl = uri.ToString(),
                OwnerAvatarUrl = safeAvatar,
                Description = description,
                Language = language,
                Stars = Math.Max(0, stars),
                Forks = Math.Max(0, forks)
            };

            return true;
        }

        private static ExploreRepoApiDto MapRepo(
            GitHubRepoDto repo,
            HashSet<string> savedRepos,
            Dictionary<string, int> shareCounts)
        {
            shareCounts.TryGetValue(repo.FullName, out var networkCount);
            return new ExploreRepoApiDto
            {
                FullName = repo.FullName,
                HtmlUrl = repo.HtmlUrl,
                OwnerAvatarUrl = ApiUrlHelper.NormalizeRelativePath(repo.OwnerAvatarUrl),
                Description = repo.Description,
                Language = repo.Language,
                Stars = repo.Stars,
                Forks = repo.Forks,
                StarsPerDay = repo.StarsPerDay,
                CreatedAt = repo.CreatedAt,
                IsBookmarked = savedRepos.Contains(repo.FullName),
                NetworkShareCount = networkCount
            };
        }

        internal static (DateTime From, DateTime To) NormalizeRange(DateTime? from, DateTime? to)
        {
            var today = DateTime.Today;
            var rangeTo = (to ?? today).Date;
            var rangeFrom = (from ?? rangeTo.AddDays(-(DefaultRangeInDays - 1))).Date;

            if (rangeTo > today) rangeTo = today;
            if (rangeTo < EarliestDate) rangeTo = EarliestDate;
            if (rangeFrom > rangeTo) (rangeFrom, rangeTo) = (rangeTo, rangeFrom);
            if (rangeFrom < EarliestDate) rangeFrom = EarliestDate;
            if ((rangeTo - rangeFrom).TotalDays >= MaxRangeInDays) rangeFrom = rangeTo.AddDays(-(MaxRangeInDays - 1));

            return (rangeFrom, rangeTo);
        }
    }
}
