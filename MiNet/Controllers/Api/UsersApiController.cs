using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Services;

namespace MiNet.Controllers.Api
{
    [Route("api/users")]
    [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme, Roles = AppRoles.User)]
    public class UsersApiController : BaseApiController
    {
        private readonly IUsersService _usersService;
        private readonly IProfileService _profileService;

        public UsersApiController(IUsersService usersService, IProfileService profileService)
        {
            _usersService = usersService;
            _profileService = profileService;
        }

        [HttpGet("{id:int}")]
        public async Task<ActionResult<PublicUserProfileApiDto>> GetUser(int id)
        {
            var viewerUserId = GetUserId();
            if (!viewerUserId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            var profile = await _profileService.GetPublicProfileAsync(id, viewerUserId.Value);
            if (profile == null)
                return ApiProblem(StatusCodes.Status404NotFound, "Not Found", "User was not found.");

            return Ok(PublicUserApiMapper.Sanitize(profile));
        }

        [HttpGet("{id:int}/posts")]
        public async Task<ActionResult<PagedResponseDto<PostApiDto>>> GetUserPosts(int id,
            [FromQuery] int skip = 0, [FromQuery] int take = 20)
        {
            var viewerUserId = GetUserId();
            if (!viewerUserId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            if (await _profileService.GetPublicProfileAsync(id, viewerUserId.Value) == null)
                return ApiProblem(StatusCodes.Status404NotFound, "Not Found", "User was not found.");

            skip = Math.Max(0, skip);
            take = take < 1 ? 20 : Math.Min(take, 50);
            var page = await _usersService.GetUserPostsPageAsync(id, viewerUserId.Value, skip, take);
            return Ok(new PagedResponseDto<PostApiDto>
            {
                Items = page.Items.Select(post => PostApiMapper.ToDto(post, viewerUserId.Value, includeComments: false)).ToList(),
                TotalCount = page.TotalCount,
                Skip = skip,
                Take = take
            });
        }
    }
}
