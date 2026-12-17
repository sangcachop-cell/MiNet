using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Helpers;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Helpers.Enums;
using MiNet.Data.Helpers.Options;
using MiNet.Data.Models;

namespace MiNet.Data.Services;

public sealed class AccountSecurityService : IAccountSecurityService
{
    internal const string ProofProviderName = "MiNet.Account";
    private const string PasswordResetProofName = "Proof:PasswordReset";
    private const string EmailConfirmationProofName = "Proof:EmailConfirmation";
    private const string SetPasswordProofName = "Proof:SetPassword";
    private const string ReauthPrefix = "Reauth:";

    private sealed record PendingProofEnvelope(
        string TokenHash,
        string StampHash,
        string NormalizedEmail,
        DateTime ExpiresAt);

    private readonly AppDbContext _db;
    private readonly UserManager<User> _userManager;
    private readonly IJwtTokenService _jwtTokenService;
    private readonly IAccountConnectionRegistry _connectionRegistry;
    private readonly IChatService _chatService;
    private readonly IFilesService _filesService;
    private readonly IAccountEmailSender _emailSender;
    private readonly AccountRecoveryOptions _recoveryOptions;
    private readonly ILogger<AccountSecurityService> _logger;

    public AccountSecurityService(
        AppDbContext db,
        UserManager<User> userManager,
        IJwtTokenService jwtTokenService,
        IAccountConnectionRegistry connectionRegistry,
        IChatService chatService,
        IFilesService filesService,
        IAccountEmailSender emailSender,
        IOptions<AccountRecoveryOptions> recoveryOptions,
        ILogger<AccountSecurityService> logger)
    {
        _db = db;
        _userManager = userManager;
        _jwtTokenService = jwtTokenService;
        _connectionRegistry = connectionRegistry;
        _chatService = chatService;
        _filesService = filesService;
        _emailSender = emailSender;
        _recoveryOptions = recoveryOptions.Value;
        _logger = logger;
    }

    public async Task<AuthResponseDto> LoginAsync(LoginRequestDto request)
    {
        var email = (request.Email ?? string.Empty).Trim();
        var normalizedEmail = _userManager.NormalizeEmail(email);
        if (string.IsNullOrEmpty(normalizedEmail))
            throw new AccountSecurityException(401, "Unauthorized", "Incorrect email or password.");

        var candidateId = await _db.Users.AsNoTracking()
            .Where(u => u.NormalizedEmail == normalizedEmail)
            .Select(u => (int?)u.Id)
            .FirstOrDefaultAsync();

        if (!candidateId.HasValue)
            throw new AccountSecurityException(401, "Unauthorized", "Incorrect email or password.");

        await using var scope = await AccountSecurityTransaction.BeginOrJoinAccountLockAsync(_db, candidateId.Value);
        var user = await AccountSecurityTransaction.ReloadLockedUserAsync(_db, candidateId.Value);
        if (user == null || !string.Equals(user.NormalizedEmail, normalizedEmail, StringComparison.Ordinal))
            throw new AccountSecurityException(401, "Unauthorized", "Incorrect email or password.");

        if (user.IsDeleted)
            throw new AccountSecurityException(403, "Account Suspended", "Your account has been suspended. Please contact support for assistance.");

        if (await _userManager.IsLockedOutAsync(user))
            throw CreateLockoutException(await _userManager.GetLockoutEndDateAsync(user));

        var (succeeded, isLockedOut) = await VerifyPasswordWithLockoutAsync(_userManager, user, request.Password);
        if (!succeeded)
        {
            // Persist failed access count / lockout before rejecting.
            await scope.CommitIfOwnedAsync();

            if (isLockedOut)
            {
                throw new AccountSecurityException(
                    423,
                    "Account Temporarily Locked",
                    "Your account has been temporarily locked due to multiple failed login attempts.");
            }

            throw new AccountSecurityException(401, "Unauthorized", "Incorrect email or password.");
        }

        var existingClaims = await _userManager.GetClaimsAsync(user);
        if (!existingClaims.Any(c => c.Type == CustomClaim.FullName))
            await _userManager.AddClaimAsync(user, new Claim(CustomClaim.FullName, user.Name ?? string.Empty));

        if (string.IsNullOrWhiteSpace(user.SecurityStamp))
            EnsureSucceeded(await _userManager.UpdateSecurityStampAsync(user));

        var stampHash = SecurityStampFingerprint.Create(user.Id, user.SecurityStamp!);
        var response = await _jwtTokenService.IssueTokensAsync(user.Id, stampHash)
            ?? throw new AccountSecurityException(401, "Unauthorized", "Unable to issue session tokens.");

        await scope.CommitIfOwnedAsync();
        return response;
    }

    public async Task<AuthResponseDto> RegisterAsync(RegisterRequestDto request)
    {
        var email = (request.Email ?? string.Empty).Trim();
        var normalizedEmail = _userManager.NormalizeEmail(email) ?? email.ToUpperInvariant();

        await using var scope = await AccountSecurityTransaction.BeginOrJoinAsync(_db);
        await AccountSecurityTransaction.LockEmailAsync(_db, normalizedEmail);

        if (await _db.Users.AsNoTracking().AnyAsync(u => u.NormalizedEmail == normalizedEmail))
            throw new AccountSecurityException(409, "Conflict", "Email already exists.");

        var newUser = new User
        {
            Name = $"{request.FirstName.Trim()} {request.LastName.Trim()}",
            Email = email,
            UserName = email
        };

        var createResult = await _userManager.CreateAsync(newUser, request.Password);
        if (!createResult.Succeeded)
        {
            if (createResult.Errors.Any(e => e.Code is "DuplicateEmail" or "DuplicateUserName"))
                throw new AccountSecurityException(409, "Conflict", "Email already exists.");

            var detail = string.Join(" ", createResult.Errors.Select(e => e.Description));
            throw new AccountSecurityException(400, "Registration Failed", detail);
        }

        var addRoleResult = await _userManager.AddToRoleAsync(newUser, AppRoles.User);
        if (!addRoleResult.Succeeded)
        {
            var detail = string.Join(" ", addRoleResult.Errors.Select(e => e.Description));
            throw new AccountSecurityException(500, "Registration Failed", detail);
        }

        var addClaimResult = await _userManager.AddClaimAsync(newUser, new Claim(CustomClaim.FullName, newUser.Name));
        if (!addClaimResult.Succeeded)
        {
            var detail = string.Join(" ", addClaimResult.Errors.Select(e => e.Description));
            throw new AccountSecurityException(500, "Registration Failed", detail);
        }

        var stampHash = SecurityStampFingerprint.Create(newUser.Id, newUser.SecurityStamp!);
        var response = await _jwtTokenService.IssueTokensAsync(newUser.Id, stampHash)
            ?? throw new AccountSecurityException(500, "Registration Failed", "Unable to issue session tokens.");

        await scope.CommitIfOwnedAsync();
        return response;
    }

    public async Task LogoutAllAsync(int userId, string authenticatedStampHash)
    {
        if (string.IsNullOrWhiteSpace(authenticatedStampHash))
            throw new AccountSecurityException(401, "Unauthorized", "Invalid user token.");

        await using (var scope = await AccountSecurityTransaction.BeginOrJoinAccountLockAsync(_db, userId))
        {
            var user = await AccountSecurityTransaction.ReloadLockedUserAsync(_db, userId);
            ValidateLockedActiveUser(user, authenticatedStampHash);

            EnsureSucceeded(await _userManager.UpdateSecurityStampAsync(user!));
            await RevokeRefreshAndPendingProofsAsync(userId, purgeDevices: true);
            await scope.CommitIfOwnedAsync();
        }

        _connectionRegistry.AbortUserConnections(userId);
    }

    public async Task DeleteAccountAsync(int userId, string authenticatedStampHash, DeleteAccountRequestDto request)
    {
        if (string.IsNullOrWhiteSpace(authenticatedStampHash))
            throw new AccountSecurityException(401, "Unauthorized", "Invalid user token.");
        if (request?.Reauthentication == null)
            throw new AccountSecurityException(400, "Invalid Request", "Reauthentication proof is required.");

        List<(string Path, ImageFileType? ImageType, string? SubFolder)> mediaAssets = new();

        await using (var scope = await AccountSecurityTransaction.BeginOrJoinAccountLockAsync(_db, userId))
        {
            var user = await AccountSecurityTransaction.ReloadLockedUserAsync(_db, userId);
            ValidateLockedActiveUser(user, authenticatedStampHash);

            await VerifyReauthenticationUnderLockAsync(
                _db,
                _userManager,
                user!,
                authenticatedStampHash,
                MobileOAuthPurposes.ReauthenticateDeleteAccount,
                request.Reauthentication,
                scope);

            if (!string.IsNullOrWhiteSpace(user!.ProfilePictureUrl))
                mediaAssets.Add((user.ProfilePictureUrl, ImageFileType.ProfilePicture, null));

            var ownedPosts = await _db.Posts.Where(p => p.UserId == userId).ToListAsync();
            var ownedPostIds = ownedPosts.Select(p => p.Id).ToList();
            foreach (var post in ownedPosts)
            {
                if (!string.IsNullOrWhiteSpace(post.ImageUrl))
                    mediaAssets.Add((post.ImageUrl, ImageFileType.PostImage, null));
                post.IsDeleted = true;
                post.Content = string.Empty;
                post.ImageUrl = null;
                post.Language = null;
            }

            if (ownedPostIds.Count > 0)
            {
                await _db.PostRepoShares
                    .Where(s => ownedPostIds.Contains(s.PostId))
                    .ExecuteDeleteAsync();
            }

            var ownedStories = await _db.Stories.Where(s => s.UserId == userId).ToListAsync();
            foreach (var story in ownedStories)
            {
                if (!string.IsNullOrWhiteSpace(story.ImageUrl))
                    mediaAssets.Add((story.ImageUrl, ImageFileType.StoryImage, null));
                story.IsDeleted = true;
                story.ImageUrl = null;
            }

            var ownedMessages = await _db.Messages
                .Where(m => m.SenderId == userId && m.Type != MessageType.CallLog)
                .ToListAsync();
            foreach (var msg in ownedMessages)
            {
                if (!string.IsNullOrWhiteSpace(msg.FileUrl))
                    mediaAssets.Add((msg.FileUrl, null, "attachments/chat"));
                msg.IsDeleted = true;
                msg.Content = string.Empty;
                msg.FileUrl = null;
            }

            await _db.Comments.Where(c => c.UserId == userId).ExecuteDeleteAsync();
            await _db.Likes.Where(l => l.UserId == userId).ExecuteDeleteAsync();
            await _db.Favorites.Where(f => f.UserId == userId).ExecuteDeleteAsync();
            await _db.Notifications.Where(n => n.UserId == userId).ExecuteDeleteAsync();
            await _db.UserLanguages.Where(ul => ul.UserId == userId).ExecuteDeleteAsync();
            await _db.RepoBookmarks.Where(rb => rb.UserId == userId).ExecuteDeleteAsync();
            await _db.UserLogins.Where(ul => ul.UserId == userId).ExecuteDeleteAsync();
            await _db.UserTokens.Where(ut => ut.UserId == userId).ExecuteDeleteAsync();
            await _db.UserClaims.Where(uc => uc.UserId == userId).ExecuteDeleteAsync();
            await _db.UserRoles.Where(ur => ur.UserId == userId).ExecuteDeleteAsync();
            await _db.DeviceTokens.Where(dt => dt.UserId == userId).ExecuteDeleteAsync();
            await _db.RefreshTokens.Where(rt => rt.UserId == userId && rt.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(rt => rt.RevokedAt, DateTime.Now));

            // Rotate security stamp while the user still has valid Identity state, then anonymize row.
            EnsureSucceeded(await _userManager.UpdateSecurityStampAsync(user));

            var anonSuffix = Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();
            var anonUserName = $"deleted-{userId}-{anonSuffix}";
            user.IsDeleted = true;
            user.Name = "User unavailable";
            user.Bio = null;
            user.ProfilePictureUrl = null;
            user.GitHubLogin = null;
            user.GitHubId = null;
            user.GitHubSyncedAt = null;
            user.Email = null;
            user.NormalizedEmail = null;
            user.PhoneNumber = null;
            user.EmailConfirmed = false;
            user.PhoneNumberConfirmed = false;
            user.PasswordHash = null;
            user.TwoFactorEnabled = false;
            user.AccessFailedCount = 0;
            user.UserName = anonUserName;
            user.NormalizedUserName = _userManager.NormalizeName(anonUserName);
            user.ConcurrencyStamp = Guid.NewGuid().ToString();

            _db.Users.Update(user);
            await _db.SaveChangesAsync();
            await scope.CommitIfOwnedAsync();
        }

        _connectionRegistry.AbortUserConnections(userId);
        await _chatService.RefreshAccountChatStateAsync(userId);
        await DeleteOwnedMediaBestEffortAsync(mediaAssets);
    }

    public async Task RequestPasswordResetAsync(ForgotPasswordRequestDto request)
    {
        if (!_emailSender.IsConfigured)
            throw new AccountSecurityException(503, "Service Unavailable", "Account email delivery is currently unavailable.");

        var email = (request.Email ?? string.Empty).Trim();
        var normalizedEmail = _userManager.NormalizeEmail(email);
        if (string.IsNullOrEmpty(normalizedEmail))
            return;

        var candidateId = await _db.Users.AsNoTracking()
            .Where(u => u.NormalizedEmail == normalizedEmail)
            .Select(u => (int?)u.Id)
            .FirstOrDefaultAsync();
        if (!candidateId.HasValue)
            return;

        string? encodedToken = null;
        string? recipient = null;
        await using (var scope = await AccountSecurityTransaction.BeginOrJoinAccountLockAsync(_db, candidateId.Value))
        {
            var user = await AccountSecurityTransaction.ReloadLockedUserAsync(_db, candidateId.Value);
            if (user == null || user.IsDeleted || await _userManager.IsLockedOutAsync(user) ||
                !user.EmailConfirmed || string.IsNullOrWhiteSpace(user.Email) ||
                !await _userManager.HasPasswordAsync(user))
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(user.SecurityStamp))
                EnsureSucceeded(await _userManager.UpdateSecurityStampAsync(user));

            var rawToken = await _userManager.GeneratePasswordResetTokenAsync(user);
            encodedToken = Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(rawToken));
            var ttl = TimeSpan.FromMinutes(Math.Clamp(_recoveryOptions.PasswordResetMinutes, 5, 120));
            await SavePendingProofAsync(user, PasswordResetProofName, rawToken, ttl);
            recipient = user.Email;
            await scope.CommitIfOwnedAsync();
        }

        if (encodedToken != null && recipient != null)
        {
            var actionUrl = BuildActionUrl(
                "/Authentication/ResetPassword",
                $"email={Uri.EscapeDataString(recipient)}&token={Uri.EscapeDataString(encodedToken)}");
            await _emailSender.SendAsync(new AccountEmailMessage(
                recipient,
                "MiNet password reset",
                $"Use this reset token to set a new password: {encodedToken}" + (actionUrl != null ? $"\nLink: {actionUrl}" : string.Empty),
                "PasswordReset",
                actionUrl,
                encodedToken,
                candidateId.Value));
        }
    }

    public async Task ResetPasswordAsync(ResetPasswordRequestDto request)
    {
        if (request.NewPassword != request.ConfirmPassword)
            throw new AccountSecurityException(400, "Invalid Request", "The passwords do not match.");

        var email = (request.Email ?? string.Empty).Trim();
        var normalizedEmail = _userManager.NormalizeEmail(email);
        if (string.IsNullOrEmpty(normalizedEmail))
            throw new AccountSecurityException(400, "Invalid Token", "The password reset token is invalid or has expired.");

        var rawToken = DecodeTokenOrThrow(request.Token, "The password reset token is invalid or has expired.");

        var candidateId = await _db.Users.AsNoTracking()
            .Where(u => u.NormalizedEmail == normalizedEmail)
            .Select(u => (int?)u.Id)
            .FirstOrDefaultAsync();
        if (!candidateId.HasValue)
            throw new AccountSecurityException(400, "Invalid Token", "The password reset token is invalid or has expired.");

        await using (var scope = await AccountSecurityTransaction.BeginOrJoinAccountLockAsync(_db, candidateId.Value))
        {
            var user = await AccountSecurityTransaction.ReloadLockedUserAsync(_db, candidateId.Value);
            if (user == null || user.IsDeleted || await _userManager.IsLockedOutAsync(user) ||
                !user.EmailConfirmed || !await _userManager.HasPasswordAsync(user))
            {
                throw new AccountSecurityException(400, "Invalid Token", "The password reset token is invalid or has expired.");
            }

            if (!await ValidateAndConsumePendingProofAsync(user, PasswordResetProofName, rawToken))
                throw new AccountSecurityException(400, "Invalid Token", "The password reset token is invalid or has expired.");

            var previousStamp = user.SecurityStamp;
            var resetResult = await _userManager.ResetPasswordAsync(user, rawToken, request.NewPassword);
            if (!resetResult.Succeeded)
            {
                var detail = string.Join(" ", resetResult.Errors.Select(e => e.Description));
                throw new AccountSecurityException(400, "Reset Password Failed", detail);
            }

            if (string.Equals(previousStamp, user.SecurityStamp, StringComparison.Ordinal))
                EnsureSucceeded(await _userManager.UpdateSecurityStampAsync(user));

            await RevokeRefreshAndPendingProofsAsync(user.Id, purgeDevices: false);
            await scope.CommitIfOwnedAsync();
        }

        _connectionRegistry.AbortUserConnections(candidateId.Value);
    }

    public async Task RequestEmailConfirmationAsync(RequestEmailConfirmationRequestDto request)
    {
        if (!_emailSender.IsConfigured)
            throw new AccountSecurityException(503, "Service Unavailable", "Account email delivery is currently unavailable.");

        var email = (request.Email ?? string.Empty).Trim();
        var normalizedEmail = _userManager.NormalizeEmail(email);
        if (string.IsNullOrEmpty(normalizedEmail))
            return;

        var candidateId = await _db.Users.AsNoTracking()
            .Where(u => u.NormalizedEmail == normalizedEmail)
            .Select(u => (int?)u.Id)
            .FirstOrDefaultAsync();
        if (!candidateId.HasValue)
            return;

        string? encodedToken = null;
        string? recipient = null;
        await using (var scope = await AccountSecurityTransaction.BeginOrJoinAccountLockAsync(_db, candidateId.Value))
        {
            var user = await AccountSecurityTransaction.ReloadLockedUserAsync(_db, candidateId.Value);
            if (user == null || user.IsDeleted || await _userManager.IsLockedOutAsync(user) ||
                user.EmailConfirmed || string.IsNullOrWhiteSpace(user.Email))
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(user.SecurityStamp))
                EnsureSucceeded(await _userManager.UpdateSecurityStampAsync(user));

            var rawToken = await _userManager.GenerateEmailConfirmationTokenAsync(user);
            encodedToken = Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(rawToken));
            var ttl = TimeSpan.FromHours(Math.Clamp(_recoveryOptions.EmailConfirmationHours, 1, 72));
            await SavePendingProofAsync(user, EmailConfirmationProofName, rawToken, ttl);
            recipient = user.Email;
            await scope.CommitIfOwnedAsync();
        }

        if (encodedToken != null && recipient != null)
        {
            var actionUrl = BuildActionUrl("/Authentication/ConfirmEmail", $"userId={candidateId.Value}&token={Uri.EscapeDataString(encodedToken)}");
            await _emailSender.SendAsync(new AccountEmailMessage(
                recipient,
                "Confirm your MiNet email",
                $"Use this confirmation token: {encodedToken}" + (actionUrl != null ? $"\nLink: {actionUrl}" : string.Empty),
                "EmailConfirmation",
                actionUrl,
                encodedToken,
                candidateId.Value));
        }
    }

    public async Task ConfirmEmailAsync(ConfirmEmailRequestDto request)
    {
        var rawToken = DecodeTokenOrThrow(request.Token, "The email confirmation token is invalid or has expired.");

        await using var scope = await AccountSecurityTransaction.BeginOrJoinAccountLockAsync(_db, request.UserId);
        var user = await AccountSecurityTransaction.ReloadLockedUserAsync(_db, request.UserId);
        if (user == null || user.IsDeleted || await _userManager.IsLockedOutAsync(user) || user.EmailConfirmed)
            throw new AccountSecurityException(400, "Invalid Token", "The email confirmation token is invalid or has expired.");

        if (!await ValidateAndConsumePendingProofAsync(user, EmailConfirmationProofName, rawToken))
            throw new AccountSecurityException(400, "Invalid Token", "The email confirmation token is invalid or has expired.");

        var confirmResult = await _userManager.ConfirmEmailAsync(user, rawToken);
        if (!confirmResult.Succeeded)
            throw new AccountSecurityException(400, "Invalid Token", "The email confirmation token is invalid or has expired.");

        await scope.CommitIfOwnedAsync();
    }

    public async Task RequestSetPasswordAsync(int userId, string authenticatedStampHash)
    {
        if (string.IsNullOrWhiteSpace(authenticatedStampHash))
            throw new AccountSecurityException(401, "Unauthorized", "Invalid user token.");
        if (!_emailSender.IsConfigured)
            throw new AccountSecurityException(503, "Service Unavailable", "Account email delivery is currently unavailable.");

        string encodedToken;
        string recipient;
        await using (var scope = await AccountSecurityTransaction.BeginOrJoinAccountLockAsync(_db, userId))
        {
            var user = await AccountSecurityTransaction.ReloadLockedUserAsync(_db, userId);
            ValidateLockedActiveUser(user, authenticatedStampHash);

            if (await _userManager.HasPasswordAsync(user!))
                throw new AccountSecurityException(409, "Conflict", "This account already has a password.");
            if (!user!.EmailConfirmed || string.IsNullOrWhiteSpace(user.Email))
                throw new AccountSecurityException(403, "Email Verification Required", "Verify your email address before setting a password.");

            var purpose = BuildSetPasswordPurpose(user);
            var rawToken = await _userManager.GenerateUserTokenAsync(user, AccountTokenProviderNames.SetPassword, purpose);
            encodedToken = Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(rawToken));
            var ttl = TimeSpan.FromMinutes(Math.Clamp(_recoveryOptions.SetPasswordMinutes, 5, 60));
            await SavePendingProofAsync(user, SetPasswordProofName, rawToken, ttl);
            recipient = user.Email;
            await scope.CommitIfOwnedAsync();
        }

        var actionUrl = BuildActionUrl("/Settings/Index", $"tab=Security&token={Uri.EscapeDataString(encodedToken)}");
        await _emailSender.SendAsync(new AccountEmailMessage(
            recipient,
            "Set a MiNet password",
            $"Use this verification token to set your password: {encodedToken}" + (actionUrl != null ? $"\nLink: {actionUrl}" : string.Empty),
            "SetPassword",
            actionUrl,
            encodedToken,
            userId));
    }

    public async Task SetPasswordAsync(int userId, string authenticatedStampHash, SetPasswordRequestDto request)
    {
        if (string.IsNullOrWhiteSpace(authenticatedStampHash))
            throw new AccountSecurityException(401, "Unauthorized", "Invalid user token.");
        if (request.NewPassword != request.ConfirmPassword)
            throw new AccountSecurityException(400, "Invalid Request", "The passwords do not match.");

        var rawToken = DecodeTokenOrThrow(request.Token, "The password setup token is invalid or has expired.");

        await using (var scope = await AccountSecurityTransaction.BeginOrJoinAccountLockAsync(_db, userId))
        {
            var user = await AccountSecurityTransaction.ReloadLockedUserAsync(_db, userId);
            ValidateLockedActiveUser(user, authenticatedStampHash);

            if (await _userManager.HasPasswordAsync(user!))
                throw new AccountSecurityException(409, "Conflict", "This account already has a password.");
            if (!user!.EmailConfirmed || string.IsNullOrWhiteSpace(user.Email))
                throw new AccountSecurityException(403, "Email Verification Required", "Verify your email address before setting a password.");

            if (!await ValidateAndConsumePendingProofAsync(user, SetPasswordProofName, rawToken))
                throw new AccountSecurityException(400, "Invalid Token", "The password setup token is invalid or has expired.");

            var purpose = BuildSetPasswordPurpose(user);
            var validToken = await _userManager.VerifyUserTokenAsync(user, AccountTokenProviderNames.SetPassword, purpose, rawToken);
            if (!validToken)
                throw new AccountSecurityException(400, "Invalid Token", "The password setup token is invalid or has expired.");

            var previousStamp = user.SecurityStamp;
            var addPassword = await _userManager.AddPasswordAsync(user, request.NewPassword);
            if (!addPassword.Succeeded)
            {
                var detail = string.Join(" ", addPassword.Errors.Select(e => e.Description));
                throw new AccountSecurityException(400, "Set Password Failed", detail);
            }

            if (string.Equals(previousStamp, user.SecurityStamp, StringComparison.Ordinal))
                EnsureSucceeded(await _userManager.UpdateSecurityStampAsync(user));

            await RevokeRefreshAndPendingProofsAsync(userId, purgeDevices: false);
            await scope.CommitIfOwnedAsync();
        }

        _connectionRegistry.AbortUserConnections(userId);
    }

    internal static async Task VerifyReauthenticationUnderLockAsync(
        AppDbContext db,
        UserManager<User> userManager,
        User user,
        string authenticatedStampHash,
        string expectedPurpose,
        ReauthenticationRequestDto reauth,
        AccountSecurityTransaction.Scope scope)
    {
        var hasPassword = !string.IsNullOrEmpty(reauth.CurrentPassword);
        var hasCode = !string.IsNullOrEmpty(reauth.ReauthenticationCode);
        if (hasPassword == hasCode)
        {
            throw new AccountSecurityException(
                400,
                "Invalid Reauthentication",
                "Provide either your current password or a valid reauthentication code.");
        }

        if (hasPassword)
        {
            if (!await userManager.HasPasswordAsync(user))
                throw new AccountSecurityException(400, "Invalid Reauthentication", "This account does not have a password; use external reauthentication.");

            var (succeeded, isLockedOut) = await VerifyPasswordWithLockoutAsync(userManager, user, reauth.CurrentPassword!);
            if (!succeeded)
            {
                await scope.CommitIfOwnedAsync();
                if (isLockedOut)
                    throw new AccountSecurityException(423, "Account Temporarily Locked", "Your account has been temporarily locked due to multiple failed attempts.");
                throw new AccountSecurityException(403, "Invalid Reauthentication", "Incorrect current password.");
            }
            return;
        }

        var tokenName = ReauthPrefix + expectedPurpose;
        var row = await db.UserTokens
            .SingleOrDefaultAsync(t => t.UserId == user.Id && t.LoginProvider == ProofProviderName && t.Name == tokenName);
        if (row == null || string.IsNullOrWhiteSpace(row.Value))
            throw new AccountSecurityException(403, "Invalid Reauthentication", "Reauthentication proof is invalid or has expired.");

        db.UserTokens.Remove(row);
        await db.SaveChangesAsync();

        PendingProofEnvelope? envelope;
        try
        {
            envelope = JsonSerializer.Deserialize<PendingProofEnvelope>(row.Value);
        }
        catch
        {
            envelope = null;
        }

        var rawCodeHash = AccountSecurityTransaction.Sha256Hex(reauth.ReauthenticationCode!.Trim());
        if (envelope == null ||
            DateTime.Now >= envelope.ExpiresAt ||
            !string.Equals(envelope.StampHash, authenticatedStampHash, StringComparison.Ordinal) ||
            !FixedTimeHexEquals(envelope.TokenHash, rawCodeHash))
        {
            await scope.CommitIfOwnedAsync();
            throw new AccountSecurityException(403, "Invalid Reauthentication", "Reauthentication proof is invalid or has expired.");
        }
    }

    internal static async Task<DateTime> StoreReauthenticationCodeUnderLockAsync(
        AppDbContext db,
        User user,
        string stampHash,
        string purpose,
        string rawCode,
        int reauthMinutes)
    {
        var ttl = TimeSpan.FromMinutes(Math.Clamp(reauthMinutes, 1, 15));
        var expiresAt = DateTime.Now.Add(ttl);
        await SavePendingProofAsync(db, user, ReauthPrefix + purpose, rawCode, ttl, stampHash);
        return expiresAt;
    }

    private Task SavePendingProofAsync(
        User user,
        string name,
        string rawToken,
        TimeSpan ttl,
        string? explicitStampHash = null) =>
        SavePendingProofAsync(_db, user, name, rawToken, ttl, explicitStampHash);

    private static async Task SavePendingProofAsync(
        AppDbContext db,
        User user,
        string name,
        string rawToken,
        TimeSpan ttl,
        string? explicitStampHash = null)
    {
        var stampHash = explicitStampHash ?? SecurityStampFingerprint.Create(user.Id, user.SecurityStamp!);
        var envelope = new PendingProofEnvelope(
            AccountSecurityTransaction.Sha256Hex(rawToken),
            stampHash,
            user.NormalizedEmail ?? string.Empty,
            DateTime.Now.Add(ttl));

        var serialized = JsonSerializer.Serialize(envelope);
        var existing = await db.UserTokens
            .SingleOrDefaultAsync(t => t.UserId == user.Id && t.LoginProvider == ProofProviderName && t.Name == name);
        if (existing == null)
        {
            await db.UserTokens.AddAsync(new IdentityUserToken<int>
            {
                UserId = user.Id,
                LoginProvider = ProofProviderName,
                Name = name,
                Value = serialized
            });
        }
        else
        {
            existing.Value = serialized;
        }

        await db.SaveChangesAsync();
    }

    private async Task<bool> ValidateAndConsumePendingProofAsync(User user, string name, string rawToken)
    {
        var row = await _db.UserTokens
            .SingleOrDefaultAsync(t => t.UserId == user.Id && t.LoginProvider == ProofProviderName && t.Name == name);
        if (row == null || string.IsNullOrWhiteSpace(row.Value))
            return false;

        PendingProofEnvelope? envelope;
        try
        {
            envelope = JsonSerializer.Deserialize<PendingProofEnvelope>(row.Value);
        }
        catch
        {
            envelope = null;
        }

        var tokenHash = AccountSecurityTransaction.Sha256Hex(rawToken);
        var currentStampHash = SecurityStampFingerprint.Create(user.Id, user.SecurityStamp!);
        if (envelope == null ||
            DateTime.Now >= envelope.ExpiresAt ||
            !string.Equals(envelope.StampHash, currentStampHash, StringComparison.Ordinal) ||
            !string.Equals(envelope.NormalizedEmail, user.NormalizedEmail ?? string.Empty, StringComparison.Ordinal) ||
            !FixedTimeHexEquals(envelope.TokenHash, tokenHash))
        {
            return false;
        }

        _db.UserTokens.Remove(row);
        await _db.SaveChangesAsync();
        return true;
    }

    private async Task RevokeRefreshAndPendingProofsAsync(int userId, bool purgeDevices)
    {
        var now = DateTime.Now;
        await _db.RefreshTokens
            .Where(rt => rt.UserId == userId && rt.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(rt => rt.RevokedAt, now));

        await _db.UserTokens
            .Where(ut => ut.UserId == userId && ut.LoginProvider == ProofProviderName)
            .ExecuteDeleteAsync();

        if (purgeDevices)
        {
            await _db.DeviceTokens
                .Where(dt => dt.UserId == userId)
                .ExecuteDeleteAsync();
        }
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
                _logger.LogWarning(ex, "Skipped or failed physical cleanup for deleted account media asset.");
            }
        }
    }

    private string? BuildActionUrl(string relativePath, string query)
    {
        if (string.IsNullOrWhiteSpace(_recoveryOptions.PublicBaseUrl) ||
            !Uri.TryCreate(_recoveryOptions.PublicBaseUrl.Trim(), UriKind.Absolute, out var baseUri) ||
            !string.Equals(baseUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var normalizedBase = _recoveryOptions.PublicBaseUrl.Trim().TrimEnd('/') + "/";
        if (!Uri.TryCreate(normalizedBase, UriKind.Absolute, out var normalizedUri))
            return null;

        var combined = new Uri(normalizedUri, relativePath.TrimStart('/'));
        return $"{combined}?{query}";
    }

    private static string BuildSetPasswordPurpose(User user) =>
        $"SetPassword:v1:{user.NormalizedEmail ?? string.Empty}";

    private static string DecodeTokenOrThrow(string encodedToken, string errorMessage)
    {
        if (string.IsNullOrWhiteSpace(encodedToken))
            throw new AccountSecurityException(400, "Invalid Token", errorMessage);

        try
        {
            var bytes = Base64UrlEncoder.DecodeBytes(encodedToken.Trim());
            var raw = Encoding.UTF8.GetString(bytes);
            if (string.IsNullOrEmpty(raw))
                throw new AccountSecurityException(400, "Invalid Token", errorMessage);
            return raw;
        }
        catch (AccountSecurityException)
        {
            throw;
        }
        catch
        {
            throw new AccountSecurityException(400, "Invalid Token", errorMessage);
        }
    }

    private static void ValidateLockedActiveUser(User? user, string expectedStampHash)
    {
        if (user == null || user.IsDeleted)
            throw new AccountSecurityException(401, "Unauthorized", "User account was not found.");

        var now = DateTimeOffset.UtcNow;
        if (user.LockoutEnabled && user.LockoutEnd.HasValue && user.LockoutEnd > now)
            throw new AccountSecurityException(403, "Account Locked", "Your account is currently locked.");

        if (string.IsNullOrWhiteSpace(user.SecurityStamp) ||
            !SecurityStampFingerprint.Matches(user.Id, user.SecurityStamp, expectedStampHash))
            throw new AccountSecurityException(401, "Unauthorized", "Your session has expired or been revoked.");
    }

    private static AccountSecurityException CreateLockoutException(DateTimeOffset? lockoutEnd)
    {
        if (lockoutEnd.HasValue && (lockoutEnd.Value - DateTimeOffset.UtcNow).TotalDays > 365)
        {
            return new AccountSecurityException(
                403,
                "Account Locked",
                "Your account has been locked by an administrator. Please contact support for assistance.");
        }

        return new AccountSecurityException(
            423,
            "Account Temporarily Locked",
            "Your account has been temporarily locked due to multiple failed login attempts.");
    }

    private static bool FixedTimeHexEquals(string left, string right)
    {
        var leftBytes = Encoding.ASCII.GetBytes(left);
        var rightBytes = Encoding.ASCII.GetBytes(right);
        return leftBytes.Length == rightBytes.Length &&
               CryptographicOperations.FixedTimeEquals(leftBytes, rightBytes);
    }

    internal static async Task<(bool Succeeded, bool IsLockedOut)> VerifyPasswordWithLockoutAsync(
        UserManager<User> userManager,
        User user,
        string password)
    {
        if (await userManager.CheckPasswordAsync(user, password))
        {
            if (await userManager.GetAccessFailedCountAsync(user) > 0)
                await userManager.ResetAccessFailedCountAsync(user);
            return (true, false);
        }

        if (userManager.SupportsUserLockout && await userManager.GetLockoutEnabledAsync(user))
        {
            await userManager.AccessFailedAsync(user);
            if (await userManager.IsLockedOutAsync(user))
                return (false, true);
        }

        return (false, false);
    }

    private static void EnsureSucceeded(IdentityResult result)
    {
        if (result.Succeeded)
            return;
        var detail = string.Join(" ", result.Errors.Select(e => e.Description));
        throw new AccountSecurityException(409, "Operation Failed", detail);
    }
}
