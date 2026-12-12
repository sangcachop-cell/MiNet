using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Helpers;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Services;

namespace MiNet.Controllers.Api
{
    [Route("api/bookmarks")]
    [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme, Roles = AppRoles.User)]
    public class BookmarksApiController : BaseApiController
    {
        private readonly IRepoBookmarksService _repoBookmarksService;

        public BookmarksApiController(IRepoBookmarksService repoBookmarksService)
        {
            _repoBookmarksService = repoBookmarksService;
        }

        [HttpGet]
        public async Task<ActionResult<List<RepoBookmarkApiDto>>> GetBookmarks()
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            var bookmarks = await _repoBookmarksService.GetUserBookmarksAsync(userId.Value);
            var dtos = bookmarks.Select(b => new RepoBookmarkApiDto
            {
                Id = b.Id,
                RepoFullName = b.RepoFullName,
                RepoHtmlUrl = b.RepoHtmlUrl,
                OwnerAvatarUrl = ApiUrlHelper.NormalizeRelativePath(b.OwnerAvatarUrl),
                Description = b.Description,
                Language = b.Language,
                Stars = b.Stars,
                DateCreated = b.DateCreated
            }).ToList();

            return Ok(dtos);
        }

        [HttpPost]
        public async Task<ActionResult<BookmarkToggleResponseDto>> ToggleBookmark([FromBody] BookmarkRepoRequestDto request)
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            if (!ExploreApiController.TryBuildRepo(
                request.RepoFullName,
                request.RepoHtmlUrl,
                request.OwnerAvatarUrl,
                request.Description,
                request.Language,
                request.Stars,
                0,
                out var repo))
            {
                return ApiProblem(StatusCodes.Status400BadRequest, "Bad Request", "That repository data is not valid.");
            }

            bool isSaved;
            try
            {
                isSaved = await _repoBookmarksService.ToggleAsync(userId.Value, repo);
            }
            catch (DbUpdateException)
            {
                isSaved = await _repoBookmarksService.IsBookmarkedAsync(userId.Value, repo.FullName);
            }

            return Ok(new BookmarkToggleResponseDto
            {
                IsSaved = isSaved,
                RepoFullName = repo.FullName
            });
        }

        [HttpDelete]
        public async Task<IActionResult> RemoveBookmark([FromQuery] string? repoFullName)
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            if (string.IsNullOrWhiteSpace(repoFullName))
                return ApiProblem(StatusCodes.Status400BadRequest, "Bad Request", "repoFullName query parameter is required.");

            var removed = await _repoBookmarksService.RemoveAsync(userId.Value, repoFullName.Trim());
            if (!removed)
                return ApiProblem(StatusCodes.Status404NotFound, "Not Found", "Bookmark was not found.");

            return NoContent();
        }
    }
}
