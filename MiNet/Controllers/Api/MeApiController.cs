using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Helpers;
using MiNet.Data.Models;
using MiNet.Data.Services;

namespace MiNet.Controllers.Api
{
    [Route("api/me")]
    public class MeApiController : BaseApiController
    {
        private readonly IUsersService _usersService;
        private readonly UserManager<User> _userManager;

        public MeApiController(IUsersService usersService, UserManager<User> userManager)
        {
            _usersService = usersService;
            _userManager = userManager;
        }

        [HttpGet]
        public async Task<ActionResult<UserProfileApiDto>> GetMe()
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            var user = await _usersService.GetUser(userId.Value);
            if (user.Id == 0 || user.IsDeleted)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "User account was not found.");

            if (await _userManager.IsLockedOutAsync(user))
                return ApiProblem(StatusCodes.Status403Forbidden, "Account Locked", "Your account is currently locked.");

            var languages = await _usersService.GetUserLanguagesAsync(userId.Value);
            var roles = await _userManager.GetRolesAsync(user);

            var dto = new UserProfileApiDto
            {
                Id = user.Id,
                Name = user.Name ?? string.Empty,
                Email = user.Email,
                UserName = user.UserName,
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

            return Ok(dto);
        }
    }
}
