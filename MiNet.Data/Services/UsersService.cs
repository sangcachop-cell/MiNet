using MiNet.Data.Dtos;
using MiNet.Data.Models;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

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
            return await _appDbContext.Users.FirstOrDefaultAsync(n => n.Id == loggedInUserId) ?? new User();
        }

        public async Task UpdateUserProfilePicture(int loggedInUserId, string profilePictureUrl)
        {
            var userDb = await _appDbContext.Users.FirstOrDefaultAsync(n => n.Id == loggedInUserId);

            if (userDb != null)
            {
                userDb.ProfilePictureUrl = profilePictureUrl;
                _appDbContext.Users.Update(userDb);
                await _appDbContext.SaveChangesAsync();
            }
        }

        public async Task<List<Post>> GetUserPosts(int userId, int? viewerUserId = null)
        {
            var query = _appDbContext.Posts
                .Where(n => n.UserId == userId && n.Reports.Count < 5 && !n.IsDeleted);

            if (viewerUserId.HasValue && viewerUserId.Value != userId)
                query = query.Where(n => !n.IsPrivate);

            var allPosts = await query
                .Include(n => n.User)
                .Include(n => n.Likes)
                .Include(n => n.Favorites)
                .Include(n => n.Comments).ThenInclude(n => n.User)
                .Include(n => n.Reports)
                .Include(n => n.RepoShare)
                .OrderByDescending(n => n.DateCreated)
                .ToListAsync();

            return allPosts;
        }

        public async Task<List<UserLanguage>> GetUserLanguagesAsync(int userId)
        {
            return await _appDbContext.UserLanguages
                .Where(l => l.UserId == userId)
                .OrderByDescending(l => l.RepoCount)
                .ToListAsync();
        }

        public async Task UpdateGitHubProfileAsync(int userId, string login, long? githubId, List<GitHubUserLanguageDto> languages)
        {
            var user = await _appDbContext.Users
                .Include(u => u.Languages)
                .FirstOrDefaultAsync(u => u.Id == userId);

            if (user == null) return;

            user.GitHubLogin = login;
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
        }

        public async Task UnlinkGitHubAsync(int userId)
        {
            var user = await _appDbContext.Users
                .Include(u => u.Languages)
                .FirstOrDefaultAsync(u => u.Id == userId);

            if (user == null) return;

            user.GitHubLogin = null;
            user.GitHubId = null;
            user.GitHubSyncedAt = null;

            _appDbContext.UserLanguages.RemoveRange(user.Languages);

            _appDbContext.Users.Update(user);
            await _appDbContext.SaveChangesAsync();
        }

        public async Task<User?> GetUserByGitHubLoginAsync(string login)
        {
            if (string.IsNullOrWhiteSpace(login)) return null;

            var normalized = login.Trim().ToLower();

            return await _appDbContext.Users
                .FirstOrDefaultAsync(u => u.GitHubLogin != null && u.GitHubLogin.ToLower() == normalized);
        }
    }
}
