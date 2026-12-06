using Microsoft.AspNetCore.Mvc;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Services;

namespace MiNet.Controllers.Api
{
    [Route("api/me")]
    public class MeApiController : BaseApiController
    {
        private readonly IProfileService _profileService;

        public MeApiController(IProfileService profileService)
        {
            _profileService = profileService;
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
            WithProfileAsync(userId => _profileService.UpdateAvatarAsync(userId, image));

        [HttpPut("password")]
        public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequestDto request)
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            try
            {
                await _profileService.ChangePasswordAsync(userId.Value, request);
                return NoContent();
            }
            catch (ProfileServiceException ex)
            {
                return ProfileProblem(ex);
            }
        }

        [HttpPost("github")]
        public Task<ActionResult<UserProfileApiDto>> SyncGitHubProfile([FromBody] SyncGitHubProfileRequestDto request) =>
            WithProfileAsync(userId => _profileService.SyncGitHubProfileAsync(userId, request.GitHubLogin));

        [HttpDelete("github")]
        public Task<ActionResult<UserProfileApiDto>> RemoveGitHubProfile() =>
            WithProfileAsync(userId => _profileService.RemoveGitHubProfileAsync(userId));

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
