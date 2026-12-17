using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using MiNet.Data.Dtos;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Helpers;
using MiNet.Data.Helpers.Options;
using MiNet.Data.Models;
using MiNet.Data.Services;
using MiNet.Security;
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
        private const string IntentIdKey = "mobile_oauth_intent_id";
        private const string PurposeKey = "mobile_oauth_purpose";
        private const string LoginProviderKey = "LoginProvider";
        private const string XsrfIdKey = "XsrfId";
        private const string GitHubVerifiedEmailClaimType = "urn:github:verified_email";
        private const string DefaultRedirectUri = "minet://auth/callback";

        private static readonly Regex StateRegex = new(
            @"\A[A-Za-z0-9._\-~]{22,256}\z",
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
        private readonly IAccountOAuthService _accountOAuthService;
        private readonly IAccountOAuthIntentStore _intentStore;
        private readonly IUsableExternalSchemesProvider _usableExternalSchemesProvider;
        private readonly MobileAuthOptions _mobileAuthOptions;
        private readonly ILogger<MobileOAuthApiController> _logger;

        public MobileOAuthApiController(
            UserManager<User> userManager,
            SignInManager<User> signInManager,
            IUsersService usersService,
            IGitHubService gitHubService,
            IJwtTokenService jwtTokenService,
            IMobileOAuthCodeStore codeStore,
            IAccountOAuthService accountOAuthService,
            IAccountOAuthIntentStore intentStore,
            IUsableExternalSchemesProvider usableExternalSchemesProvider,
            IOptions<MobileAuthOptions> mobileAuthOptions,
            ILogger<MobileOAuthApiController> logger)
        {
            _userManager = userManager;
            _signInManager = signInManager;
            _usersService = usersService;
            _gitHubService = gitHubService;
            _jwtTokenService = jwtTokenService;
            _codeStore = codeStore;
            _accountOAuthService = accountOAuthService;
            _intentStore = intentStore;
            _usableExternalSchemesProvider = usableExternalSchemesProvider;
            _mobileAuthOptions = mobileAuthOptions.Value;
            _logger = logger;
        }

        [HttpGet("start")]
        [AllowAnonymous]
        public async Task<IActionResult> Start(
            [FromQuery] string? redirectUri = null,
            [FromQuery] string? codeChallenge = null,
            [FromQuery] string? codeChallengeMethod = "S256",
            [FromQuery] string? state = null)
        {
            var usableSchemes = await _usableExternalSchemesProvider.GetUsableSchemesAsync();
            if (!usableSchemes.Contains(GitHubProvider))
            {
                return ApiProblem(
                    StatusCodes.Status503ServiceUnavailable,
                    "GitHub OAuth Unavailable",
                    "GitHub sign-in is not configured on this server.");
            }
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

            if (string.IsNullOrEmpty(codeChallenge) || !MobileOAuthCodeStore.IsValidS256Challenge(codeChallenge))
            {
                return ApiProblem(
                    StatusCodes.Status400BadRequest,
                    "Invalid Code Challenge",
                    "codeChallenge must be a 43 character S256 base64url string.");
            }

            if (string.IsNullOrWhiteSpace(state) || !StateRegex.IsMatch(state))
            {
                return ApiProblem(
                    StatusCodes.Status400BadRequest,
                    "Invalid State",
                    "state is required and must be 22 to 256 characters using only unreserved URI characters.");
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

        [HttpGet("link/start")]
        [AllowAnonymous]
        public async Task<IActionResult> LinkStart([FromQuery] string? intent = null)
        {
            var usableSchemes = await _usableExternalSchemesProvider.GetUsableSchemesAsync();
            if (!usableSchemes.Contains(GitHubProvider))
            {
                return ApiProblem(
                    StatusCodes.Status503ServiceUnavailable,
                    "GitHub OAuth Unavailable",
                    "GitHub OAuth is not configured on this server.");
            }

            if (string.IsNullOrWhiteSpace(intent) ||
                !_intentStore.TryAdvanceToProviderReturned(intent, out var resolved) ||
                resolved == null)
            {
                return ApiProblem(
                    StatusCodes.Status400BadRequest,
                    "Invalid Intent",
                    "The GitHub verification session is invalid or has expired.");
            }

            var callbackUrl = Url.Action(nameof(LinkCallback), "MobileOAuthApi") ?? "/api/auth/github/link/callback";
            var properties = _signInManager.ConfigureExternalAuthenticationProperties(
                GitHubProvider,
                callbackUrl,
                resolved.UserId.ToString(CultureInfo.InvariantCulture));
            properties.Items[IntentIdKey] = resolved.IntentId;
            properties.Items[PurposeKey] = resolved.Purpose;
            properties.Items[MobileRedirectUriKey] = resolved.RedirectUri;
            properties.Items[MobileCodeChallengeKey] = resolved.CodeChallenge;
            properties.Items[MobileStateKey] = resolved.State;

            return Challenge(properties, GitHubProvider);
        }

        [HttpGet("link/callback")]
        [AllowAnonymous]
        public async Task<IActionResult> LinkCallback()
        {
            try
            {
                var authResult = await HttpContext.AuthenticateAsync(IdentityConstants.ExternalScheme);
                string? intentId = null;
                authResult?.Properties?.Items?.TryGetValue(IntentIdKey, out intentId);
                string? rawRedirect = null;
                authResult?.Properties?.Items?.TryGetValue(MobileRedirectUriKey, out rawRedirect);
                string? rawState = null;
                authResult?.Properties?.Items?.TryGetValue(MobileStateKey, out rawState);
                var validatedState = !string.IsNullOrEmpty(rawState) && rawState.Length <= 256 && StateRegex.IsMatch(rawState)
                    ? rawState
                    : null;

                if (string.IsNullOrWhiteSpace(rawRedirect) ||
                    !TryResolveAllowedRedirectUri(rawRedirect, out var allowedRedirectUri, allowDefault: false))
                {
                    if (!string.IsNullOrEmpty(intentId)) _intentStore.Remove(intentId);
                    return ApiProblem(
                        StatusCodes.Status400BadRequest,
                        "Invalid RedirectUri",
                        "The OAuth callback is missing a valid redirectUri.");
                }

                string? purpose = null;
                authResult?.Properties?.Items?.TryGetValue(PurposeKey, out purpose);
                string? xsrfUserId = null;
                authResult?.Properties?.Items?.TryGetValue(XsrfIdKey, out xsrfUserId);

                if (authResult?.Succeeded != true ||
                    authResult.Principal == null ||
                    authResult.Properties?.Items == null ||
                    !authResult.Properties.Items.TryGetValue(LoginProviderKey, out var loginProvider) ||
                    !string.Equals(loginProvider, GitHubProvider, StringComparison.OrdinalIgnoreCase) ||
                    string.IsNullOrWhiteSpace(intentId) ||
                    string.IsNullOrWhiteSpace(purpose) ||
                    !int.TryParse(xsrfUserId, NumberStyles.None, CultureInfo.InvariantCulture, out var expectedUserId) ||
                    !_intentStore.TryComplete(intentId, expectedUserId, purpose, out var completedIntent) ||
                    completedIntent == null)
                {
                    if (!string.IsNullOrEmpty(intentId)) _intentStore.Remove(intentId);
                    return Redirect(BuildDeepLinkRedirect(allowedRedirectUri, "error", "github_auth_failed", validatedState));
                }

                var rawGitHubId = authResult.Principal.FindFirstValue(ClaimTypes.NameIdentifier)?.Trim();
                if (!long.TryParse(rawGitHubId, NumberStyles.None, CultureInfo.InvariantCulture, out var githubId) || githubId <= 0)
                {
                    return Redirect(BuildDeepLinkRedirect(allowedRedirectUri, "error", "github_auth_failed", completedIntent.State));
                }

                var providerKey = githubId.ToString(CultureInfo.InvariantCulture);
                var code = _codeStore.CreateCode(new MobileOAuthGrant(
                    completedIntent.UserId,
                    completedIntent.SecurityStampHash,
                    GitHubProvider,
                    providerKey,
                    completedIntent.Purpose,
                    completedIntent.RedirectUri,
                    completedIntent.CodeChallenge,
                    completedIntent.State,
                    default));

                return Redirect(BuildDeepLinkRedirect(completedIntent.RedirectUri, "code", code, completedIntent.State));
            }
            finally
            {
                await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
            }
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
                if (string.IsNullOrEmpty(codeChallenge) || !MobileOAuthCodeStore.IsValidS256Challenge(codeChallenge))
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

                var login = principal.FindFirstValue("urn:github:login")?.Trim();
                if (string.IsNullOrWhiteSpace(login))
                    login = principal.FindFirstValue(ClaimTypes.Name)?.Trim();

                if (string.IsNullOrWhiteSpace(login))
                {
                    return Redirect(BuildDeepLinkRedirect(allowedRedirectUri, "error", "missing_github_login", validatedState));
                }

                var rawDisplayName = principal.FindFirstValue("urn:github:name")?.Trim();
                var displayName = !string.IsNullOrWhiteSpace(rawDisplayName) ? rawDisplayName : login;
                var verifiedEmail = principal.FindFirstValue(GitHubVerifiedEmailClaimType)?.Trim();
                var providerKey = githubId.ToString(CultureInfo.InvariantCulture);

                (int UserId, string StampHash)? resolved;
                try
                {
                    resolved = await _accountOAuthService.ResolveOrCreateMobileSignInUserAsync(
                        GitHubProvider, providerKey, login, displayName, verifiedEmail);
                }
                catch (AccountSecurityException ex)
                {
                    return Redirect(BuildDeepLinkRedirect(allowedRedirectUri, "error", ex.Message, validatedState));
                }

                if (resolved == null)
                {
                    return Redirect(BuildDeepLinkRedirect(allowedRedirectUri, "error", "github_auth_failed", validatedState));
                }

                var user = await _userManager.FindByIdAsync(resolved.Value.UserId.ToString(CultureInfo.InvariantCulture));
                if (user != null)
                    await TryLinkGitHubProfileBestEffortAsync(user, login, githubId, resolved.Value.StampHash);

                var code = _codeStore.CreateCode(new MobileOAuthGrant(
                    resolved.Value.UserId,
                    resolved.Value.StampHash,
                    GitHubProvider,
                    providerKey,
                    MobileOAuthPurposes.SignIn,
                    allowedRedirectUri,
                    codeChallenge,
                    validatedState ?? string.Empty,
                    default));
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

            if (string.IsNullOrWhiteSpace(request.State) || !StateRegex.IsMatch(request.State))
            {
                return ApiProblem(
                    StatusCodes.Status400BadRequest,
                    "Invalid State",
                    "state is required and must be 22 to 256 characters using only unreserved URI characters.");
            }

            if (!_codeStore.TryConsumeCode(
                    request.Code,
                    allowedRedirectUri,
                    request.CodeVerifier,
                    MobileOAuthPurposes.SignIn,
                    request.State,
                    out var grant) || grant == null)
            {
                return ApiProblem(
                    StatusCodes.Status401Unauthorized,
                    "Unauthorized",
                    "Invalid or expired authorization code.");
            }

            var user = await _userManager.FindByIdAsync(grant.UserId.ToString(CultureInfo.InvariantCulture));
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

            var linked = await _userManager.FindByLoginAsync(grant.LoginProvider, grant.ProviderKey);
            if (linked == null || linked.Id != grant.UserId)
            {
                return ApiProblem(
                    StatusCodes.Status401Unauthorized,
                    "Unauthorized",
                    "External sign-in association is no longer valid.");
            }

            var response = await _jwtTokenService.IssueTokensAsync(grant.UserId, grant.SecurityStampHash);
            if (response == null)
            {
                return ApiProblem(
                    StatusCodes.Status401Unauthorized,
                    "Unauthorized",
                    "This session proof is no longer valid. Please sign in again.");
            }

            return Ok(response);
        }

        private async Task TryLinkGitHubProfileBestEffortAsync(User user, string login, long githubId, string stampHash)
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
                    await _usersService.UpdateGitHubProfileAsync(user.Id, login, githubId, languages, stampHash);
                }
                else if (string.IsNullOrWhiteSpace(user.GitHubLogin) || !user.GitHubId.HasValue)
                {
                    if (!SecurityStampFingerprint.Matches(user.Id, user.SecurityStamp, stampHash))
                        return;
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
