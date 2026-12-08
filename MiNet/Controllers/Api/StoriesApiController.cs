using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Helpers.Enums;
using MiNet.Data.Services;

namespace MiNet.Controllers.Api
{
    [Route("api/stories")]
    [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme, Roles = AppRoles.User)]
    public class StoriesApiController(IStoriesService stories, IFilesService files,
        ILogger<StoriesApiController> logger) : BaseApiController
    {
        private const long MaxImageBytes = 10 * 1024 * 1024;
        private const long MaxRequestBytes = 12 * 1024 * 1024;

        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<ActionResult<List<StoryApiDto>>> GetStories()
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(401, "Unauthorized", "Invalid user token.");
            return Ok(await stories.GetApiStoriesAsync(userId.Value));
        }

        [HttpPost]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(MaxRequestBytes)]
        public async Task<ActionResult<StoryApiDto>> CreateStory([FromForm] IFormFile? image)
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(401, "Unauthorized", "Invalid user token.");
            if (image == null || image.Length == 0)
                return ApiProblem(400, "Invalid Image", "Please select an image for your story.");
            if (image.Length > MaxImageBytes)
                return ApiProblem(413, "Payload Too Large", "Image exceeds the 10MB limit.");

            string? storedPath = null;
            var saved = false;
            try
            {
                storedPath = await files.UploadImageAsync(image, ImageFileType.StoryImage);
                if (string.IsNullOrWhiteSpace(storedPath))
                    return ApiProblem(400, "Invalid Image", "Failed to store the story image.");
                var dto = await stories.CreateApiStoryAsync(userId.Value, storedPath);
                if (dto == null)
                    return ApiProblem(401, "Unauthorized", "Your account is no longer available.");
                saved = true;
                return Created("/api/stories", dto);
            }
            catch (ArgumentException ex)
            {
                return ApiProblem(400, "Invalid Image", ex.Message);
            }
            finally
            {
                if (!saved && !string.IsNullOrWhiteSpace(storedPath))
                {
                    try { await files.DeleteUploadedImageAsync(storedPath, ImageFileType.StoryImage); }
                    catch (Exception ex) { logger.LogWarning(ex, "Failed to clean up an unsaved story image."); }
                }
            }
        }

        [HttpDelete("{id:int}")]
        public async Task<IActionResult> DeleteStory(int id)
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(401, "Unauthorized", "Invalid user token.");
            var result = await stories.DeleteStoryAsync(id, userId.Value);
            return result switch
            {
                DeleteStoryResult.Deleted => NoContent(),
                DeleteStoryResult.Forbidden => ApiProblem(403, "Forbidden", "You can only delete your own stories."),
                _ => ApiProblem(404, "Not Found", "The story was not found.")
            };
        }
    }
}
