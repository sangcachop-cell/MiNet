using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Helpers;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Helpers.Enums;
using MiNet.Data.Models;
using MiNet.Data.Services;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MiNet.Controllers.Api
{
    [Route("api")]
    [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme, Roles = AppRoles.User)]
    public class PostsApiController : BaseApiController
    {
        private static readonly Regex AllowedPostImagePath =
            new(@"^/images/posts/[A-Za-z0-9._-]+\.(jpg|jpeg|png|gif|webp)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private readonly IPostsService _postsService;
        private readonly IHashtagsService _hashtagsService;
        private readonly INotificationsService _notificationsService;
        private readonly IFilesService _filesService;

        public PostsApiController(
            IPostsService postsService,
            IHashtagsService hashtagsService,
            INotificationsService notificationsService,
            IFilesService filesService)
        {
            _postsService = postsService;
            _hashtagsService = hashtagsService;
            _notificationsService = notificationsService;
            _filesService = filesService;
        }

        [HttpGet("posts/{id:int}")]
        public async Task<ActionResult<PostApiDto>> GetPost(int id)
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            var post = await _postsService.GetPostByIdAsync(id);
            if (post == null || post.IsDeleted || post.Reports.Count >= 5)
                return ApiProblem(StatusCodes.Status404NotFound, "Not Found", "Post was not found.");

            if (post.IsPrivate && post.UserId != userId.Value)
                return ApiProblem(StatusCodes.Status403Forbidden, "Forbidden", "You do not have permission to view this private post.");

            return Ok(PostApiMapper.ToDto(post, userId.Value));
        }

        [HttpPost("posts")]
        [RequestSizeLimit(12 * 1024 * 1024)]
        public async Task<ActionResult<PostApiDto>> CreatePost()
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            if (Request.HasFormContentType)
            {
                var form = await Request.ReadFormAsync(HttpContext.RequestAborted);
                var trimmedContent = form["content"].ToString().Trim();
                if (trimmedContent.Length > 10000)
                    return ApiProblem(StatusCodes.Status400BadRequest, "Bad Request", "Post content exceeds the 10,000 character limit.");

                var image = form.Files.GetFile("image");
                string? uploadedPath = null;
                if (image != null && image.Length > 0)
                {
                    if (image.Length > 10 * 1024 * 1024)
                        return ApiProblem(StatusCodes.Status413PayloadTooLarge, "Payload Too Large", "Image exceeds the 10 MB upload limit.");

                    try
                    {
                        uploadedPath = await _filesService.UploadImageAsync(image, ImageFileType.PostImage);
                    }
                    catch (ArgumentException ex)
                    {
                        return ApiProblem(StatusCodes.Status400BadRequest, "Invalid Image", ex.Message);
                    }
                }

                if (string.IsNullOrWhiteSpace(trimmedContent) && string.IsNullOrWhiteSpace(uploadedPath))
                    return ApiProblem(StatusCodes.Status400BadRequest, "Bad Request", "Post content or an image is required.");

                return await CreatePostCoreAsync(userId.Value, trimmedContent, uploadedPath);
            }

            if (Request.ContentType == null ||
                !Request.ContentType.Contains("application/json", StringComparison.OrdinalIgnoreCase))
            {
                return ApiProblem(
                    StatusCodes.Status415UnsupportedMediaType,
                    "Unsupported Media Type",
                    "Content-Type must be application/json or multipart/form-data.");
            }

            CreatePostRequestDto? request;
            try
            {
                request = await Request.ReadFromJsonAsync<CreatePostRequestDto>(HttpContext.RequestAborted);
            }
            catch (JsonException)
            {
                return ApiProblem(StatusCodes.Status400BadRequest, "Bad Request", "Invalid JSON payload.");
            }

            if (request == null)
                return ApiProblem(StatusCodes.Status400BadRequest, "Bad Request", "Request body is required.");

            var content = request.Content?.Trim() ?? string.Empty;
            if (content.Length > 10000)
                return ApiProblem(StatusCodes.Status400BadRequest, "Bad Request", "Post content exceeds the 10,000 character limit.");

            string? imageUrl = null;
            if (!string.IsNullOrWhiteSpace(request.ImageUrl))
            {
                if (request.ImageUrl.Length > 500)
                    return ApiProblem(StatusCodes.Status400BadRequest, "Invalid ImageUrl", "ImageUrl exceeds the 500 character limit.");

                var normalized = ApiUrlHelper.NormalizeRelativePath(request.ImageUrl);
                if (normalized == null ||
                    normalized.Contains("..") ||
                    !AllowedPostImagePath.IsMatch(normalized))
                {
                    return ApiProblem(
                        StatusCodes.Status400BadRequest,
                        "Invalid ImageUrl",
                        "ImageUrl must be a valid image path under /images/posts/ (.jpg, .jpeg, .png, .gif, .webp).");
                }
                imageUrl = normalized.TrimStart('/');
            }

            if (string.IsNullOrWhiteSpace(content) && string.IsNullOrWhiteSpace(imageUrl))
                return ApiProblem(StatusCodes.Status400BadRequest, "Bad Request", "Post content or an image is required.");

            return await CreatePostCoreAsync(userId.Value, content, imageUrl);
        }

        [HttpPut("posts/{id:int}")]
        public async Task<ActionResult<PostApiDto>> UpdatePost(int id, [FromBody] UpdatePostRequestDto request)
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            var existing = await _postsService.GetPostByIdAsync(id);
            if (existing == null || existing.IsDeleted || existing.Reports.Count >= 5)
                return ApiProblem(StatusCodes.Status404NotFound, "Not Found", "Post was not found.");

            if (existing.UserId != userId.Value)
                return ApiProblem(StatusCodes.Status403Forbidden, "Forbidden", "You can only edit your own posts.");

            try
            {
                var updated = await _postsService.UpdatePostContentAsync(id, userId.Value, request.Content);
                if (updated == null || updated.IsDeleted || updated.Reports.Count >= 5)
                    return ApiProblem(StatusCodes.Status404NotFound, "Not Found", "Post was not found.");

                return Ok(PostApiMapper.ToDto(updated, userId.Value));
            }
            catch (ArgumentException ex)
            {
                return ApiProblem(StatusCodes.Status400BadRequest, "Invalid Post", ex.Message);
            }
        }

        [HttpDelete("posts/{id:int}")]
        public async Task<IActionResult> DeletePost(int id)
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            var existing = await _postsService.GetPostByIdAsync(id);
            if (existing == null || existing.IsDeleted)
                return ApiProblem(StatusCodes.Status404NotFound, "Not Found", "Post was not found.");

            if (existing.UserId != userId.Value)
                return ApiProblem(StatusCodes.Status403Forbidden, "Forbidden", "You can only delete your own posts.");

            var removed = await _postsService.RemovePostAsync(id);
            if (removed != null && !string.IsNullOrWhiteSpace(removed.Content))
                await _hashtagsService.ProcessHashtagsForRemovedPostAsync(removed.Content);

            return NoContent();
        }

        [HttpPost("posts/{id:int}/like")]
        public async Task<ActionResult<ToggleResultDto>> ToggleLike(int id)
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            var post = await _postsService.GetPostByIdAsync(id);
            if (post == null || post.IsDeleted || post.Reports.Count >= 5)
                return ApiProblem(StatusCodes.Status404NotFound, "Not Found", "Post was not found.");

            if (post.IsPrivate && post.UserId != userId.Value)
                return ApiProblem(StatusCodes.Status403Forbidden, "Forbidden", "You cannot interact with another user's private post.");

            try
            {
                var result = await _postsService.TogglePostLikeAsync(id, userId.Value);
                if (result.SendNotification && userId.Value != post.UserId)
                {
                    var userName = GetUserFullName() ?? "Someone";
                    await _notificationsService.AddNewNotificationAsync(post.UserId, NotificationType.Like, userName, id);
                }
            }
            catch (DbUpdateException)
            {
                // Concurrent double-tap on composite key (PostId, UserId); fall through and return latest state
            }

            var updated = await _postsService.GetPostByIdAsync(id);
            if (updated == null || updated.IsDeleted || updated.Reports.Count >= 5)
                return ApiProblem(StatusCodes.Status404NotFound, "Not Found", "Post was not found.");

            return Ok(new ToggleResultDto
            {
                IsActive = updated.Likes.Any(l => l.UserId == userId.Value),
                Count = updated.Likes.Count
            });
        }

        [HttpPost("posts/{id:int}/favorite")]
        public async Task<ActionResult<ToggleResultDto>> ToggleFavorite(int id)
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            var post = await _postsService.GetPostByIdAsync(id);
            if (post == null || post.IsDeleted || post.Reports.Count >= 5)
                return ApiProblem(StatusCodes.Status404NotFound, "Not Found", "Post was not found.");

            if (post.IsPrivate && post.UserId != userId.Value)
                return ApiProblem(StatusCodes.Status403Forbidden, "Forbidden", "You cannot interact with another user's private post.");

            try
            {
                var result = await _postsService.TogglePostFavoriteAsync(id, userId.Value);
                if (result.SendNotification && userId.Value != post.UserId)
                {
                    var userName = GetUserFullName() ?? "Someone";
                    await _notificationsService.AddNewNotificationAsync(post.UserId, NotificationType.Favorite, userName, id);
                }
            }
            catch (DbUpdateException)
            {
                // Concurrent double-tap on composite key (PostId, UserId); fall through and return latest state
            }

            var updated = await _postsService.GetPostByIdAsync(id);
            if (updated == null || updated.IsDeleted || updated.Reports.Count >= 5)
                return ApiProblem(StatusCodes.Status404NotFound, "Not Found", "Post was not found.");

            return Ok(new ToggleResultDto
            {
                IsActive = updated.Favorites.Any(f => f.UserId == userId.Value),
                Count = updated.Favorites.Count
            });
        }

        [HttpPost("posts/{id:int}/comments")]
        public async Task<ActionResult<PostCommentApiDto>> AddComment(int id, [FromBody] CreateCommentRequestDto request)
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            var content = request.Content.Trim();
            if (string.IsNullOrWhiteSpace(content))
                return ApiProblem(StatusCodes.Status400BadRequest, "Bad Request", "Comment content cannot be empty.");

            var post = await _postsService.GetPostByIdAsync(id);
            if (post == null || post.IsDeleted || post.Reports.Count >= 5)
                return ApiProblem(StatusCodes.Status404NotFound, "Not Found", "Post was not found.");

            if (post.IsPrivate && post.UserId != userId.Value)
                return ApiProblem(StatusCodes.Status403Forbidden, "Forbidden", "You cannot comment on another user's private post.");

            var now = DateTime.Now;
            var comment = new Comment
            {
                UserId = userId.Value,
                PostId = id,
                Content = content,
                DateCreated = now,
                DateUpdated = now
            };

            await _postsService.AddPostCommentAsync(comment);

            if (userId.Value != post.UserId)
            {
                var userName = GetUserFullName() ?? "Someone";
                await _notificationsService.AddNewNotificationAsync(post.UserId, NotificationType.Comment, userName, id);
            }

            var saved = await _postsService.GetCommentByIdAsync(comment.Id);
            return StatusCode(StatusCodes.Status201Created, PostApiMapper.ToCommentDto(saved ?? comment));
        }

        [HttpDelete("comments/{id:int}")]
        public async Task<IActionResult> DeleteComment(int id)
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            var comment = await _postsService.GetCommentByIdAsync(id);
            if (comment == null)
                return ApiProblem(StatusCodes.Status404NotFound, "Not Found", "Comment was not found.");

            var post = await _postsService.GetPostByIdAsync(comment.PostId);
            if (post == null || post.IsDeleted || post.Reports.Count >= 5)
                return ApiProblem(StatusCodes.Status404NotFound, "Not Found", "Comment was not found.");

            if (post.IsPrivate && post.UserId != userId.Value)
                return ApiProblem(StatusCodes.Status403Forbidden, "Forbidden", "You do not have permission to access this post.");

            if (comment.UserId != userId.Value && post.UserId != userId.Value)
                return ApiProblem(StatusCodes.Status403Forbidden, "Forbidden", "You can only delete your own comments or comments on your posts.");

            await _postsService.RemovePostCommentAsync(id);
            return NoContent();
        }

        [HttpPost("posts/{id:int}/report")]
        public async Task<IActionResult> ReportPost(int id)
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            var post = await _postsService.GetPostByIdAsync(id);
            if (post == null || post.IsDeleted || post.Reports.Count >= 5)
                return ApiProblem(StatusCodes.Status404NotFound, "Not Found", "Post was not found.");

            if (post.IsPrivate && post.UserId != userId.Value)
                return ApiProblem(StatusCodes.Status403Forbidden, "Forbidden", "You cannot report another user's private post.");

            if (post.UserId == userId.Value)
                return ApiProblem(StatusCodes.Status400BadRequest, "Bad Request", "You cannot report your own post.");

            if (await _postsService.HasUserReportedPostAsync(id, userId.Value))
                return ApiProblem(StatusCodes.Status409Conflict, "Conflict", "You have already reported this post.");

            try
            {
                var result = await _postsService.ReportPostAsync(id, userId.Value);
                if (result == PostReportResult.AlreadyReported)
                    return ApiProblem(StatusCodes.Status409Conflict, "Conflict", "You have already reported this post.");
                if (result == PostReportResult.PostUnavailable)
                    return ApiProblem(StatusCodes.Status404NotFound, "Not Found", "Post was not found.");
                return NoContent();
            }
            catch (DbUpdateException)
            {
                return ApiProblem(StatusCodes.Status409Conflict, "Conflict", "You have already reported this post.");
            }
        }

        [HttpPost("posts/{id:int}/visibility")]
        public async Task<ActionResult<PostApiDto>> ToggleVisibility(int id)
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            var post = await _postsService.GetPostByIdAsync(id);
            if (post == null || post.IsDeleted || post.Reports.Count >= 5)
                return ApiProblem(StatusCodes.Status404NotFound, "Not Found", "Post was not found.");

            if (post.UserId != userId.Value)
                return ApiProblem(StatusCodes.Status403Forbidden, "Forbidden", "You can only change visibility on your own posts.");

            await _postsService.TogglePostVisibilityAsync(id, userId.Value);
            var updated = await _postsService.GetPostByIdAsync(id);
            if (updated == null || updated.IsDeleted || updated.Reports.Count >= 5)
                return ApiProblem(StatusCodes.Status404NotFound, "Not Found", "Post was not found.");

            return Ok(PostApiMapper.ToDto(updated, userId.Value));
        }

        private async Task<ActionResult<PostApiDto>> CreatePostCoreAsync(int userId, string content, string? imageUrl)
        {
            var now = DateTime.Now;
            var newPost = new Post
            {
                Content = content,
                ImageUrl = imageUrl,
                DateCreated = now,
                DateUpdate = now,
                NrOfReports = 0,
                UserId = userId
            };

            var created = await _postsService.CreatePostAsync(newPost);
            if (!string.IsNullOrWhiteSpace(content))
                await _hashtagsService.ProcessHashtagsForNewPostAsync(content);

            var hydrated = await _postsService.GetPostByIdAsync(created.Id);
            return StatusCode(StatusCodes.Status201Created, PostApiMapper.ToDto(hydrated ?? created, userId));
        }
    }
}
