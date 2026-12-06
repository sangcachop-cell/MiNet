using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Services;

namespace MiNet.Controllers.Api
{
    [Route("api/hashtags")]
    [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme, Roles = AppRoles.User)]
    public class HashtagsApiController : BaseApiController
    {
        private readonly IHashtagsService _hashtagsService;

        public HashtagsApiController(IHashtagsService hashtagsService)
        {
            _hashtagsService = hashtagsService;
        }

        [HttpGet("trending")]
        public async Task<ActionResult<List<TrendingHashtagDto>>> GetTrending([FromQuery] int take = 10)
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            take = Math.Clamp(take, 1, 50);
            var hashtags = await _hashtagsService.GetTrendingHashtagsAsync(take);
            var dtos = hashtags.Select(h => new TrendingHashtagDto
            {
                Name = h.Name,
                Count = h.Count
            }).ToList();

            return Ok(dtos);
        }
    }
}
