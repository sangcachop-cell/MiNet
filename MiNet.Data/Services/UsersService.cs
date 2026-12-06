using MiNet.Data.Dtos;
using MiNet.Data.Helpers;
using MiNet.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace MiNet.Data.Services
{
    public class UsersService : IUsersService
    {
        private readonly AppDbContext _appDbContext;
        public UsersService(AppDbContext appDbContext)
        {
            _appDbContext = appDbContext;
        }

        public async Task<User> GetUser(int loggedInUserId)
        {
            return await _appDbContext.Users.AsNoTracking().FirstOrDefaultAsync(n => n.Id == loggedInUserId) ?? new User();
        }

        public async Task<bool> UpdateUserProfilePicture(
            int loggedInUserId,
            string profilePictureUrl,
            string? expectedStampHash = null)
        {
            await using var scope = await AccountSecurityTransaction.BeginOrJoinAccountLockAsync(_appDbContext, loggedInUserId);
            var userDb = await AccountSecurityTransaction.ReloadLockedUserAsync(_appDbContext, loggedInUserId);
            if (!IsEligibleActiveUser(userDb, expectedStampHash))
                return false;

            userDb!.ProfilePictureUrl = profilePictureUrl;
            _appDbContext.Users.Update(userDb);
            await _appDbContext.SaveChangesAsync();
            await scope.CommitIfOwnedAsync();
            return true;
        }

        public async Task<List<Post>> GetUserPosts(int userId, int? viewerUserId = null)
        {
            return await ParityQueries.WithPostDetails(ParityQueries.VisiblePosts(_appDbContext, viewerUserId ?? 0)
                    .Where(p => p.UserId == userId))
                .OrderByDescending(p => p.DateCreated).ThenByDescending(p => p.Id).ToListAsync();
        }

        public async Task<PagedPostsResult> GetUserPostsPageAsync(int userId, int viewerUserId, int skip = 0, int take = 20)
        {
            (skip, take) = ParityQueries.Page(skip, take);
            var query = ParityQueries.VisiblePosts(_appDbContext, viewerUserId).Where(p => p.UserId == userId);
            var count = await query.CountAsync();
            return new PagedPostsResult
            {
                TotalCount = count,
                Items = skip >= count ? new List<Post>() : await ParityQueries.WithPostDetails(query)
                    .OrderByDescending(p => p.DateCreated).ThenByDescending(p => p.Id)
                    .Skip(skip).Take(take).ToListAsync()
            };
        }

        public async Task<List<UserLanguage>> GetUserLanguagesAsync(int userId)
        {
            return await _appDbContext.UserLanguages
                .Where(l => l.UserId == userId)
                .OrderByDescending(l => l.RepoCount)
                .ToListAsync();
        }

        public async Task<bool> UpdateGitHubProfileAsync(
            int userId,
            string login,
            long? githubId,
            List<GitHubUserLanguageDto> languages,
            string? expectedStampHash = null)
        {
            await using var scope = await AccountSecurityTransaction.BeginOrJoinAccountLockAsync(_appDbContext, userId);
            var user = await AccountSecurityTransaction.ReloadLockedUserAsync(_appDbContext, userId);
            if (!IsEligibleActiveUser(user, expectedStampHash))
                return false;

            await _appDbContext.Entry(user!).Collection(u => u.Languages).LoadAsync();

            user!.GitHubLogin = login;
            // Metadata-only syncs pass null; only an OAuth result may replace the linked GitHub ID.
            if (githubId.HasValue)
                user.GitHubId = githubId;
            user.GitHubSyncedAt = DateTime.Now;

            _appDbContext.UserLanguages.RemoveRange(user.Languages);

            user.Languages = languages
                .Where(l => !string.IsNullOrWhiteSpace(l.Language))
                .Select(l => new UserLanguage
                {
                    UserId = userId,
                    Language = l.Language,
                    RepoCount = l.RepoCount
                })
                .ToList();

            _appDbContext.Users.Update(user);
            await _appDbContext.SaveChangesAsync();
            await scope.CommitIfOwnedAsync();
            return true;
        }

        public async Task<bool> UnlinkGitHubAsync(int userId, string? expectedStampHash = null)
        {
            await using var scope = await AccountSecurityTransaction.BeginOrJoinAccountLockAsync(_appDbContext, userId);
            var user = await AccountSecurityTransaction.ReloadLockedUserAsync(_appDbContext, userId);
            if (!IsEligibleActiveUser(user, expectedStampHash))
                return false;

            await _appDbContext.Entry(user!).Collection(u => u.Languages).LoadAsync();

            user!.GitHubLogin = null;
            user.GitHubId = null;
            user.GitHubSyncedAt = null;

            _appDbContext.UserLanguages.RemoveRange(user.Languages);

            _appDbContext.Users.Update(user);
            await _appDbContext.SaveChangesAsync();
            await scope.CommitIfOwnedAsync();
            return true;
        }

        public async Task<User?> GetUserByGitHubLoginAsync(string login)
        {
            if (string.IsNullOrWhiteSpace(login)) return null;

            var normalized = login.Trim().ToLower();

            return await _appDbContext.Users
                .Where(u => !u.IsDeleted && u.GitHubLogin != null && u.GitHubLogin.ToLower() == normalized)
                .FirstOrDefaultAsync();
        }

        private static bool IsEligibleActiveUser(User? user, string? expectedStampHash)
        {
            if (user == null || user.IsDeleted)
                return false;

            var now = DateTimeOffset.UtcNow;
            if (user.LockoutEnabled && user.LockoutEnd.HasValue && user.LockoutEnd > now)
                return false;

            if (!string.IsNullOrEmpty(expectedStampHash) &&
                !SecurityStampFingerprint.Matches(user.Id, user.SecurityStamp, expectedStampHash))
                return false;

            return true;
        }
    }
}
