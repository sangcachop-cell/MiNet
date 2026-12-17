using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using MiNet.Data.Helpers.Enums;
using MiNet.Data.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MiNet.Data.Services
{
    public class AdminService : IAdminService
    {
        private readonly AppDbContext _context;
        private readonly UserManager<User> _userManager;
        private readonly IChatConnectionTracker _connectionTracker;
        private readonly IChatService _chat;
        private readonly IAccountConnectionRegistry _connectionRegistry;
        private readonly IFilesService _filesService;
        private readonly IHashtagsService _hashtagsService;
        private readonly ILogger<AdminService> _logger;

        public AdminService(
            AppDbContext context,
            UserManager<User> userManager,
            IChatConnectionTracker connectionTracker,
            IChatService chat,
            IAccountConnectionRegistry connectionRegistry,
            IFilesService filesService,
            IHashtagsService hashtagsService,
            ILogger<AdminService> logger)
        {
            _context = context;
            _userManager = userManager;
            _connectionTracker = connectionTracker;
            _chat = chat;
            _connectionRegistry = connectionRegistry;
            _filesService = filesService;
            _hashtagsService = hashtagsService;
            _logger = logger;
        }

        // ==================== Dashboard ====================
        public async Task<AdminDashboardViewModel> GetDashboardStatsAsync(int topPostsCount = 5)
        {
            var now = DateTime.Now;
            var monthStart = new DateTime(now.Year, now.Month, 1);

            var model = new AdminDashboardViewModel
            {
                TotalUsers = await GetTotalUsersCountAsync(),
                TotalPosts = await _context.Posts.Where(p => !p.IsDeleted && !p.User.IsDeleted).CountAsync(),
                TotalReports = await GetTotalReportsCountAsync(),
                OnlineUsers = await GetOnlineUsersCountAsync(),
                ReportedPostsCount = await _context.Posts
                    .CountAsync(n => n.Reports.Any() && !n.IsDeleted && !n.User.IsDeleted),
                TopPosts = await GetTopPostsAsync(topPostsCount),
                NewUsersThisMonth = await _context.Users
                    .Where(u => !u.IsDeleted && u.DateCreated.HasValue && u.DateCreated.Value >= monthStart && u.DateCreated.Value <= now)
                    .CountAsync(),
                NewPostsThisMonth = await _context.Posts
                    .Where(p => !p.IsDeleted && !p.User.IsDeleted && p.DateCreated >= monthStart && p.DateCreated <= now)
                    .CountAsync()
            };

            model.UnknownRegistrationDates = await _context.Users.CountAsync(u => !u.IsDeleted && u.DateCreated == null);
            var firstMonth = monthStart.AddMonths(-5);
            var users = await _context.Users.Where(u => !u.IsDeleted && u.DateCreated.HasValue && u.DateCreated.Value >= firstMonth && u.DateCreated.Value <= now)
                .GroupBy(u => new { u.DateCreated!.Value.Year, u.DateCreated.Value.Month })
                .Select(g => new { g.Key.Year, g.Key.Month, Count = g.Count() }).ToListAsync();
            var posts = await _context.Posts.Where(p => !p.IsDeleted && !p.User.IsDeleted && p.DateCreated >= firstMonth && p.DateCreated <= now)
                .GroupBy(p => new { p.DateCreated.Year, p.DateCreated.Month })
                .Select(g => new { g.Key.Year, g.Key.Month, Count = g.Count() }).ToListAsync();
            model.MonthlyGrowth = Enumerable.Range(0, 6).Select(i => firstMonth.AddMonths(i)).Select(month => new AdminMonthlyGrowth
            {
                Month = month,
                NewUsers = users.Where(u => u.Year == month.Year && u.Month == month.Month).Select(u => u.Count).FirstOrDefault(),
                NewPosts = posts.Where(p => p.Year == month.Year && p.Month == month.Month).Select(p => p.Count).FirstOrDefault()
            }).ToList();
            return model;
        }

        // ==================== Reported Posts ====================
        public async Task<List<Post>> GetReportedPostsAsync()
        {
            var posts = await _context.Posts
                .Include(n => n.User)
                .Include(n => n.Reports)
                .Include(n => n.Likes).Include(n => n.Comments).Include(n => n.Favorites)
                .AsNoTracking().AsSplitQuery()
                .Where(n => n.Reports.Any() && !n.IsDeleted && !n.User.IsDeleted)
                .OrderByDescending(p => p.Reports.Count).ThenByDescending(p => p.Id)
                .ToListAsync();

            return posts;
        }

        public async Task<AdminReportedPostsPage> GetReportedPostsPageAsync(string? query, int skip = 0, int take = 10)
        {
            skip = Math.Max(0, skip);
            take = Math.Clamp(take, 1, 50);

            var posts = _context.Posts
                .AsNoTracking()
                .Where(n => n.Reports.Any() && !n.IsDeleted && !n.User.IsDeleted);

            if (!string.IsNullOrWhiteSpace(query))
            {
                var term = query.Trim();
                var lowerTerm = term.ToLower();
                if (int.TryParse(term, out var postId))
                {
                    posts = posts.Where(p =>
                        p.Id == postId ||
                        p.Content.ToLower().Contains(lowerTerm) ||
                        p.User.Name.ToLower().Contains(lowerTerm) ||
                        (p.User.UserName != null && p.User.UserName.ToLower().Contains(lowerTerm)));
                }
                else
                {
                    posts = posts.Where(p =>
                        p.Content.ToLower().Contains(lowerTerm) ||
                        p.User.Name.ToLower().Contains(lowerTerm) ||
                        (p.User.UserName != null && p.User.UserName.ToLower().Contains(lowerTerm)));
                }
            }

            var result = new AdminReportedPostsPage { TotalCount = await posts.CountAsync() };
            if (skip < result.TotalCount)
            {
                result.Items = await posts
                    .Include(n => n.User)
                    .Include(n => n.Reports)
                    .Include(n => n.Likes).Include(n => n.Comments).Include(n => n.Favorites)
                    .AsSplitQuery()
                    .OrderByDescending(p => p.Reports.Count).ThenByDescending(p => p.Id)
                    .Skip(skip)
                    .Take(take)
                    .ToListAsync();
            }

            return result;
        }

        public async Task<List<Report>> GetReportsForPostAsync(int postId)
        {
            return await _context.Reports
                .Include(r => r.User)
                .Where(r => r.PostId == postId)
                .OrderByDescending(r => r.DateCreated)
                .ToListAsync();
        }

        public async Task ApproveReportAsync(int postId)
        {
            var postDb = await _context.Posts.FirstOrDefaultAsync(n => n.Id == postId);

            if (postDb != null && !postDb.IsDeleted)
            {
                postDb.IsDeleted = true;
                _context.Posts.Update(postDb);
                await _context.SaveChangesAsync();

                if (!postDb.IsPrivate && !string.IsNullOrWhiteSpace(postDb.Content))
                    await _hashtagsService.ProcessHashtagsForRemovedPostAsync(postDb.Content);
            }
        }

        public async Task RejectReportAsync(int postId)
        {
            await using var tx = await _context.Database.BeginTransactionAsync();
            await ParityQueries.LockAsync(_context, $"minet:post:{postId}");
            var postDb = await _context.Posts.FirstOrDefaultAsync(n => n.Id == postId);
            if (postDb == null)
                return;

            var postReports = await _context.Reports.Where(n => n.PostId == postId).ToListAsync();
            _context.Reports.RemoveRange(postReports);
            postDb.NrOfReports = 0;
            _context.Entry(postDb).Property(p => p.NrOfReports).IsModified = true;
            await _context.SaveChangesAsync();
            await tx.CommitAsync();
        }

        // ==================== User Management ====================
        public async Task<List<User>> GetAllUsersAsync()
        {
            return await _context.Users
                .AsNoTracking()
                .OrderByDescending(u => u.Id)
                .ToListAsync();
        }

        public async Task<User?> GetUserByIdAsync(int userId)
        {
            return await _context.Users
                .Include(u => u.Posts.Where(p => !p.IsDeleted))
                .Include(u => u.Comments) 
                .Include(u => u.Likes)  
                .FirstOrDefaultAsync(u => u.Id == userId);
        }

        public async Task LockUserAsync(int userId)
        {
            await using (var scope = await AccountSecurityTransaction.BeginOrJoinAccountLockAsync(_context, userId))
            {
                var user = await AccountSecurityTransaction.ReloadLockedUserAsync(_context, userId);
                if (user == null) return;

                user.LockoutEnabled = true;
                user.LockoutEnd = DateTimeOffset.UtcNow.AddYears(100); // Permanent lock
                await _context.SaveChangesAsync();

                await RevokeUserSessionsAndDevicesAsync(user);
                await scope.CommitIfOwnedAsync();
            }

            _connectionRegistry.AbortUserConnections(userId);
            await _chat.RefreshAccountChatStateAsync(userId);
        }

        public async Task UnlockUserAsync(int userId)
        {
            await using (var scope = await AccountSecurityTransaction.BeginOrJoinAccountLockAsync(_context, userId))
            {
                var user = await AccountSecurityTransaction.ReloadLockedUserAsync(_context, userId);
                if (user != null)
                {
                    user.LockoutEnd = null;
                    await _context.SaveChangesAsync();
                    await scope.CommitIfOwnedAsync();
                }
            }

            await _chat.RefreshAccountChatStateAsync(userId);
        }

        public async Task DeleteUserAsync(int userId)
        {
            var mediaAssets = new List<(string Path, ImageFileType? ImageType, string? SubFolder)>();

            await using (var scope = await AccountSecurityTransaction.BeginOrJoinAccountLockAsync(_context, userId))
            {
                var user = await AccountSecurityTransaction.ReloadLockedUserAsync(_context, userId);
                if (user == null) return;

                if (!string.IsNullOrWhiteSpace(user.ProfilePictureUrl))
                    mediaAssets.Add((user.ProfilePictureUrl, ImageFileType.ProfilePicture, null));

                // 1. Delete notifications belonging to this user
                var notifications = await _context.Notifications
                    .Where(n => n.UserId == userId)
                    .ToListAsync();
                _context.Notifications.RemoveRange(notifications);

                // 2. Get all post IDs owned by this user
                var userPostIds = await _context.Posts
                    .Where(p => p.UserId == userId)
                    .Select(p => p.Id)
                    .ToListAsync();

                if (userPostIds.Any())
                {
                    // 3. Delete likes on user's posts
                    var likesOnPosts = await _context.Likes
                        .Where(l => userPostIds.Contains(l.PostId))
                        .ToListAsync();
                    _context.Likes.RemoveRange(likesOnPosts);

                    // 4. Delete comments on user's posts
                    var commentsOnPosts = await _context.Comments
                        .Where(c => userPostIds.Contains(c.PostId))
                        .ToListAsync();
                    _context.Comments.RemoveRange(commentsOnPosts);

                    // 5. Delete favorites on user's posts
                    var favoritesOnPosts = await _context.Favorites
                        .Where(f => userPostIds.Contains(f.PostId))
                        .ToListAsync();
                    _context.Favorites.RemoveRange(favoritesOnPosts);

                    // 6. Delete reports on user's posts
                    var reportsOnPosts = await _context.Reports
                        .Where(r => userPostIds.Contains(r.PostId))
                        .ToListAsync();
                    _context.Reports.RemoveRange(reportsOnPosts);

                    // 7. Delete user's posts
                    var posts = await _context.Posts
                        .Where(p => p.UserId == userId)
                        .ToListAsync();
                    foreach (var post in posts)
                    {
                        if (!string.IsNullOrWhiteSpace(post.ImageUrl))
                            mediaAssets.Add((post.ImageUrl, ImageFileType.PostImage, null));
                    }
                    _context.Posts.RemoveRange(posts);
                }

                // 8. Delete likes made by this user (on other posts)
                var userLikes = await _context.Likes
                    .Where(l => l.UserId == userId)
                    .ToListAsync();
                _context.Likes.RemoveRange(userLikes);

                // 9. Delete comments made by this user (on other posts)
                var userComments = await _context.Comments
                    .Where(c => c.UserId == userId)
                    .ToListAsync();
                _context.Comments.RemoveRange(userComments);

                // 10. Delete favorites made by this user
                var userFavorites = await _context.Favorites
                    .Where(f => f.UserId == userId)
                    .ToListAsync();
                _context.Favorites.RemoveRange(userFavorites);

                // 11. Delete reports made by this user
                var userReports = await _context.Reports
                    .Where(r => r.UserId == userId)
                    .ToListAsync();
                _context.Reports.RemoveRange(userReports);

                // 12. Delete user's stories
                var userStories = await _context.Stories
                    .Where(s => s.UserId == userId)
                    .ToListAsync();
                foreach (var story in userStories)
                {
                    if (!string.IsNullOrWhiteSpace(story.ImageUrl))
                        mediaAssets.Add((story.ImageUrl, ImageFileType.StoryImage, null));
                }
                _context.Stories.RemoveRange(userStories);

                // 12b. Soft-delete user's non-call chat messages and collect attachments
                var userMessages = await _context.Messages
                    .Where(m => m.SenderId == userId && m.Type != MessageType.CallLog)
                    .ToListAsync();
                foreach (var msg in userMessages)
                {
                    if (!string.IsNullOrWhiteSpace(msg.FileUrl))
                        mediaAssets.Add((msg.FileUrl, null, "attachments/chat"));
                    msg.IsDeleted = true;
                    msg.Content = string.Empty;
                    msg.FileUrl = null;
                }

                // 13. Delete user's GitHub languages, repo bookmarks, and external logins
                var userLanguages = await _context.UserLanguages
                    .Where(ul => ul.UserId == userId)
                    .ToListAsync();
                _context.UserLanguages.RemoveRange(userLanguages);

                var repoBookmarks = await _context.RepoBookmarks
                    .Where(b => b.UserId == userId)
                    .ToListAsync();
                _context.RepoBookmarks.RemoveRange(repoBookmarks);

                var userLogins = await _context.UserLogins
                    .Where(l => l.UserId == userId)
                    .ToListAsync();
                _context.UserLogins.RemoveRange(userLogins);

                // 14. Soft delete the user and clear GitHub linkage
                user.IsDeleted = true;
                user.Name = "User unavailable";
                user.ProfilePictureUrl = null;
                user.Bio = "This account has been deleted.";
                user.GitHubLogin = null;
                user.GitHubId = null;
                user.GitHubSyncedAt = null;

                _context.Users.Update(user);
                await _context.SaveChangesAsync();

                await RevokeUserSessionsAndDevicesAsync(user);
                await scope.CommitIfOwnedAsync();
            }

            _connectionRegistry.AbortUserConnections(userId);
            await _chat.RefreshAccountChatStateAsync(userId);
            await DeleteOwnedMediaBestEffortAsync(mediaAssets);
        }

        private async Task DeleteOwnedMediaBestEffortAsync(
            List<(string Path, ImageFileType? ImageType, string? SubFolder)> mediaAssets)
        {
            foreach (var asset in mediaAssets)
            {
                try
                {
                    if (asset.ImageType.HasValue)
                        await _filesService.DeleteUploadedImageAsync(asset.Path, asset.ImageType.Value);
                    else if (!string.IsNullOrEmpty(asset.SubFolder))
                        await _filesService.DeleteUploadedFileAsync(asset.Path, asset.SubFolder);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Skipped or failed physical cleanup for deleted user media asset.");
                }
            }
        }

        private async Task RevokeUserSessionsAndDevicesAsync(User user)
        {
            var stampResult = await _userManager.UpdateSecurityStampAsync(user);
            if (!stampResult.Succeeded)
                throw new InvalidOperationException("Could not rotate security stamp.");

            var now = DateTime.Now;
            await _context.RefreshTokens
                .Where(rt => rt.UserId == user.Id && rt.RevokedAt == null)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(rt => rt.RevokedAt, now));

            await _context.DeviceTokens
                .Where(dt => dt.UserId == user.Id)
                .ExecuteDeleteAsync();

            await _context.UserTokens
                .Where(ut => ut.UserId == user.Id && ut.LoginProvider == "MiNet.Account")
                .ExecuteDeleteAsync();
        }

        // ==================== Analytics ====================
        public async Task<int> GetTotalUsersCountAsync()
        {
            return await _context.Users.CountAsync(u => !u.IsDeleted);
        }

        public async Task<int> GetTotalPostsCountAsync()
        {
            return await _context.Posts.Where(p => !p.IsDeleted && !p.User.IsDeleted).CountAsync();
        }

        public async Task<int> GetTotalReportsCountAsync()
        {
            return await _context.Reports.CountAsync(r => !r.Post.IsDeleted && !r.Post.User.IsDeleted);
        }


        public async Task<List<Post>> GetTopPostsAsync(int count = 10)
        {
            return await _context.Posts
                .Include(p => p.User)
                .Include(p => p.Likes).Include(p => p.Comments).Include(p => p.Favorites).Include(p => p.RepoShare)
                .AsNoTracking().AsSplitQuery()
                .Where(p => !p.IsDeleted && !p.User.IsDeleted)
                .OrderByDescending(p => p.Likes.Count).ThenByDescending(p => p.Id)
                .Take(count)
                .ToListAsync();
        }

        public async Task<int> GetOnlineUsersCountAsync()
        {
            var onlineIds = _connectionTracker.GetOnlineUserIds().Distinct().ToList();
            var now = DateTimeOffset.Now;
            return onlineIds.Count == 0 ? 0 : await _context.Users.CountAsync(u => onlineIds.Contains(u.Id) && !u.IsDeleted &&
                (!u.LockoutEnd.HasValue || u.LockoutEnd <= now));
        }

        public async Task<Post?> GetPostByIdAsync(int postId) => await _context.Posts.AsNoTracking().AsSplitQuery()
            .Include(p => p.User).Include(p => p.Likes).Include(p => p.Comments).ThenInclude(c => c.User)
            .Include(p => p.Favorites).Include(p => p.Reports).Include(p => p.RepoShare)
            .FirstOrDefaultAsync(p => p.Id == postId && !p.IsDeleted);

        public async Task<bool> IsAdministratorAsync(int userId)
        {
            var user = await _userManager.FindByIdAsync(userId.ToString());
            return user != null && await _userManager.IsInRoleAsync(user, MiNet.Data.Helpers.Constants.AppRoles.Admin);
        }

        public async Task<AdminUsersPage> GetUsersPageAsync(string? query, string? status, int skip = 0, int take = 20)
        {
            skip = Math.Max(0, skip);
            take = Math.Clamp(take, 1, 50);
            var users = _context.Users.AsNoTracking().AsQueryable();
            var now = DateTimeOffset.Now;
            if (status == "deleted") users = users.Where(u => u.IsDeleted);
            else
            {
                users = users.Where(u => !u.IsDeleted);
                if (status == "locked") users = users.Where(u => u.LockoutEnd.HasValue && u.LockoutEnd > now);
                if (status == "active") users = users.Where(u => !u.LockoutEnd.HasValue || u.LockoutEnd <= now);
            }
            if (!string.IsNullOrWhiteSpace(query))
            {
                var lowerTerm = query.Trim().ToLower();
                users = users.Where(u => u.Name.ToLower().Contains(lowerTerm) || (u.UserName != null && u.UserName.ToLower().Contains(lowerTerm)) ||
                    (u.Email != null && u.Email.ToLower().Contains(lowerTerm)));
            }
            var result = new AdminUsersPage { TotalCount = await users.CountAsync() };
            if (skip < result.TotalCount)
                result.Items = await users.Include(u => u.Posts.Where(p => !p.IsDeleted)).AsSplitQuery()
                    .OrderByDescending(u => u.Id).Skip(skip).Take(take).ToListAsync();
            return result;
        }
    }
}