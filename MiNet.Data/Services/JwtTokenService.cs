using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Helpers;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Helpers.Options;
using MiNet.Data.Models;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

namespace MiNet.Data.Services
{
    public class JwtTokenService : IJwtTokenService
    {
        private readonly AppDbContext _context;
        private readonly UserManager<User> _userManager;
        private readonly IAccountConnectionRegistry _connectionRegistry;
        private readonly JwtOptions _options;

        public JwtTokenService(
            AppDbContext context,
            UserManager<User> userManager,
            IAccountConnectionRegistry connectionRegistry,
            IOptions<JwtOptions> options)
        {
            _context = context;
            _userManager = userManager;
            _connectionRegistry = connectionRegistry;
            _options = options.Value;
        }

        public async Task<AuthResponseDto?> IssueTokensAsync(int userId, string authenticatedStampHash)
        {
            ValidateOptions();
            if (userId <= 0 || string.IsNullOrWhiteSpace(authenticatedStampHash))
                return null;

            await using var scope = await AccountSecurityTransaction.BeginOrJoinAccountLockAsync(_context, userId);
            var user = await AccountSecurityTransaction.ReloadLockedUserAsync(_context, userId);
            if (user == null || user.IsDeleted || string.IsNullOrWhiteSpace(user.SecurityStamp))
                return null;

            if (await _userManager.IsLockedOutAsync(user))
                return null;

            if (!SecurityStampFingerprint.Matches(user.Id, user.SecurityStamp, authenticatedStampHash))
                return null;

            var roles = await _userManager.GetRolesAsync(user);
            var now = DateTime.Now;
            var (accessToken, expiresAt, expiresInSeconds) = GenerateAccessToken(user, roles, now);
            var (rawRefreshToken, refreshTokenHash) = GenerateRefreshToken();

            var entity = new RefreshToken
            {
                UserId = user.Id,
                TokenHash = refreshTokenHash,
                DateCreated = now,
                ExpiresAt = now.AddDays(_options.RefreshTokenDays)
            };

            await _context.RefreshTokens.AddAsync(entity);
            await _context.SaveChangesAsync();
            await scope.CommitIfOwnedAsync();

            return BuildAuthResponse(user, roles, accessToken, rawRefreshToken, expiresInSeconds, expiresAt);
        }

        public async Task<AuthResponseDto?> RefreshTokensAsync(string refreshToken)
        {
            ValidateOptions();

            if (string.IsNullOrWhiteSpace(refreshToken))
                return null;

            var incomingHash = HashToken(refreshToken.Trim());
            var ownerId = await _context.RefreshTokens
                .AsNoTracking()
                .Where(rt => rt.TokenHash == incomingHash)
                .Select(rt => (int?)rt.UserId)
                .SingleOrDefaultAsync();

            if (!ownerId.HasValue)
                return null;

            await using var scope = await AccountSecurityTransaction.BeginOrJoinAccountLockAsync(_context, ownerId.Value);
            var user = await AccountSecurityTransaction.ReloadLockedUserAsync(_context, ownerId.Value);
            var stored = await _context.RefreshTokens
                .AsNoTracking()
                .FirstOrDefaultAsync(rt => rt.TokenHash == incomingHash);

            if (stored == null || user == null)
                return null;

            var now = DateTime.Now;

            // Reuse detection: if an already-rotated token is replayed, revoke all active sessions for this user.
            if (stored.IsRevoked && !string.IsNullOrEmpty(stored.ReplacedByTokenHash))
            {
                await _context.RefreshTokens
                    .Where(rt => rt.UserId == stored.UserId && rt.RevokedAt == null)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(rt => rt.RevokedAt, now));
                await _userManager.UpdateSecurityStampAsync(user);
                await scope.CommitIfOwnedAsync();
                _connectionRegistry.AbortUserConnections(user.Id);
                return null;
            }

            if (!stored.IsActive || user.IsDeleted || string.IsNullOrWhiteSpace(user.SecurityStamp))
                return null;

            if (await _userManager.IsLockedOutAsync(user))
                return null;

            var roles = await _userManager.GetRolesAsync(user);
            var (accessToken, expiresAt, expiresInSeconds) = GenerateAccessToken(user, roles, now);
            var (rawRefreshToken, newHash) = GenerateRefreshToken();

            var affected = await _context.RefreshTokens
                .Where(rt => rt.Id == stored.Id && rt.RevokedAt == null && rt.ExpiresAt > now)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(rt => rt.RevokedAt, now)
                    .SetProperty(rt => rt.ReplacedByTokenHash, newHash));

            if (affected != 1)
                return null;

            var replacement = new RefreshToken
            {
                UserId = stored.UserId,
                TokenHash = newHash,
                DateCreated = now,
                ExpiresAt = now.AddDays(_options.RefreshTokenDays)
            };

            await _context.RefreshTokens.AddAsync(replacement);
            await _context.SaveChangesAsync();
            await scope.CommitIfOwnedAsync();

            return BuildAuthResponse(user, roles, accessToken, rawRefreshToken, expiresInSeconds, expiresAt);
        }

        public async Task<bool> RevokeRefreshTokenAsync(string refreshToken, int? expectedUserId = null)
        {
            if (string.IsNullOrWhiteSpace(refreshToken))
                return false;

            var hash = HashToken(refreshToken.Trim());
            var ownerId = await _context.RefreshTokens
                .AsNoTracking()
                .Where(rt => rt.TokenHash == hash)
                .Select(rt => (int?)rt.UserId)
                .SingleOrDefaultAsync();

            if (!ownerId.HasValue)
                return false;

            if (expectedUserId.HasValue && ownerId.Value != expectedUserId.Value)
                return false;

            await using var scope = await AccountSecurityTransaction.BeginOrJoinAccountLockAsync(_context, ownerId.Value);
            var stored = await _context.RefreshTokens
                .AsNoTracking()
                .SingleOrDefaultAsync(rt => rt.TokenHash == hash);

            if (stored == null)
                return false;

            if (expectedUserId.HasValue && stored.UserId != expectedUserId.Value)
                return false;

            if (!stored.IsRevoked)
            {
                var now = DateTime.Now;
                await _context.RefreshTokens
                    .Where(rt => rt.Id == stored.Id && rt.RevokedAt == null)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(rt => rt.RevokedAt, now));
            }

            await scope.CommitIfOwnedAsync();
            return true;
        }

        private void ValidateOptions()
        {
            if (string.IsNullOrWhiteSpace(_options.Key) || _options.Key.Length < 32)
            {
                throw new InvalidOperationException(
                    "Jwt:Key is not configured or is too short (minimum 32 characters). Configure it via dotnet user-secrets.");
            }

            if (_options.AccessTokenMinutes <= 0)
                throw new InvalidOperationException("Jwt:AccessTokenMinutes must be greater than zero.");

            if (_options.RefreshTokenDays <= 0)
                throw new InvalidOperationException("Jwt:RefreshTokenDays must be greater than zero.");
        }

        private (string Token, DateTime ExpiresAt, int ExpiresInSeconds) GenerateAccessToken(
            User user,
            IList<string> roles,
            DateTime now)
        {
            var expiresAt = now.AddMinutes(_options.AccessTokenMinutes);
            var expiresInSeconds = (int)TimeSpan.FromMinutes(_options.AccessTokenMinutes).TotalSeconds;
            var stampHash = SecurityStampFingerprint.Create(user.Id, user.SecurityStamp!);

            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new(ClaimTypes.Name, user.Name ?? user.UserName ?? string.Empty),
                new(ClaimTypes.Email, user.Email ?? string.Empty),
                new(CustomClaim.FullName, user.Name ?? string.Empty),
                new(CustomClaim.SecurityStampHash, stampHash),
                new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
            };

            foreach (var role in roles)
            {
                claims.Add(new Claim(ClaimTypes.Role, role));
            }

            var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.Key));
            var credentials = new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256);

            var token = new JwtSecurityToken(
                issuer: _options.Issuer,
                audience: _options.Audience,
                claims: claims,
                notBefore: now,
                expires: expiresAt,
                signingCredentials: credentials);

            var encoded = new JwtSecurityTokenHandler().WriteToken(token);
            return (encoded, expiresAt, expiresInSeconds);
        }

        private static (string RawToken, string TokenHash) GenerateRefreshToken()
        {
            var bytes = RandomNumberGenerator.GetBytes(64);
            var rawToken = Base64UrlEncoder.Encode(bytes);
            return (rawToken, HashToken(rawToken));
        }

        private static string HashToken(string rawToken)
        {
            var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(rawToken));
            return Convert.ToHexString(hashBytes);
        }

        private static AuthResponseDto BuildAuthResponse(
            User user,
            IList<string> roles,
            string accessToken,
            string refreshToken,
            int expiresInSeconds,
            DateTime expiresAt)
        {
            return new AuthResponseDto
            {
                AccessToken = accessToken,
                RefreshToken = refreshToken,
                ExpiresIn = expiresInSeconds,
                ExpiresAt = expiresAt,
                User = new ApiUserSummaryDto
                {
                    Id = user.Id,
                    Name = user.Name ?? string.Empty,
                    Email = user.Email,
                    UserName = user.UserName,
                    ProfilePictureUrl = ApiUrlHelper.NormalizeRelativePath(user.ProfilePictureUrl),
                    Bio = user.Bio,
                    Roles = roles.ToList()
                }
            };
        }
    }
}
