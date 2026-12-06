using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Services;

namespace MiNet.Controllers.Api
{
    [Route("api/search")]
    [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme, Roles = AppRoles.User)]
    public class SearchApiController : BaseApiController
    {
        private readonly ISearchService _searchService;

        public SearchApiController(ISearchService searchService)
        {
            _searchService = searchService;
        }

        [HttpGet]
        public async Task<ActionResult<SearchResponseApiDto>> Search([FromQuery] string? q = null,
            [FromQuery] string? hashtag = null, [FromQuery] string? type = "all",
            [FromQuery] int skip = 0, [FromQuery] int take = 20,
            [FromQuery] int? postsSkip = null, [FromQuery] int? usersSkip = null)
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            type = type?.Trim().ToLowerInvariant() ?? "all";
            if (type is not ("all" or "posts" or "users" or "hashtags"))
                return ApiProblem(StatusCodes.Status400BadRequest, "Invalid Request",
                    "Search type must be all, posts, users, or hashtags.");

            skip = Math.Max(0, skip);
            var effectivePostsSkip = Math.Max(0, postsSkip ?? skip);
            var effectiveUsersSkip = Math.Max(0, usersSkip ?? skip);
            take = take < 1 ? 20 : Math.Min(take, 50);
            try
            {
                if (type == "hashtags" && string.IsNullOrWhiteSpace(hashtag))
                {
                    hashtag = q;
                    q = null;
                }
                var filters = SearchService.NormalizeFilters(q, hashtag);
                var response = new SearchResponseApiDto
                {
                    Query = filters.Query,
                    Hashtag = filters.Hashtag,
                    Posts = new PagedResponseDto<PostApiDto> { Skip = effectivePostsSkip, Take = take },
                    Users = new PagedResponseDto<PublicUserSummaryApiDto> { Skip = effectiveUsersSkip, Take = take }
                };

                if (type is "all" or "posts" or "hashtags")
                {
                    var page = await _searchService.SearchPostsAsync(userId.Value, filters.Query,
                        filters.Hashtag, effectivePostsSkip, take);
                    response.Posts.Items = page.Items.Select(post => PostApiMapper.ToDto(post, userId.Value, includeComments: false)).ToList();
                    response.Posts.TotalCount = page.TotalCount;
                }
                if ((type is "all" or "users") && filters.Hashtag == null)
                {
                    response.Users = await _searchService.SearchUsersAsync(filters.Query, effectiveUsersSkip, take);
                    response.Users.Items = response.Users.Items.Select(user => PublicUserApiMapper.Sanitize(user)).ToList();
                }

                return Ok(response);
            }
            catch (ArgumentException ex)
            {
                return ApiProblem(StatusCodes.Status400BadRequest, "Invalid Request", ex.Message);
            }
        }
    }
}
