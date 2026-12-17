using MiNet.Data.Dtos;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace MiNet.Data.Services
{
    /// <summary>
    /// Builds and stores the weekly digest: one in-app notification per active user with the
    /// most-starred repos of the past week in the languages they actually use.
    /// </summary>
    public interface IDigestService
    {
        /// <summary>
        /// Sends the digest to every user who has not received one in the last 6 days.
        /// Returns how many notifications were created.
        /// </summary>
        Task<int> SendWeeklyDigestsAsync(DateTime now, CancellationToken cancellationToken = default);
    }

    public class DigestService : IDigestService
    {
        // Slightly less than 7 days, so a run that starts a bit late never skips a week
        private static readonly TimeSpan MinimumGap = TimeSpan.FromDays(6);

        private const int ReposPerLanguage = 2;
        private const int MaxLanguages = 2;
        private const int DigestWindowDays = 7;

        private readonly AppDbContext _context;
        private readonly IGitHubService _gitHubService;
        private readonly INotificationsService _notificationsService;
        private readonly IMemoryCache _cache;

        public DigestService(AppDbContext context,
            IGitHubService gitHubService,
            INotificationsService notificationsService,
            IMemoryCache cache)
        {
            _context = context;
            _gitHubService = gitHubService;
            _notificationsService = notificationsService;
            _cache = cache;
        }

        public async Task<int> SendWeeklyDigestsAsync(DateTime now, CancellationToken cancellationToken = default)
        {
            var lockAcquired = false;
            var sqlConnection = _context.Database.IsSqlServer() ? _context.Database.GetDbConnection() : null;
            if (sqlConnection != null)
            {
                if (sqlConnection.State != System.Data.ConnectionState.Open)
                    await sqlConnection.OpenAsync(cancellationToken);

                await using var lockCmd = sqlConnection.CreateCommand();
                lockCmd.CommandText = "DECLARE @r INT; EXEC @r = sp_getapplock @Resource = N'minet:weekly-digest', @LockMode = 'Exclusive', @LockOwner = 'Session', @LockTimeout = 0; SELECT @r;";
                var lockResult = Convert.ToInt32(await lockCmd.ExecuteScalarAsync(cancellationToken));
                if (lockResult < 0)
                    return 0; // Another worker/admin trigger is already running.
                lockAcquired = true;
            }

            try
            {
                return await SendWeeklyDigestsCoreAsync(now, cancellationToken);
            }
            finally
            {
                if (lockAcquired && sqlConnection != null && sqlConnection.State == System.Data.ConnectionState.Open)
                {
                    await using var releaseCmd = sqlConnection.CreateCommand();
                    releaseCmd.CommandText = "EXEC sp_releaseapplock @Resource = N'minet:weekly-digest', @LockOwner = 'Session';";
                    await releaseCmd.ExecuteNonQueryAsync(CancellationToken.None);
                }
            }
        }

        private async Task<int> SendWeeklyDigestsCoreAsync(DateTime now, CancellationToken cancellationToken)
        {
            var since = now.Subtract(MinimumGap);

            var recipients = await ParityQueries.PublicUsers(_context)
                .Where(u => !_context.Notifications.Any(n => n.UserId == u.Id &&
                    n.Type == NotificationType.WeeklyDigest && n.DateCreated >= since))
                .Select(u => u.Id)
                .ToListAsync(cancellationToken);

            if (recipients.Count == 0)
                return 0;

            var languageRows = await _context.UserLanguages.AsNoTracking()
                .Where(l => recipients.Contains(l.UserId))
                .Select(l => new { l.UserId, l.Language, l.RepoCount })
                .ToListAsync(cancellationToken);
            var languagesByUser = languageRows.GroupBy(l => l.UserId)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(l => l.RepoCount)
                    .ThenBy(l => l.Language, StringComparer.Ordinal)
                    .Take(MaxLanguages).Select(l => l.Language).ToList());

            var weekTo = now.Date;
            var weekFrom = weekTo.AddDays(-(DigestWindowDays - 1));
            var repoOfTheDay = await _gitHubService.GetRepoOfTheDayAsync(now);

            var sent = 0;
            foreach (var userId in recipients)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var languages = languagesByUser.TryGetValue(userId, out var topLanguages)
                    ? topLanguages : new List<string>();

                var message = await BuildMessageAsync(languages, weekFrom, weekTo, repoOfTheDay, cancellationToken);
                if (message == null)
                    continue; // GitHub unavailable (rate limit) — leave the user unsent so the next tick retries

                await _notificationsService.AddCustomNotificationAsync(userId, NotificationType.WeeklyDigest, message);
                sent++;
            }

            return sent;
        }

        /// <summary>
        /// "Your weekly digest — C#: owner/a (1,204★), owner/b (980★) · Rust: ... · Repo of the day: ..."
        /// Returns null when GitHub could not be reached, so the caller can retry instead of storing a
        /// notification that says "nothing new" when the truth is "rate limited".
        /// </summary>
        private async Task<string?> BuildMessageAsync(List<string> languages, DateTime weekFrom, DateTime weekTo,
            GitHubRepoDto? repoOfTheDay, CancellationToken cancellationToken)
        {
            var parts = new List<string>();
            var anyFailed = false;

            if (languages.Count == 0)
            {
                var generic = await GetWeekReposAsync(null, weekFrom, weekTo, cancellationToken);
                anyFailed |= generic.Failed;
                if (generic.Names.Count > 0)
                    parts.Add($"Top repos: {string.Join(", ", generic.Names)}");
            }
            else
            {
                foreach (var language in languages)
                {
                    var repos = await GetWeekReposAsync(language, weekFrom, weekTo, cancellationToken);
                    anyFailed |= repos.Failed;
                    if (repos.Names.Count > 0)
                        parts.Add($"{language}: {string.Join(", ", repos.Names)}");
                }
            }

            if (parts.Count == 0)
            {
                if (anyFailed)
                    return null;

                parts.Add("nothing new in your languages this week — browse Explore for fresh repositories");
            }

            if (repoOfTheDay != null)
                parts.Add($"repo of the day: {repoOfTheDay.FullName} ({repoOfTheDay.Stars:N0}★)");

            return "Your weekly digest — " + string.Join(" · ", parts);
        }

        private async Task<WeekRepos> GetWeekReposAsync(string? language, DateTime weekFrom, DateTime weekTo,
            CancellationToken cancellationToken)
        {
            var cacheKey = $"digest-repos:{language ?? "any"}:{weekFrom:yyyyMMdd}:{weekTo:yyyyMMdd}";
            if (_cache.TryGetValue(cacheKey, out WeekRepos? cached) && cached != null)
                return cached;

            var result = await _gitHubService.SearchTopReposAsync(weekFrom, weekTo, language, ReposPerLanguage);

            var weekRepos = new WeekRepos(
                result.Items
                    .Take(ReposPerLanguage)
                    .Select(r => $"{r.FullName} ({r.Stars:N0}★)")
                    .ToList(),
                !string.IsNullOrWhiteSpace(result.Error));

            // Only cache real answers; a rate-limit failure must be retried on the next tick
            if (!weekRepos.Failed)
                _cache.Set(cacheKey, weekRepos, TimeSpan.FromHours(6));

            return weekRepos;
        }

        private sealed record WeekRepos(List<string> Names, bool Failed);
    }
}
