using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Helpers;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Helpers.Options;
using MiNet.Data.Models;

namespace MiNet.Data.Services;

public sealed class AccountOAuthService : IAccountOAuthService
{
    private const string GitHubProvider = "GitHub";
    private const string DefaultRedirectUri = "minet://auth/callback";

    private static readonly Regex StateRegex = new(
        @"\A[A-Za-z0-9._\-~]{22,256}\z",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private readonly AppDbContext _db;
    private readonly UserManager<User> _userManager;
    private readonly IUsableExternalSchemesProvider _schemeProvider;
    private readonly IMobileOAuthCodeStore _codeStore;
    private readonly IAccountOAuthIntentStore _intentStore;
    private readonly IAccountConnectionRegistry _connectionRegistry;
    private readonly MobileAuthOptions _mobileOptions;
    private readonly AccountRecoveryOptions _recoveryOptions;

    public AccountOAuthService(
        AppDbContext db,
        UserManager<User> userManager,
        IUsableExternalSchemesProvider schemeProvider,
        IMobileOAuthCodeStore codeStore,
        IAccountOAuthIntentStore intentStore,
        IAccountConnectionRegistry connectionRegistry,
        IOptions<MobileAuthOptions> mobileOptions,
        IOptions<AccountRecoveryOptions> recoveryOptions)
    {
        _db = db;
        _userManager = userManager;
        _schemeProvider = schemeProvider;
        _codeStore = codeStore;
        _intentStore = intentStore;
        _connectionRegistry = connectionRegistry;
        _mobileOptions = mobileOptions.Value;
        _recoveryOptions = recoveryOptions.Value;
    }

    public async Task<LoginMethodsApiDto> GetLoginMethodsAsync(int userId, string authenticatedStampHash)
    {
        await using var scope = await AccountSecurityTransaction.BeginOrJoinAccountLockAsync(_db, userId);
        var user = await AccountSecurityTransaction.ReloadLockedUserAsync(_db, userId);
        ValidateLockedActiveUser(user, authenticatedStampHash);

        var hasPassword = await _userManager.HasPasswordAsync(user!);
        var logins = await _userManager.GetLoginsAsync(user!);
        var usableSchemes = await GetUsableExternalSchemesAsync();

        var externalProviders = logins
            .Select(l => new LoginMethodProviderDto
            {
                Provider = l.LoginProvider,
                DisplayName = string.IsNullOrWhiteSpace(l.ProviderDisplayName) ? l.LoginProvider : l.ProviderDisplayName
            })
            .ToList();

        var hasGitHub = logins.Any(l => string.Equals(l.LoginProvider, GitHubProvider, StringComparison.OrdinalIgnoreCase));
        var hasOtherUsableProvider = logins.Any(l =>
            !string.Equals(l.LoginProvider, GitHubProvider, StringComparison.OrdinalIgnoreCase) &&
            usableSchemes.Contains(l.LoginProvider));

        return new LoginMethodsApiDto
        {
            HasPassword = hasPassword,
            EmailConfirmed = user!.EmailConfirmed,
            ExternalProviders = externalProviders,
            CanUnlinkGitHub = hasGitHub && (hasPassword || hasOtherUsableProvider)
        };
    }

    public async Task<StartAuthenticatedOAuthResponseDto> StartGitHubLinkAsync(
        int userId,
        string authenticatedStampHash,
        StartAuthenticatedOAuthRequestDto request,
        Func<string, string> buildBrowserStartUrl)
    {
        ValidateStartRequest(request, out var allowedRedirectUri);
        if (request.Reauthentication == null)
            throw new AccountSecurityException(400, "Invalid Reauthentication", "Reauthentication is required to link GitHub.");

        AccountOAuthIntent intent;
        string opaqueSecret;
        await using (var scope = await AccountSecurityTransaction.BeginOrJoinAccountLockAsync(_db, userId))
        {
            var user = await AccountSecurityTransaction.ReloadLockedUserAsync(_db, userId);
            ValidateLockedActiveUser(user, authenticatedStampHash);

            await AccountSecurityService.VerifyReauthenticationUnderLockAsync(
                _db, _userManager, user!, authenticatedStampHash,
                MobileOAuthPurposes.ReauthenticateLinkGitHub, request.Reauthentication, scope);

            var existingLogins = await _userManager.GetLoginsAsync(user!);
            if (existingLogins.Any(l => string.Equals(l.LoginProvider, GitHubProvider, StringComparison.OrdinalIgnoreCase)))
                throw new AccountSecurityException(409, "Conflict", "A GitHub login is already linked to this account.");

            (opaqueSecret, intent) = _intentStore.CreateIntent(
                userId,
                authenticatedStampHash,
                GitHubProvider,
                MobileOAuthPurposes.LinkGitHub,
                allowedRedirectUri,
                request.CodeChallenge.Trim(),
                request.State.Trim(),
                TimeSpan.FromMinutes(5));

            await scope.CommitIfOwnedAsync();
        }

        return new StartAuthenticatedOAuthResponseDto
        {
            AuthorizationUrl = buildBrowserStartUrl(opaqueSecret),
            ExpiresAt = intent.ExpiresAt
        };
    }

    public async Task CompleteGitHubLinkAsync(
        int userId,
        string authenticatedStampHash,
        CompleteAuthenticatedOAuthRequestDto request)
    {
        if (!_codeStore.TryConsumeCode(
                request.Code,
                request.RedirectUri,
                request.CodeVerifier,
                MobileOAuthPurposes.LinkGitHub,
                request.State,
                out var grant) || grant == null)
        {
            throw new AccountSecurityException(400, "Invalid OAuth Code", "The GitHub link code is invalid or has expired.");
        }

        if (grant.UserId != userId ||
            !string.Equals(grant.SecurityStampHash, authenticatedStampHash, StringComparison.Ordinal) ||
            !string.Equals(grant.LoginProvider, GitHubProvider, StringComparison.OrdinalIgnoreCase))
        {
            throw new AccountSecurityException(403, "Forbidden", "The GitHub link code does not belong to this active session.");
        }

        await using (var scope = await AccountSecurityTransaction.BeginOrJoinAsync(_db))
        {
            await AccountSecurityTransaction.LockProviderKeyAsync(_db, GitHubProvider, grant.ProviderKey);
            await AccountSecurityTransaction.LockAccountAsync(_db, userId);

            var user = await AccountSecurityTransaction.ReloadLockedUserAsync(_db, userId);
            ValidateLockedActiveUser(user, authenticatedStampHash);

            var existingOwner = await _userManager.FindByLoginAsync(GitHubProvider, grant.ProviderKey);
            if (existingOwner != null && existingOwner.Id != userId)
                throw new AccountSecurityException(409, "Conflict", "This GitHub account is already linked to another user.");

            var userLogins = await _userManager.GetLoginsAsync(user!);
            var existingGitHub = userLogins.FirstOrDefault(l =>
                string.Equals(l.LoginProvider, GitHubProvider, StringComparison.OrdinalIgnoreCase));
            if (existingGitHub != null)
            {
                if (string.Equals(existingGitHub.ProviderKey, grant.ProviderKey, StringComparison.Ordinal))
                    throw new AccountSecurityException(409, "Conflict", "This GitHub account is already linked.");
                throw new AccountSecurityException(409, "Conflict", "Another GitHub account is already linked to this profile.");
            }

            var addLogin = await _userManager.AddLoginAsync(
                user!,
                new UserLoginInfo(GitHubProvider, grant.ProviderKey, GitHubProvider));
            if (!addLogin.Succeeded)
                throw new AccountSecurityException(409, "Conflict", "Could not link GitHub login.");

            var stampResult = await _userManager.UpdateSecurityStampAsync(user!);
            if (!stampResult.Succeeded)
                throw new AccountSecurityException(409, "Conflict", "Could not update account security state.");

            await RevokeRefreshAndPendingProofsAsync(userId);
            await scope.CommitIfOwnedAsync();
        }

        _connectionRegistry.AbortUserConnections(userId);
    }

    public async Task UnlinkGitHubAsync(
        int userId,
        string authenticatedStampHash,
        ReauthenticationRequestDto request)
    {
        if (request == null)
            throw new AccountSecurityException(400, "Invalid Reauthentication", "Reauthentication proof is required.");

        var currentKey = await _db.UserLogins.AsNoTracking()
            .Where(l => l.UserId == userId && l.LoginProvider == GitHubProvider)
            .Select(l => l.ProviderKey)
            .FirstOrDefaultAsync();
        if (string.IsNullOrWhiteSpace(currentKey))
            throw new AccountSecurityException(404, "Not Found", "No GitHub login is linked to this account.");

        await using (var scope = await AccountSecurityTransaction.BeginOrJoinAsync(_db))
        {
            await AccountSecurityTransaction.LockProviderKeyAsync(_db, GitHubProvider, currentKey);
            await AccountSecurityTransaction.LockAccountAsync(_db, userId);

            var user = await AccountSecurityTransaction.ReloadLockedUserAsync(_db, userId);
            ValidateLockedActiveUser(user, authenticatedStampHash);

            await AccountSecurityService.VerifyReauthenticationUnderLockAsync(
                _db, _userManager, user!, authenticatedStampHash,
                MobileOAuthPurposes.ReauthenticateUnlinkGitHub, request, scope);

            var logins = await _userManager.GetLoginsAsync(user!);
            var githubLogin = logins.FirstOrDefault(l =>
                string.Equals(l.LoginProvider, GitHubProvider, StringComparison.OrdinalIgnoreCase));
            if (githubLogin == null)
                throw new AccountSecurityException(404, "Not Found", "No GitHub login is linked to this account.");

            var hasPassword = await _userManager.HasPasswordAsync(user!);
            var usableSchemes = await GetUsableExternalSchemesAsync();
            var hasOtherUsableProvider = logins.Any(l =>
                !string.Equals(l.LoginProvider, GitHubProvider, StringComparison.OrdinalIgnoreCase) &&
                usableSchemes.Contains(l.LoginProvider));

            if (!hasPassword && !hasOtherUsableProvider)
            {
                throw new AccountSecurityException(
                    409,
                    "Cannot Unlink Last Sign-In Method",
                    "Set a password or link another sign-in provider before unlinking GitHub.");
            }

            var removeResult = await _userManager.RemoveLoginAsync(user!, githubLogin.LoginProvider, githubLogin.ProviderKey);
            if (!removeResult.Succeeded)
                throw new AccountSecurityException(409, "Conflict", "Could not unlink GitHub login.");

            var stampResult = await _userManager.UpdateSecurityStampAsync(user!);
            if (!stampResult.Succeeded)
                throw new AccountSecurityException(409, "Conflict", "Could not update account security state.");

            await RevokeRefreshAndPendingProofsAsync(userId);
            await scope.CommitIfOwnedAsync();
        }

        _connectionRegistry.AbortUserConnections(userId);
    }

    public async Task<StartAuthenticatedOAuthResponseDto> StartGitHubReauthAsync(
        int userId,
        string authenticatedStampHash,
        string purpose,
        StartAuthenticatedOAuthRequestDto request,
        Func<string, string> buildBrowserStartUrl)
    {
        if (!IsAllowedReauthPurpose(purpose))
            throw new AccountSecurityException(400, "Invalid Purpose", "Unsupported reauthentication purpose.");
        ValidateStartRequest(request, out var allowedRedirectUri);

        AccountOAuthIntent intent;
        string opaqueSecret;
        await using (var scope = await AccountSecurityTransaction.BeginOrJoinAccountLockAsync(_db, userId))
        {
            var user = await AccountSecurityTransaction.ReloadLockedUserAsync(_db, userId);
            ValidateLockedActiveUser(user, authenticatedStampHash);

            var logins = await _userManager.GetLoginsAsync(user!);
            if (!logins.Any(l => string.Equals(l.LoginProvider, GitHubProvider, StringComparison.OrdinalIgnoreCase)))
                throw new AccountSecurityException(409, "Conflict", "No GitHub login is linked to this account.");

            (opaqueSecret, intent) = _intentStore.CreateIntent(
                userId,
                authenticatedStampHash,
                GitHubProvider,
                purpose,
                allowedRedirectUri,
                request.CodeChallenge.Trim(),
                request.State.Trim(),
                TimeSpan.FromMinutes(5));

            await scope.CommitIfOwnedAsync();
        }

        return new StartAuthenticatedOAuthResponseDto
        {
            AuthorizationUrl = buildBrowserStartUrl(opaqueSecret),
            ExpiresAt = intent.ExpiresAt
        };
    }

    public async Task<ReauthenticationCodeResponseDto> CompleteGitHubReauthAsync(
        int userId,
        string authenticatedStampHash,
        string purpose,
        CompleteAuthenticatedOAuthRequestDto request)
    {
        if (!IsAllowedReauthPurpose(purpose))
            throw new AccountSecurityException(400, "Invalid Purpose", "Unsupported reauthentication purpose.");

        if (!_codeStore.TryConsumeCode(
                request.Code,
                request.RedirectUri,
                request.CodeVerifier,
                purpose,
                request.State,
                out var grant) || grant == null)
        {
            throw new AccountSecurityException(400, "Invalid Reauthentication Code", "The external reauthentication code is invalid or has expired.");
        }

        if (grant.UserId != userId ||
            !string.Equals(grant.SecurityStampHash, authenticatedStampHash, StringComparison.Ordinal) ||
            !string.Equals(grant.LoginProvider, GitHubProvider, StringComparison.OrdinalIgnoreCase))
        {
            throw new AccountSecurityException(403, "Forbidden", "The external reauthentication code does not belong to this active session.");
        }

        await using var scope = await AccountSecurityTransaction.BeginOrJoinAsync(_db);
        await AccountSecurityTransaction.LockProviderKeyAsync(_db, GitHubProvider, grant.ProviderKey);
        await AccountSecurityTransaction.LockAccountAsync(_db, userId);

        var user = await AccountSecurityTransaction.ReloadLockedUserAsync(_db, userId);
        ValidateLockedActiveUser(user, authenticatedStampHash);

        var logins = await _userManager.GetLoginsAsync(user!);
        var ownsProviderKey = logins.Any(l =>
            string.Equals(l.LoginProvider, GitHubProvider, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(l.ProviderKey, grant.ProviderKey, StringComparison.Ordinal));
        if (!ownsProviderKey)
            throw new AccountSecurityException(403, "Forbidden", "This GitHub account is no longer linked to your profile.");

        var rawReauthCode = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));
        var expiresAt = await AccountSecurityService.StoreReauthenticationCodeUnderLockAsync(
            _db, user!, authenticatedStampHash, purpose, rawReauthCode, _recoveryOptions.ReauthenticationMinutes);

        await scope.CommitIfOwnedAsync();
        return new ReauthenticationCodeResponseDto
        {
            ReauthenticationCode = rawReauthCode,
            Purpose = purpose,
            ExpiresAt = expiresAt
        };
    }

    public async Task<(int UserId, string StampHash)?> ResolveOrCreateMobileSignInUserAsync(
        string provider,
        string providerKey,
        string login,
        string displayName,
        string? verifiedEmail)
    {
        await using var scope = await AccountSecurityTransaction.BeginOrJoinAsync(_db);
        await AccountSecurityTransaction.LockProviderKeyAsync(_db, provider, providerKey);

        var existingByLogin = await _userManager.FindByLoginAsync(provider, providerKey);
        if (existingByLogin != null)
        {
            await AccountSecurityTransaction.LockAccountAsync(_db, existingByLogin.Id);
            var lockedUser = await AccountSecurityTransaction.ReloadLockedUserAsync(_db, existingByLogin.Id);
            if (lockedUser == null || lockedUser.IsDeleted || await _userManager.IsLockedOutAsync(lockedUser))
                throw new AccountSecurityException(403, "Account Unavailable", "account_unavailable");

            if (string.IsNullOrWhiteSpace(lockedUser.SecurityStamp))
                await _userManager.UpdateSecurityStampAsync(lockedUser);

            var hash = SecurityStampFingerprint.Create(lockedUser.Id, lockedUser.SecurityStamp!);
            await scope.CommitIfOwnedAsync();
            return (lockedUser.Id, hash);
        }

        if (string.IsNullOrWhiteSpace(verifiedEmail))
            throw new AccountSecurityException(400, "Verified Email Required", "verified_email_required");

        var normalizedEmail = _userManager.NormalizeEmail(verifiedEmail.Trim()) ?? verifiedEmail.Trim().ToUpperInvariant();
        await AccountSecurityTransaction.LockEmailAsync(_db, normalizedEmail);

        var existingByEmail = await _db.Users.AsNoTracking()
            .Where(u => u.NormalizedEmail == normalizedEmail)
            .Select(u => new { u.Id, u.IsDeleted, u.LockoutEnabled, u.LockoutEnd })
            .FirstOrDefaultAsync();
        if (existingByEmail != null)
        {
            var now = DateTimeOffset.UtcNow;
            if (existingByEmail.IsDeleted ||
                (existingByEmail.LockoutEnabled && existingByEmail.LockoutEnd.HasValue && existingByEmail.LockoutEnd > now))
            {
                throw new AccountSecurityException(403, "Account Unavailable", "account_unavailable");
            }

            // Never auto-link by email; require authenticated linking.
            throw new AccountSecurityException(409, "Account Link Required", "account_link_required");
        }

        var newUser = new User
        {
            Name = displayName,
            Email = verifiedEmail.Trim(),
            UserName = verifiedEmail.Trim(),
            EmailConfirmed = true
        };

        var createResult = await _userManager.CreateAsync(newUser);
        if (!createResult.Succeeded)
            throw new AccountSecurityException(400, "Registration Failed", "registration_failed");

        var roleResult = await _userManager.AddToRoleAsync(newUser, AppRoles.User);
        if (!roleResult.Succeeded)
            throw new AccountSecurityException(500, "Registration Failed", "registration_failed");

        var claimResult = await _userManager.AddClaimAsync(newUser, new Claim(CustomClaim.FullName, newUser.Name));
        if (!claimResult.Succeeded)
            throw new AccountSecurityException(500, "Registration Failed", "registration_failed");

        var loginResult = await _userManager.AddLoginAsync(
            newUser,
            new UserLoginInfo(provider, providerKey, provider));
        if (!loginResult.Succeeded)
            throw new AccountSecurityException(409, "Registration Failed", "registration_failed");

        var stampHash = SecurityStampFingerprint.Create(newUser.Id, newUser.SecurityStamp!);
        await scope.CommitIfOwnedAsync();
        return (newUser.Id, stampHash);
    }

    private void ValidateStartRequest(StartAuthenticatedOAuthRequestDto request, out string allowedRedirectUri)
    {
        if (!TryResolveAllowedRedirectUri(request.RedirectUri, out allowedRedirectUri))
            throw new AccountSecurityException(400, "Invalid RedirectUri", "The requested redirectUri is not allowed.");
        if (!string.Equals(request.CodeChallengeMethod?.Trim(), "S256", StringComparison.OrdinalIgnoreCase))
            throw new AccountSecurityException(400, "Invalid PKCE Method", "codeChallengeMethod must be S256.");
        if (string.IsNullOrWhiteSpace(request.CodeChallenge) ||
            !MobileOAuthCodeStore.IsValidS256Challenge(request.CodeChallenge.Trim()))
            throw new AccountSecurityException(400, "Invalid Code Challenge", "codeChallenge must be a 43-character S256 base64url string.");
        if (string.IsNullOrWhiteSpace(request.State) || !StateRegex.IsMatch(request.State.Trim()))
            throw new AccountSecurityException(400, "Invalid State", "state must be 22 to 256 characters using only unreserved URI characters.");
    }

    public bool TryResolveAllowedRedirectUri(string? rawRedirectUri, out string allowedRedirectUri)
    {
        allowedRedirectUri = string.Empty;
        var candidate = rawRedirectUri?.Trim();
        if (string.IsNullOrWhiteSpace(candidate))
            return false;

        var configured = _mobileOptions.AllowedRedirectUris;
        var source = configured == null || configured.Count == 0
            ? new List<string> { DefaultRedirectUri }
            : configured;

        foreach (var raw in source)
        {
            if (string.IsNullOrWhiteSpace(raw))
                continue;
            var trimmed = raw.Trim();
            if (trimmed.IndexOfAny(['\r', '\n', '?', '#']) >= 0 ||
                !Uri.TryCreate(trimmed, UriKind.Absolute, out var parsed) ||
                string.Equals(parsed.Scheme, "javascript", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(parsed.Scheme, "data", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(parsed.Scheme, "vbscript", StringComparison.OrdinalIgnoreCase) ||
                !string.IsNullOrEmpty(parsed.Query) ||
                !string.IsNullOrEmpty(parsed.Fragment))
                continue;

            if (string.Equals(trimmed, candidate, StringComparison.Ordinal))
            {
                allowedRedirectUri = trimmed;
                return true;
            }
        }

        return false;
    }

    private Task<IReadOnlySet<string>> GetUsableExternalSchemesAsync() =>
        _schemeProvider.GetUsableSchemesAsync();

    private async Task RevokeRefreshAndPendingProofsAsync(int userId)
    {
        var now = DateTime.Now;
        await _db.RefreshTokens
            .Where(rt => rt.UserId == userId && rt.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(rt => rt.RevokedAt, now));

        await _db.UserTokens
            .Where(ut => ut.UserId == userId && ut.LoginProvider == AccountSecurityService.ProofProviderName)
            .ExecuteDeleteAsync();
    }

    private static bool IsAllowedReauthPurpose(string purpose) =>
        string.Equals(purpose, MobileOAuthPurposes.ReauthenticateDeleteAccount, StringComparison.Ordinal) ||
        string.Equals(purpose, MobileOAuthPurposes.ReauthenticateUnlinkGitHub, StringComparison.Ordinal) ||
        string.Equals(purpose, MobileOAuthPurposes.ReauthenticateLinkGitHub, StringComparison.Ordinal);

    private static void ValidateLockedActiveUser(User? user, string authenticatedStampHash)
    {
        if (user == null || user.IsDeleted)
            throw new AccountSecurityException(401, "Unauthorized", "User account was not found.");

        var now = DateTimeOffset.UtcNow;
        if (user.LockoutEnabled && user.LockoutEnd.HasValue && user.LockoutEnd > now)
            throw new AccountSecurityException(403, "Account Locked", "Your account is currently locked.");

        if (string.IsNullOrWhiteSpace(user.SecurityStamp) ||
            !SecurityStampFingerprint.Matches(user.Id, user.SecurityStamp, authenticatedStampHash))
            throw new AccountSecurityException(401, "Unauthorized", "Your session has expired or been revoked.");
    }
}
