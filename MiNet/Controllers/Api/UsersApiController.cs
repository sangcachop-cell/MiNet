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

        public UsersApiController(IUsersService usersService)
        {
            _usersService = usersService;
        }

        [HttpGet("{id:int}/posts")]
        public async Task<ActionResult<List<PostApiDto>>> GetUserPosts(int id)
        {
            var currentUserId = GetUserId();
            if (!currentUserId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            var targetUser = await _usersService.GetUser(id);
            if (targetUser.Id == 0 || targetUser.IsDeleted)
                return ApiProblem(StatusCodes.Status404NotFound, "Not Found", "User was not found.");

            var posts = await _usersService.GetUserPosts(id);
            var visiblePosts = id == currentUserId.Value
                ? posts
                : posts.Where(p => !p.IsPrivate).ToList();

            return Ok(visiblePosts.Select(p => PostApiMapper.ToDto(p, currentUserId.Value)).ToList());
        }
    }
}
