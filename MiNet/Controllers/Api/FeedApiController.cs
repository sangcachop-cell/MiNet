using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiNet.Data.Dtos;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Helpers;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Services;

namespace MiNet.Controllers.Api
{
    [Route("api/feed")]
    [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme, Roles = AppRoles.User)]
    public class FeedApiController : BaseApiController
    {
        private readonly IPostsService _postsService;

        public FeedApiController(IPostsService postsService)
        {
            _postsService = postsService;
        }

        [HttpGet]
        public async Task<ActionResult<PagedResponseDto<PostApiDto>>> GetFeed(
            [FromQuery] string? language = null,
            [FromQuery] int skip = 0,
            [FromQuery] int take = 20)
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            if (skip < 0) skip = 0;
            if (take < 1) take = 20;
            if (take > 50) take = 50;

            var selectedLanguage = PostLanguage.Normalize(language);
            var page = await _postsService.GetFeedPageAsync(userId.Value, selectedLanguage, skip, take);

            var response = new PagedResponseDto<PostApiDto>
            {
                Items = page.Items.Select(p => PostApiMapper.ToDto(p, userId.Value, includeComments: false)).ToList(),
                Skip = skip,
                Take = take,
                TotalCount = page.TotalCount
            };

            return Ok(response);
        }

        [HttpGet("languages")]
        public async Task<ActionResult<List<PostLanguageFacet>>> GetFeedLanguages()
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            var languages = await _postsService.GetFeedLanguagesAsync(userId.Value);
            return Ok(languages);
        }
    }
}
