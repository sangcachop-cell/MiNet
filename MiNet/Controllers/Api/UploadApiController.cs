using Microsoft.AspNetCore.Mvc;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Helpers;
using MiNet.Data.Helpers.Enums;
using MiNet.Data.Services;

namespace MiNet.Controllers.Api
{
    [Route("api/upload")]
    public class UploadApiController : BaseApiController
    {
        private const long MaxUploadBytes = 10 * 1024 * 1024;
        private const long MaxRequestBodyBytes = 12 * 1024 * 1024;
        private const string ChatAttachmentsSubFolder = "attachments/chat";

        private readonly IFilesService _filesService;

        public UploadApiController(IFilesService filesService)
        {
            _filesService = filesService;
        }

        [HttpPost("image")]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(MaxRequestBodyBytes)]
        public async Task<ActionResult<UploadResponseDto>> UploadImage(
            IFormFile? file,
            [FromQuery] string? type = "post")
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            if (!TryParseImageType(type, out var imageType))
            {
                return ApiProblem(
                    StatusCodes.Status400BadRequest,
                    "Invalid Image Type",
                    "Image type must be one of: post, story, profile, cover.");
            }

            if (file == null || file.Length == 0)
                return ApiProblem(StatusCodes.Status400BadRequest, "Bad Request", "No image file uploaded.");

            if (file.Length > MaxUploadBytes)
                return ApiProblem(StatusCodes.Status413PayloadTooLarge, "Payload Too Large", "File size exceeds 10MB limit.");

            string storedPath;
            try
            {
                storedPath = await _filesService.UploadImageAsync(file, imageType);
            }
            catch (ArgumentException ex)
            {
                return ApiProblem(StatusCodes.Status400BadRequest, "Invalid Image", ex.Message);
            }

            var normalizedUrl = ApiUrlHelper.NormalizeRelativePath(storedPath);
            if (string.IsNullOrEmpty(normalizedUrl))
                return ApiProblem(StatusCodes.Status400BadRequest, "Bad Request", "Failed to store uploaded image.");

            return Ok(BuildUploadResponse(normalizedUrl, file));
        }

        [HttpPost("file")]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(MaxRequestBodyBytes)]
        public async Task<ActionResult<UploadResponseDto>> UploadFile(IFormFile? file)
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            if (file == null || file.Length == 0)
                return ApiProblem(StatusCodes.Status400BadRequest, "Bad Request", "No file uploaded.");

            if (file.Length > MaxUploadBytes)
                return ApiProblem(StatusCodes.Status413PayloadTooLarge, "Payload Too Large", "File size exceeds 10MB limit.");

            string storedPath;
            try
            {
                storedPath = await _filesService.UploadFileAsync(file, ChatAttachmentsSubFolder);
            }
            catch (ArgumentException ex)
            {
                return ApiProblem(StatusCodes.Status400BadRequest, "Invalid File", ex.Message);
            }

            var normalizedUrl = ApiUrlHelper.NormalizeRelativePath(storedPath);
            if (string.IsNullOrEmpty(normalizedUrl))
                return ApiProblem(StatusCodes.Status400BadRequest, "Bad Request", "Failed to store uploaded file.");

            return Ok(BuildUploadResponse(normalizedUrl, file));
        }

        private static bool TryParseImageType(string? rawType, out ImageFileType imageType)
        {
            var normalized = string.IsNullOrWhiteSpace(rawType)
                ? "post"
                : rawType.Trim().ToLowerInvariant();

            switch (normalized)
            {
                case "post":
                    imageType = ImageFileType.PostImage;
                    return true;
                case "story":
                    imageType = ImageFileType.StoryImage;
                    return true;
                case "profile":
                    imageType = ImageFileType.ProfilePicture;
                    return true;
                case "cover":
                    imageType = ImageFileType.CoverImage;
                    return true;
                default:
                    imageType = default;
                    return false;
            }
        }

        private static UploadResponseDto BuildUploadResponse(string normalizedUrl, IFormFile file)
        {
            var safeFileName = Path.GetFileName((file.FileName ?? string.Empty).Replace('\\', '/'));

            return new UploadResponseDto
            {
                Url = normalizedUrl,
                FileName = safeFileName,
                Size = file.Length,
                ContentType = string.IsNullOrWhiteSpace(file.ContentType)
                    ? "application/octet-stream"
                    : file.ContentType
            };
        }
    }
}
