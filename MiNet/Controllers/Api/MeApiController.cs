using Microsoft.AspNetCore.Mvc;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Services;

namespace MiNet.Controllers.Api
{
    [Route("api/me")]
    public class MeApiController : BaseApiController
    {
        private readonly IProfileService _profileService;
        private readonly IAccountSecurityService _accountSecurityService;
        private readonly IAccountOAuthService _accountOAuthService;

        public MeApiController(
            IProfileService profileService,
            IAccountSecurityService accountSecurityService,
            IAccountOAuthService accountOAuthService)
        {
            _profileService = profileService;
            _accountSecurityService = accountSecurityService;
            _accountOAuthService = accountOAuthService;
        }

        [HttpGet]
        public Task<ActionResult<UserProfileApiDto>> GetMe() =>
            WithProfileAsync(userId => _profileService.GetOwnProfileAsync(userId));

        [HttpPut]
        [HttpPut("profile")]
        public Task<ActionResult<UserProfileApiDto>> UpdateProfile([FromBody] UpdateProfileRequestDto request) =>
            WithProfileAsync(userId => _profileService.UpdateProfileAsync(userId, request));

        [HttpPut("avatar")]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(12 * 1024 * 1024)]
        public Task<ActionResult<UserProfileApiDto>> UpdateAvatar([FromForm] IFormFile image) =>
            WithProfileAsync(userId => _profileService.UpdateAvatarAsync(userId, image, GetSecurityStampHash()));

        [HttpPut("password")]
        public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequestDto request)
        {
            var userId = GetUserId();
            var stampHash = GetSecurityStampHash();
            if (!userId.HasValue || string.IsNullOrWhiteSpace(stampHash))
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            try
            {
                await _profileService.ChangePasswordAsync(userId.Value, stampHash, request);
                return NoContent();
            }
            catch (ProfileServiceException ex)
            {
                return ProfileProblem(ex);
            }
        }

        [HttpPost("password/set/request")]
        public async Task<ActionResult<AcceptedOperationDto>> RequestSetPassword()
        {
            var userId = GetUserId();
            var stampHash = GetSecurityStampHash();
            if (!userId.HasValue || string.IsNullOrWhiteSpace(stampHash))
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            try
            {
                await _accountSecurityService.RequestSetPasswordAsync(userId.Value, stampHash);
                return Accepted(new AcceptedOperationDto
                {
                    Message = "Verification instructions to set a password have been sent to your verified email."
                });
            }
            catch (AccountSecurityException ex)
            {
                return ApiProblem(ex.StatusCode, ex.Title, ex.Message);
            }
        }

        [HttpPost("password/set")]
        public async Task<IActionResult> SetPassword([FromBody] SetPasswordRequestDto request)
        {
            var userId = GetUserId();
            var stampHash = GetSecurityStampHash();
            if (!userId.HasValue || string.IsNullOrWhiteSpace(stampHash))
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            try
            {
                await _accountSecurityService.SetPasswordAsync(userId.Value, stampHash, request);
                return NoContent();
            }
            catch (AccountSecurityException ex)
            {
                return ApiProblem(ex.StatusCode, ex.Title, ex.Message);
            }
        }

        [HttpDelete]
        public async Task<IActionResult> DeleteAccount([FromBody] DeleteAccountRequestDto request)
        {
            var userId = GetUserId();
            var stampHash = GetSecurityStampHash();
            if (!userId.HasValue || string.IsNullOrWhiteSpace(stampHash))
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            try
            {
                await _accountSecurityService.DeleteAccountAsync(userId.Value, stampHash, request);
                return NoContent();
            }
            catch (AccountSecurityException ex)
            {
                return ApiProblem(ex.StatusCode, ex.Title, ex.Message);
            }
        }

        [HttpGet("login-methods")]
        public async Task<ActionResult<LoginMethodsApiDto>> GetLoginMethods()
        {
            var userId = GetUserId();
            var stampHash = GetSecurityStampHash();
            if (!userId.HasValue || string.IsNullOrWhiteSpace(stampHash))
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            try
            {
                return Ok(await _accountOAuthService.GetLoginMethodsAsync(userId.Value, stampHash));
            }
            catch (AccountSecurityException ex)
            {
                return ApiProblem(ex.StatusCode, ex.Title, ex.Message);
            }
        }

        [HttpPost("login-methods/github/start")]
        public async Task<ActionResult<StartAuthenticatedOAuthResponseDto>> StartLinkGitHub(
            [FromBody] StartAuthenticatedOAuthRequestDto request)
        {
            var userId = GetUserId();
            var stampHash = GetSecurityStampHash();
            if (!userId.HasValue || string.IsNullOrWhiteSpace(stampHash))
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            try
            {
                var response = await _accountOAuthService.StartGitHubLinkAsync(
                    userId.Value,
                    stampHash,
                    request,
                    secret => Url.Action("LinkStart", "MobileOAuthApi", new { intent = secret }) ?? $"/api/auth/github/link/start?intent={Uri.EscapeDataString(secret)}");
                return Ok(response);
            }
            catch (AccountSecurityException ex)
            {
                return ApiProblem(ex.StatusCode, ex.Title, ex.Message);
            }
        }

        [HttpPost("login-methods/github/complete")]
        public async Task<IActionResult> CompleteLinkGitHub(
            [FromBody] CompleteAuthenticatedOAuthRequestDto request)
        {
            var userId = GetUserId();
            var stampHash = GetSecurityStampHash();
            if (!userId.HasValue || string.IsNullOrWhiteSpace(stampHash))
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            try
            {
                await _accountOAuthService.CompleteGitHubLinkAsync(userId.Value, stampHash, request);
                return NoContent();
            }
            catch (AccountSecurityException ex)
            {
                return ApiProblem(ex.StatusCode, ex.Title, ex.Message);
            }
        }

        [HttpDelete("login-methods/github")]
        public async Task<IActionResult> UnlinkGitHubLogin([FromBody] ReauthenticationRequestDto request)
        {
            var userId = GetUserId();
            var stampHash = GetSecurityStampHash();
            if (!userId.HasValue || string.IsNullOrWhiteSpace(stampHash))
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            try
            {
                await _accountOAuthService.UnlinkGitHubAsync(userId.Value, stampHash, request);
                return NoContent();
            }
            catch (AccountSecurityException ex)
            {
                return ApiProblem(ex.StatusCode, ex.Title, ex.Message);
            }
        }

        [HttpPost("reauthenticate/github/{actionKind}/start")]
        public async Task<ActionResult<StartAuthenticatedOAuthResponseDto>> StartGitHubReauth(
            string actionKind,
            [FromBody] StartAuthenticatedOAuthRequestDto request)
        {
            var userId = GetUserId();
            var stampHash = GetSecurityStampHash();
            if (!userId.HasValue || string.IsNullOrWhiteSpace(stampHash))
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            var purpose = ResolveReauthPurpose(actionKind);
            if (purpose == null)
                return ApiProblem(StatusCodes.Status400BadRequest, "Invalid Action", "Unsupported reauthentication target.");

            try
            {
                var response = await _accountOAuthService.StartGitHubReauthAsync(
                    userId.Value,
                    stampHash,
                    purpose,
                    request,
                    secret => Url.Action("LinkStart", "MobileOAuthApi", new { intent = secret }) ?? $"/api/auth/github/link/start?intent={Uri.EscapeDataString(secret)}");
                return Ok(response);
            }
            catch (AccountSecurityException ex)
            {
                return ApiProblem(ex.StatusCode, ex.Title, ex.Message);
            }
        }

        [HttpPost("reauthenticate/github/{actionKind}/complete")]
        public async Task<ActionResult<ReauthenticationCodeResponseDto>> CompleteGitHubReauth(
            string actionKind,
            [FromBody] CompleteAuthenticatedOAuthRequestDto request)
        {
            var userId = GetUserId();
            var stampHash = GetSecurityStampHash();
            if (!userId.HasValue || string.IsNullOrWhiteSpace(stampHash))
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            var purpose = ResolveReauthPurpose(actionKind);
            if (purpose == null)
                return ApiProblem(StatusCodes.Status400BadRequest, "Invalid Action", "Unsupported reauthentication target.");

            try
            {
                return Ok(await _accountOAuthService.CompleteGitHubReauthAsync(userId.Value, stampHash, purpose, request));
            }
            catch (AccountSecurityException ex)
            {
                return ApiProblem(ex.StatusCode, ex.Title, ex.Message);
            }
        }

        [HttpPost("github")]
        public Task<ActionResult<UserProfileApiDto>> SyncGitHubProfile([FromBody] SyncGitHubProfileRequestDto request) =>
            WithProfileAsync(userId => _profileService.SyncGitHubProfileAsync(userId, request.GitHubLogin, GetSecurityStampHash()));

        [HttpDelete("github")]
        public Task<ActionResult<UserProfileApiDto>> RemoveGitHubProfile() =>
            WithProfileAsync(userId => _profileService.RemoveGitHubProfileAsync(userId, GetSecurityStampHash()));

        private async Task<ActionResult<UserProfileApiDto>> WithProfileAsync(
            Func<int, Task<UserProfileApiDto>> operation)
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            try
            {
                return Ok(await operation(userId.Value));
            }
            catch (ProfileServiceException ex)
            {
                return ProfileProblem(ex);
            }
        }

        private static string? ResolveReauthPurpose(string actionKind) => actionKind?.Trim().ToLowerInvariant() switch
        {
            "delete-account" => MobileOAuthPurposes.ReauthenticateDeleteAccount,
            "unlink-github" => MobileOAuthPurposes.ReauthenticateUnlinkGitHub,
            "link-github" => MobileOAuthPurposes.ReauthenticateLinkGitHub,
            _ => null
        };

        private ObjectResult ProfileProblem(ProfileServiceException error) =>
            ApiProblem(error.StatusCode, error.StatusCode switch
            {
                StatusCodes.Status401Unauthorized => "Unauthorized",
                StatusCodes.Status403Forbidden => "Forbidden",
                StatusCodes.Status409Conflict => "Conflict",
                StatusCodes.Status413PayloadTooLarge => "Payload Too Large",
                StatusCodes.Status503ServiceUnavailable => "Service Unavailable",
                _ => "Invalid Request"
            }, error.Message);
    }
}
