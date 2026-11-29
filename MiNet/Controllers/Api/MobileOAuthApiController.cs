using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using MiNet.Data.Dtos;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Helpers.Options;
using MiNet.Data.Models;
using MiNet.Data.Services;
using System.Globalization;
using System.Security.Claims;
using System.Text.RegularExpressions;

namespace MiNet.Controllers.Api
{
    [Route("api/auth/github")]
    public class MobileOAuthApiController : BaseApiController
    {
        private const string GitHubProvider = "GitHub";
        private const string MobileRedirectUriKey = "mobile_redirect_uri";
        private const string MobileCodeChallengeKey = "mobile_code_challenge";
        private const string MobileStateKey = "mobile_state";
        private const string LoginProviderKey = "LoginProvider";
        private const string GitHubVerifiedEmailClaimType = "urn:github:verified_email";
        private const string DefaultRedirectUri = "minet://auth/callback";

        private static readonly Regex CodeChallengeRegex = new(
            @"\A[A-Za-z0-9\-_]{43,128}\z",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly Regex StateRegex = new(
            @"\A[A-Za-z0-9._\-~]{1,256}\z",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly HashSet<string> DisallowedRedirectSchemes = new(StringComparer.OrdinalIgnoreCase)
        {
            "javascript",
            "data",
            "vbscript"
        };

        private readonly UserManager<User> _userManager;
        private readonly SignInManager<User> _signInManager;
        private readonly IUsersService _usersService;
        private readonly IGitHubService _gitHubService;
        private readonly IJwtTokenService _jwtTokenService;
        private readonly IMobileOAuthCodeStore _codeStore;
        private readonly MobileAuthOptions _mobileAuthOptions;
        private readonly ILogger<MobileOAuthApiController> _logger;

        public MobileOAuthApiController(
            UserManager<User> userManager,
            SignInManager<User> signInManager,
            IUsersService usersService,
            IGitHubService gitHubService,
            IJwtTokenService jwtTokenService,
            IMobileOAuthCodeStore codeStore,
            IOptions<MobileAuthOptions> mobileAuthOptions,
            ILogger<MobileOAuthApiController> logger)
        {
            _userManager = userManager;
            _signInManager = signInManager;
            _usersService = usersService;
            _gitHubService = gitHubService;
            _jwtTokenService = jwtTokenService;
            _codeStore = codeStore;
            _mobileAuthOptions = mobileAuthOptions.Value;
            _logger = logger;
        }

        [HttpGet("start")]
        [AllowAnonymous]
        public IActionResult Start(
            [FromQuery] string? redirectUri = null,
            [FromQuery] string? codeChallenge = null,
            [FromQuery] string? codeChallengeMethod = "S256",
            [FromQuery] string? state = null)
        {
            if (!TryResolveAllowedRedirectUri(redirectUri, out var allowedRedirectUri))
            {
                return ApiProblem(
                    StatusCodes.Status400BadRequest,
                    "Invalid RedirectUri",
                    "The requested redirectUri is not allowed.");
            }

            if (!string.Equals(codeChallengeMethod?.Trim(), "S256", StringComparison.OrdinalIgnoreCase))
            {
                return ApiProblem(
                    StatusCodes.Status400BadRequest,
                    "Invalid PKCE Method",
                    "codeChallengeMethod must be S256.");
            }

            if (string.IsNullOrEmpty(codeChallenge) || !CodeChallengeRegex.IsMatch(codeChallenge))
            {
                return ApiProblem(
                    StatusCodes.Status400BadRequest,
                    "Invalid Code Challenge",
                    "codeChallenge must be a 43 to 128 character base64url string.");
            }

            if (!string.IsNullOrEmpty(state) && (state.Length > 256 || !StateRegex.IsMatch(state)))
            {
                return ApiProblem(
                    StatusCodes.Status400BadRequest,
                    "Invalid State",
                    "state must be at most 256 characters using only unreserved URI characters.");
            }

            var callbackUrl = Url.Action(nameof(Callback), "MobileOAuthApi") ?? "/api/auth/github/callback";
            var properties = _signInManager.ConfigureExternalAuthenticationProperties(GitHubProvider, callbackUrl);
            properties.Items[MobileRedirectUriKey] = allowedRedirectUri;
            properties.Items[MobileCodeChallengeKey] = codeChallenge;

            if (!string.IsNullOrEmpty(state))
            {
                properties.Items[MobileStateKey] = state;
            }

            return Challenge(properties, GitHubProvider);
        }

        [HttpGet("callback")]
        [AllowAnonymous]
        public async Task<IActionResult> Callback()
        {
            try
            {
                var authResult = await HttpContext.AuthenticateAsync(IdentityConstants.ExternalScheme);

                string? rawRedirect = null;
                authResult?.Properties?.Items?.TryGetValue(MobileRedirectUriKey, out rawRedirect);

                if (string.IsNullOrWhiteSpace(rawRedirect) ||
                    !TryResolveAllowedRedirectUri(rawRedirect, out var allowedRedirectUri, allowDefault: false))
                {
                    return ApiProblem(
                        StatusCodes.Status400BadRequest,
                        "Invalid RedirectUri",
                        "The OAuth callback is missing a valid redirectUri.");
                }

                string? rawState = null;
                authResult?.Properties?.Items?.TryGetValue(MobileStateKey, out rawState);
                var validatedState = !string.IsNullOrEmpty(rawState) && rawState.Length <= 256 && StateRegex.IsMatch(rawState)
                    ? rawState
                    : null;

                string? codeChallenge = null;
                authResult?.Properties?.Items?.TryGetValue(MobileCodeChallengeKey, out codeChallenge);
                if (string.IsNullOrEmpty(codeChallenge) || !CodeChallengeRegex.IsMatch(codeChallenge))
                {
                    return Redirect(BuildDeepLinkRedirect(allowedRedirectUri, "error", "invalid_request", validatedState));
                }

                if (authResult?.Succeeded != true || authResult.Principal == null)
                {
                    return Redirect(BuildDeepLinkRedirect(allowedRedirectUri, "error", "github_auth_failed", validatedState));
                }

                // Fail-closed LoginProvider check: must be explicitly present and match GitHub
                if (authResult.Properties?.Items == null ||
                    !authResult.Properties.Items.TryGetValue(LoginProviderKey, out var loginProvider) ||
                    !string.Equals(loginProvider, GitHubProvider, StringComparison.OrdinalIgnoreCase))
                {
                    return Redirect(BuildDeepLinkRedirect(allowedRedirectUri, "error", "github_auth_failed", validatedState));
                }

                var principal = authResult.Principal;

                var rawGitHubId = principal.FindFirstValue(ClaimTypes.NameIdentifier)?.Trim();
                if (!long.TryParse(rawGitHubId, NumberStyles.None, CultureInfo.InvariantCulture, out var githubId) || githubId <= 0)
                {
                    return Redirect(BuildDeepLinkRedirect(allowedRedirectUri, "error", "github_auth_failed", validatedState));
                }

                // AspNet.Security.OAuth.GitHub maps JSON "login" -> ClaimTypes.Name and JSON "name" -> "urn:github:name"
                var login = principal.FindFirstValue("urn:github:login")?.Trim();
                if (string.IsNullOrWhiteSpace(login))
                    login = principal.FindFirstValue(ClaimTypes.Name)?.Trim();

                if (string.IsNullOrWhiteSpace(login))
                {
                    return Redirect(BuildDeepLinkRedirect(allowedRedirectUri, "error", "missing_github_login", validatedState));
                }

                var rawDisplayName = principal.FindFirstValue("urn:github:name")?.Trim();
                var displayName = !string.IsNullOrWhiteSpace(rawDisplayName) ? rawDisplayName : login;

                // Trust only the primary verified email fetched from GitHub /user/emails in OnCreatingTicket
                var verifiedEmail = principal.FindFirstValue(GitHubVerifiedEmailClaimType)?.Trim();
                var providerKey = githubId.ToString(CultureInfo.InvariantCulture);

                // 1. Primary lookup via ASP.NET Core Identity UserLogins (immutable GitHub provider key)
                var user = await _userManager.FindByLoginAsync(GitHubProvider, providerKey);

                if (user != null)
                {
                    if (user.IsDeleted || await _userManager.IsLockedOutAsync(user))
                    {
                        return Redirect(BuildDeepLinkRedirect(allowedRedirectUri, "error", "account_unavailable", validatedState));
                    }
                }
                else
                {
                    if (string.IsNullOrWhiteSpace(verifiedEmail))
                    {
                        return Redirect(BuildDeepLinkRedirect(allowedRedirectUri, "error", "verified_email_required", validatedState));
                    }

                    var existingByEmail = await _userManager.FindByEmailAsync(verifiedEmail);
                    if (existingByEmail != null)
                    {
                        if (existingByEmail.IsDeleted || await _userManager.IsLockedOutAsync(existingByEmail))
                        {
                            return Redirect(BuildDeepLinkRedirect(allowedRedirectUri, "error", "account_unavailable", validatedState));
                        }

                        var isAdmin = await _userManager.IsInRoleAsync(existingByEmail, AppRoles.Admin);
                        if (!existingByEmail.EmailConfirmed || isAdmin)
                        {
                            return Redirect(BuildDeepLinkRedirect(allowedRedirectUri, "error", "account_link_required", validatedState));
                        }

                        var existingLogins = await _userManager.GetLoginsAsync(existingByEmail);
                        if (existingLogins.Any(l => string.Equals(l.LoginProvider, GitHubProvider, StringComparison.OrdinalIgnoreCase)))
                        {
                            return Redirect(BuildDeepLinkRedirect(allowedRedirectUri, "error", "account_link_required", validatedState));
                        }

                        var addLoginResult = await _userManager.AddLoginAsync(
                            existingByEmail,
                            new UserLoginInfo(GitHubProvider, providerKey, GitHubProvider));
                        if (!addLoginResult.Succeeded)
                        {
                            return Redirect(BuildDeepLinkRedirect(allowedRedirectUri, "error", "account_link_required", validatedState));
                        }

                        user = existingByEmail;
                    }
                    else
                    {
                        var newUser = new User
                        {
                            Name = displayName,
                            Email = verifiedEmail,
                            UserName = verifiedEmail,
                            EmailConfirmed = true
                        };

                        var createResult = await _userManager.CreateAsync(newUser);
                        if (!createResult.Succeeded)
                        {
                            return Redirect(BuildDeepLinkRedirect(allowedRedirectUri, "error", "registration_failed", validatedState));
                        }

                        var roleResult = await _userManager.AddToRoleAsync(newUser, AppRoles.User);
                        if (!roleResult.Succeeded)
                        {
                            await _userManager.DeleteAsync(newUser);
                            return Redirect(BuildDeepLinkRedirect(allowedRedirectUri, "error", "registration_failed", validatedState));
                        }

                        var claimResult = await _userManager.AddClaimAsync(newUser, new Claim(CustomClaim.FullName, newUser.Name));
                        if (!claimResult.Succeeded)
                        {
                            await _userManager.DeleteAsync(newUser);
                            return Redirect(BuildDeepLinkRedirect(allowedRedirectUri, "error", "registration_failed", validatedState));
                        }

                        var loginResult = await _userManager.AddLoginAsync(
                            newUser,
                            new UserLoginInfo(GitHubProvider, providerKey, GitHubProvider));
                        if (!loginResult.Succeeded)
                        {
                            await _userManager.DeleteAsync(newUser);
                            return Redirect(BuildDeepLinkRedirect(allowedRedirectUri, "error", "registration_failed", validatedState));
                        }

                        user = newUser;
                    }
                }

                await TryLinkGitHubProfileBestEffortAsync(user, login, githubId);

                var code = _codeStore.CreateCode(user.Id, allowedRedirectUri, codeChallenge);
                return Redirect(BuildDeepLinkRedirect(allowedRedirectUri, "code", code, validatedState));
            }
            finally
            {
                await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
            }
        }

        [HttpPost("exchange")]
        [AllowAnonymous]
        public async Task<ActionResult<AuthResponseDto>> Exchange([FromBody] MobileOAuthExchangeRequestDto request)
        {
            if (string.IsNullOrWhiteSpace(request.RedirectUri) ||
                !TryResolveAllowedRedirectUri(request.RedirectUri, out var allowedRedirectUri, allowDefault: false))
            {
                return ApiProblem(
                    StatusCodes.Status400BadRequest,
                    "Invalid RedirectUri",
                    "The requested redirectUri is not allowed.");
            }

            if (!_codeStore.TryConsumeCode(request.Code, allowedRedirectUri, request.CodeVerifier, out var userId))
            {
                return ApiProblem(
                    StatusCodes.Status401Unauthorized,
                    "Unauthorized",
                    "Invalid or expired authorization code.");
            }

            var user = await _userManager.FindByIdAsync(userId.ToString(CultureInfo.InvariantCulture));
            if (user == null || user.IsDeleted)
            {
                return ApiProblem(
                    StatusCodes.Status401Unauthorized,
                    "Unauthorized",
                    "User account was not found.");
            }

            if (await _userManager.IsLockedOutAsync(user))
            {
                return ApiProblem(
                    StatusCodes.Status403Forbidden,
                    "Account Locked",
                    "Your account is currently locked.");
            }

            var roles = await _userManager.GetRolesAsync(user);
            var response = await _jwtTokenService.IssueTokensAsync(user, roles);
            return Ok(response);
        }

        private async Task TryLinkGitHubProfileBestEffortAsync(User user, string login, long githubId)
        {
            if ((!string.IsNullOrWhiteSpace(user.GitHubLogin) && user.GitHubId.HasValue) || login.Length > 100)
                return;

            try
            {
                var existingOwner = await _usersService.GetUserByGitHubLoginAsync(login);
                if (existingOwner != null && existingOwner.Id != user.Id)
                    return;

                var langsResult = await _gitHubService.GetUserLanguagesAsync(login);
                if (string.IsNullOrWhiteSpace(langsResult.Error))
                {
                    var languages = langsResult.Languages ?? new List<GitHubUserLanguageDto>();
                    await _usersService.UpdateGitHubProfileAsync(user.Id, login, githubId, languages);
                }
                else if (string.IsNullOrWhiteSpace(user.GitHubLogin) || !user.GitHubId.HasValue)
                {
                    // Preserve existing UserLanguages on GitHub API failure/rate-limit while still recording GitHubLogin/GitHubId
                    user.GitHubLogin = login;
                    user.GitHubId = githubId;

                    await _userManager.UpdateAsync(user);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Best-effort GitHub profile sync failed during mobile OAuth for user {UserId}.", user.Id);
            }
        }

        private bool TryResolveAllowedRedirectUri(string? requested, out string resolved, bool allowDefault = true)
        {
            resolved = string.Empty;

            if (requested != null && requested.IndexOfAny(new[] { '\r', '\n' }) >= 0)
                return false;

            var configuredUris = _mobileAuthOptions.AllowedRedirectUris;
            var sourceUris = configuredUris == null || configuredUris.Count == 0
                ? new List<string> { DefaultRedirectUri }
                : configuredUris;

            var allowedUris = sourceUris
                .Where(u => !string.IsNullOrWhiteSpace(u))
                .Select(u => u.Trim())
                .Where(IsSafeRedirectUri)
                .ToList();

            if (allowedUris.Count == 0)
                return false;

            string candidate;
            if (string.IsNullOrWhiteSpace(requested))
            {
                if (!allowDefault)
                    return false;

                candidate = allowedUris[0];
            }
            else
            {
                candidate = requested.Trim();
            }

            if (!IsSafeRedirectUri(candidate))
                return false;

            var matched = allowedUris.FirstOrDefault(
                allowed => string.Equals(allowed, candidate, StringComparison.Ordinal));

            if (matched == null)
                return false;

            resolved = matched;
            return true;
        }

        private static bool IsSafeRedirectUri(string candidate)
        {
            if (string.IsNullOrWhiteSpace(candidate))
                return false;

            if (candidate.IndexOfAny(new[] { '\r', '\n', '?', '#' }) >= 0)
                return false;

            if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri))
                return false;

            if (DisallowedRedirectSchemes.Contains(uri.Scheme))
                return false;

            if (!string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
                return false;

            return true;
        }

        private static string BuildDeepLinkRedirect(string baseRedirectUri, string paramName, string paramValue, string? validatedState)
        {
            var url = $"{baseRedirectUri}?{paramName}={Uri.EscapeDataString(paramValue)}";
            if (!string.IsNullOrEmpty(validatedState))
            {
                url += $"&state={Uri.EscapeDataString(validatedState)}";
            }

            return url;
        }
    }
}
