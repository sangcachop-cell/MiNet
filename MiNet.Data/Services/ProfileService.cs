using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Helpers;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Helpers.Enums;
using MiNet.Data.Models;

namespace MiNet.Data.Services
{
    public class ProfileService : IProfileService
    {
        private readonly AppDbContext _context;
        private readonly UserManager<User> _userManager;
        private readonly IUsersService _usersService;
        private readonly IFilesService _filesService;
        private readonly IGitHubService _gitHubService;
        private readonly IAccountConnectionRegistry _connectionRegistry;
        private readonly ILogger<ProfileService> _logger;

        public ProfileService(AppDbContext context, UserManager<User> userManager,
            IUsersService usersService, IFilesService filesService, IGitHubService gitHubService,
            IAccountConnectionRegistry connectionRegistry, ILogger<ProfileService> logger)
        {
            _context = context;
            _userManager = userManager;
            _usersService = usersService;
            _filesService = filesService;
            _gitHubService = gitHubService;
            _connectionRegistry = connectionRegistry;
            _logger = logger;
        }

        public async Task<UserProfileApiDto> GetOwnProfileAsync(int userId)
        {
            var user = await GetActiveUserAsync(userId);
            var languages = await _usersService.GetUserLanguagesAsync(userId);
            var roles = await _userManager.GetRolesAsync(user);
            return new UserProfileApiDto
            {
                Id = user.Id,
                Name = user.Name ?? string.Empty,
                UserName = user.UserName,
                Email = user.Email,
                ProfilePictureUrl = ApiUrlHelper.NormalizeRelativePath(user.ProfilePictureUrl),
                Bio = user.Bio,
                GitHubLogin = user.GitHubLogin,
                GitHubId = user.GitHubId,
                GitHubSyncedAt = user.GitHubSyncedAt,
                Roles = roles.ToList(),
                Languages = languages.Select(l => new UserLanguageItemDto
                {
                    Language = l.Language,
                    RepoCount = l.RepoCount
                }).ToList()
            };
        }

        public async Task<PublicUserProfileApiDto?> GetPublicProfileAsync(int userId, int viewerUserId)
        {
            var user = await ParityQueries.PublicUsers(_context).AsNoTracking()
                .Include(u => u.Languages).FirstOrDefaultAsync(u => u.Id == userId);
            if (user == null)
                return null;

            var publicUserIds = ParityQueries.PublicUsers(_context).Select(u => u.Id);
            var friendIds = _context.Friendships
                .Where(f => f.SenderId == userId || f.ReceiverId == userId)
                .Select(f => f.SenderId == userId ? f.ReceiverId : f.SenderId)
                .Where(id => publicUserIds.Contains(id)).Distinct();
            var dto = new PublicUserProfileApiDto
            {
                Id = user.Id,
                Name = user.Name ?? string.Empty,
                UserName = PublicIdentity.UserName(user.UserName, user.Email),
                ProfilePictureUrl = ApiUrlHelper.NormalizeRelativePath(user.ProfilePictureUrl),
                Bio = user.Bio,
                GitHubLogin = user.GitHubLogin,
                GitHubId = user.GitHubId,
                GitHubSyncedAt = user.GitHubSyncedAt,
                Languages = user.Languages.OrderByDescending(l => l.RepoCount).ThenBy(l => l.Id)
                    .Select(l => new UserLanguageItemDto { Language = l.Language, RepoCount = l.RepoCount }).ToList(),
                PostsCount = await ParityQueries.VisiblePosts(_context, viewerUserId).CountAsync(p => p.UserId == userId),
                FriendsCount = await friendIds.CountAsync()
            };

            if (userId == viewerUserId)
            {
                dto.RelationshipStatus = "self";
                return dto;
            }

            var friendshipId = await _context.Friendships.AsNoTracking()
                .Where(f => (f.SenderId == userId && f.ReceiverId == viewerUserId) ||
                    (f.SenderId == viewerUserId && f.ReceiverId == userId))
                .OrderBy(f => f.Id).Select(f => (int?)f.Id).FirstOrDefaultAsync();
            if (friendshipId.HasValue)
            {
                dto.RelationshipStatus = "friends";
                dto.FriendshipId = friendshipId;
                return dto;
            }

            var pending = await _context.FriendRequests.AsNoTracking()
                .Where(r => r.Status == FriendshipStatus.Pending &&
                    ((r.SenderId == userId && r.ReceiverId == viewerUserId) ||
                     (r.SenderId == viewerUserId && r.ReceiverId == userId)))
                .OrderByDescending(r => r.Id).Select(r => new { r.Id, r.SenderId }).FirstOrDefaultAsync();
            if (pending != null)
            {
                dto.RelationshipStatus = pending.SenderId == viewerUserId ? "requestSent" : "requestReceived";
                dto.PendingRequestId = pending.Id;
            }
            return dto;
        }

        public async Task<UserProfileApiDto> UpdateProfileAsync(int userId, UpdateProfileRequestDto request)
        {
            var name = request.Name?.Trim() ?? string.Empty;
            var userName = request.UserName?.Trim() ?? string.Empty;
            var bio = string.IsNullOrWhiteSpace(request.Bio) ? null : request.Bio.Trim();
            if (name.Length is < 1 or > 100 || name.Any(char.IsControl))
                throw new ProfileServiceException(400, "Name must contain between 1 and 100 characters without control characters.");
            if (userName.Length is < 1 or > 50 || userName.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
                throw new ProfileServiceException(400, "Username must contain between 1 and 50 characters without whitespace.");
            if (bio?.Length > 1000)
                throw new ProfileServiceException(400, "Bio cannot exceed 1,000 characters.");

            await using var tx = await _context.Database.BeginTransactionAsync();
            await ParityQueries.LockAsync(_context, $"minet:profile:{userId}");
            var user = await GetActiveUserAsync(userId);
            user.Name = name;
            user.UserName = userName;
            user.Bio = bio;
            var result = await _userManager.UpdateAsync(user);
            EnsureSucceeded(result);

            var claims = await _context.UserClaims
                .Where(c => c.UserId == userId && c.ClaimType == CustomClaim.FullName).ToListAsync();
            _context.UserClaims.RemoveRange(claims);
            _context.UserClaims.Add(new IdentityUserClaim<int>
            {
                UserId = userId,
                ClaimType = CustomClaim.FullName,
                ClaimValue = name
            });
            await _context.SaveChangesAsync();
            await tx.CommitAsync();
            return await GetOwnProfileAsync(userId);
        }

        public async Task<UserProfileApiDto> UpdateAvatarAsync(int userId, IFormFile image, string? authenticatedStampHash = null)
        {
            await GetActiveUserAsync(userId, authenticatedStampHash);
            if (image == null || image.Length == 0)
                throw new ProfileServiceException(400, "Select a profile image to upload.");
            if (image.Length > 10 * 1024 * 1024)
                throw new ProfileServiceException(413, "Image exceeds the 10 MB upload limit.");

            string path;
            try
            {
                path = await _filesService.UploadImageAsync(image, ImageFileType.ProfilePicture);
            }
            catch (ArgumentException ex)
            {
                throw new ProfileServiceException(400, ex.Message);
            }
            if (string.IsNullOrWhiteSpace(path))
                throw new ProfileServiceException(400, "The profile image could not be uploaded.");

            try
            {
                await using var scope = await AccountSecurityTransaction.BeginOrJoinAccountLockAsync(_context, userId);
                var user = await AccountSecurityTransaction.ReloadLockedUserAsync(_context, userId);
                ValidateLockedActiveUser(user, authenticatedStampHash);
                user!.ProfilePictureUrl = path;
                EnsureSucceeded(await _userManager.UpdateAsync(user));
                await scope.CommitIfOwnedAsync();
            }
            catch
            {
                try
                {
                    await _filesService.DeleteUploadedImageAsync(path, ImageFileType.ProfilePicture);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Could not remove an unused profile image after a failed profile update.");
                }
                throw;
            }
            return await GetOwnProfileAsync(userId);
        }

        public async Task ChangePasswordAsync(int userId, string authenticatedStampHash, ChangePasswordRequestDto request)
        {
            if (string.IsNullOrWhiteSpace(authenticatedStampHash))
                throw new ProfileServiceException(401, "Session proof is required.");
            if (string.IsNullOrEmpty(request.CurrentPassword) || request.CurrentPassword.Length > 256 ||
                string.IsNullOrEmpty(request.NewPassword) || request.NewPassword.Length > 256)
                throw new ProfileServiceException(400, "Current and new passwords are required and cannot exceed 256 characters.");
            if (request.NewPassword != request.ConfirmPassword)
                throw new ProfileServiceException(400, "The passwords do not match.");

            await using (var scope = await AccountSecurityTransaction.BeginOrJoinAccountLockAsync(_context, userId))
            {
                var user = await AccountSecurityTransaction.ReloadLockedUserAsync(_context, userId);
                ValidateLockedActiveUser(user, authenticatedStampHash);
                if (!await _userManager.HasPasswordAsync(user!))
                    throw new ProfileServiceException(400, "This account uses external sign-in and does not have a password to change.");

                var (passwordOk, isLockedOut) = await AccountSecurityService.VerifyPasswordWithLockoutAsync(
                    _userManager, user!, request.CurrentPassword);
                if (!passwordOk)
                {
                    await scope.CommitIfOwnedAsync();
                    if (isLockedOut)
                        throw new ProfileServiceException(423, "Your account has been temporarily locked due to multiple failed attempts.");
                    throw new ProfileServiceException(400, "Current password is incorrect.");
                }

                var previousStamp = user!.SecurityStamp;
                EnsureSucceeded(await _userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword));
                if (string.Equals(previousStamp, user.SecurityStamp, StringComparison.Ordinal))
                    EnsureSucceeded(await _userManager.UpdateSecurityStampAsync(user));

                var now = DateTime.Now;
                await _context.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(t => t.RevokedAt, now));
                await _context.UserTokens.Where(t => t.UserId == userId && t.LoginProvider == "MiNet.Account")
                    .ExecuteDeleteAsync();
                await scope.CommitIfOwnedAsync();
            }

            _connectionRegistry.AbortUserConnections(userId);
        }

        public async Task<UserProfileApiDto> SyncGitHubProfileAsync(int userId, string login, string? authenticatedStampHash = null)
        {
            await GetActiveUserAsync(userId, authenticatedStampHash);
            login = (login ?? string.Empty).Trim().TrimStart('@');
            if (!Regex.IsMatch(login, @"\A[A-Za-z0-9](?:[A-Za-z0-9-]{0,37}[A-Za-z0-9])?\z"))
                throw new ProfileServiceException(400, "Enter a valid GitHub username of up to 39 characters.");
            var result = await _gitHubService.GetUserLanguagesAsync(login);
            if (!string.IsNullOrWhiteSpace(result.Error))
                throw new ProfileServiceException(503, result.Error);

            // Public repository metadata never establishes or changes an external sign-in identity.
            if (!await _usersService.UpdateGitHubProfileAsync(userId, result.Login ?? login, null, result.Languages, authenticatedStampHash))
                throw new ProfileServiceException(401, "Session is no longer active.");
            return await GetOwnProfileAsync(userId);
        }

        public async Task<UserProfileApiDto> RemoveGitHubProfileAsync(int userId, string? authenticatedStampHash = null)
        {
            await GetActiveUserAsync(userId, authenticatedStampHash);
            if (!await _usersService.UnlinkGitHubAsync(userId, authenticatedStampHash))
                throw new ProfileServiceException(401, "Session is no longer active.");
            return await GetOwnProfileAsync(userId);
        }

        private async Task<User> GetActiveUserAsync(int userId, string? expectedStampHash = null)
        {
            var user = await _userManager.FindByIdAsync(userId.ToString());
            if (user == null || user.IsDeleted)
                throw new ProfileServiceException(401, "User account was not found.");
            if (await _userManager.IsLockedOutAsync(user))
                throw new ProfileServiceException(403, "Your account is currently locked.");
            if (!string.IsNullOrEmpty(expectedStampHash) &&
                !SecurityStampFingerprint.Matches(user.Id, user.SecurityStamp, expectedStampHash))
                throw new ProfileServiceException(401, "Your session has expired or been revoked.");
            return user;
        }

        private void ValidateLockedActiveUser(User? user, string? expectedStampHash)
        {
            if (user == null || user.IsDeleted)
                throw new ProfileServiceException(401, "User account was not found.");
            var now = DateTimeOffset.UtcNow;
            if (user.LockoutEnabled && user.LockoutEnd.HasValue && user.LockoutEnd > now)
                throw new ProfileServiceException(403, "Your account is currently locked.");
            if (!string.IsNullOrEmpty(expectedStampHash) &&
                !SecurityStampFingerprint.Matches(user.Id, user.SecurityStamp, expectedStampHash))
                throw new ProfileServiceException(401, "Your session has expired or been revoked.");
        }

        private static void EnsureSucceeded(IdentityResult result)
        {
            if (result.Succeeded)
                return;
            var errors = result.Errors.ToList();
            var status = errors.Any(e => e.Code is "DuplicateUserName" or "ConcurrencyFailure") ? 409 : 400;
            throw new ProfileServiceException(status, string.Join(" ", errors.Select(e => e.Description)));
        }
    }
}
