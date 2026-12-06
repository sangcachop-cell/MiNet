using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Services;

namespace MiNet.Controllers.Api
{
    [Route("api/favorites")]
    [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme, Roles = AppRoles.User)]
    public class FavoritesApiController : BaseApiController
    {
        private readonly IPostsService _postsService;

        public FavoritesApiController(IPostsService postsService)
        {
            _postsService = postsService;
        }

        [HttpGet]
        public async Task<ActionResult<PagedResponseDto<PostApiDto>>> GetFavorites(
            [FromQuery] int skip = 0, [FromQuery] int take = 20)
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            skip = Math.Max(0, skip);
            take = take < 1 ? 20 : Math.Min(take, 50);
            var page = await _postsService.GetFavoritedPostsPageAsync(userId.Value, skip, take);
            return Ok(new PagedResponseDto<PostApiDto>
            {
                Items = page.Items.Select(post => PostApiMapper.ToDto(post, userId.Value, includeComments: false)).ToList(),
                TotalCount = page.TotalCount,
                Skip = skip,
                Take = take
            });
        }
    }
}
