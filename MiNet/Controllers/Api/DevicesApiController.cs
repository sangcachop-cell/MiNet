using Microsoft.AspNetCore.Mvc;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Models;
using MiNet.Data.Services;

namespace MiNet.Controllers.Api
{
    [Route("api/devices")]
    public class DevicesApiController : BaseApiController
    {
        private static readonly HashSet<string> AllowedPlatforms = new(StringComparer.OrdinalIgnoreCase)
        {
            "android",
            "ios",
            "web"
        };

        private readonly IDeviceTokensService _deviceTokensService;

        public DevicesApiController(IDeviceTokensService deviceTokensService)
        {
            _deviceTokensService = deviceTokensService;
        }

        [HttpGet]
        public async Task<ActionResult<List<DeviceTokenApiDto>>> GetDevices()
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            var devices = await _deviceTokensService.GetUserTokensAsync(userId.Value);
            return Ok(devices.Select(MapToDto).ToList());
        }

        [HttpPost("register")]
        public async Task<ActionResult<DeviceTokenApiDto>> RegisterDevice([FromBody] RegisterDeviceRequestDto request)
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            var trimmedToken = (request.Token ?? string.Empty).Trim();
            if (trimmedToken.Length < 10 || trimmedToken.Length > 512)
            {
                return ApiProblem(
                    StatusCodes.Status400BadRequest,
                    "Invalid Device Token",
                    "Device token must be between 10 and 512 characters.");
            }

            if (trimmedToken.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
            {
                return ApiProblem(
                    StatusCodes.Status400BadRequest,
                    "Invalid Device Token",
                    "Device token cannot contain whitespace or control characters.");
            }

            if (request.RegistrationSequence <= 0)
            {
                return ApiProblem(
                    StatusCodes.Status400BadRequest,
                    "Invalid Registration Sequence",
                    "Device registration sequence must be greater than zero.");
            }

            var normalizedPlatform = (request.Platform ?? string.Empty).Trim().ToLowerInvariant();
            if (!AllowedPlatforms.Contains(normalizedPlatform))
            {
                return ApiProblem(
                    StatusCodes.Status400BadRequest,
                    "Invalid Platform",
                    "Platform must be one of: android, ios, web.");
            }

            try
            {
                var saved = await _deviceTokensService.RegisterOrUpdateAsync(
                    userId.Value,
                    trimmedToken,
                    normalizedPlatform,
                    request.DeviceName,
                    request.RegistrationSequence,
                    GetSecurityStampHash());

                return Ok(MapToDto(saved));
            }
            catch (DeviceTokenRegistrationConflictException)
            {
                return ApiProblem(
                    StatusCodes.Status409Conflict,
                    "Stale Device Registration",
                    "A newer device token registration is already active.");
            }
        }

        [HttpPost("unregister")]
        public async Task<IActionResult> UnregisterDevice([FromBody] UnregisterDeviceRequestDto request)
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            var trimmedToken = (request.Token ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(trimmedToken))
            {
                return ApiProblem(
                    StatusCodes.Status400BadRequest,
                    "Invalid Device Token",
                    "Device token is required.");
            }

            if (request.RegistrationSequence <= 0)
                return ApiProblem(StatusCodes.Status400BadRequest, "Invalid Registration Sequence", "Device registration sequence must be greater than zero.");

            try
            {
                var removed = await _deviceTokensService.UnregisterAsync(
                    userId.Value, trimmedToken, request.RegistrationSequence, GetSecurityStampHash());
                if (!removed)
                {
                    return ApiProblem(
                        StatusCodes.Status404NotFound,
                        "Not Found",
                        "Device token was not found.");
                }

                return NoContent();
            }
            catch (DeviceTokenRegistrationConflictException)
            {
                return ApiProblem(StatusCodes.Status409Conflict, "Stale Device Registration", "A newer device token registration is already active.");
            }
        }

        [HttpDelete("{id:int}")]
        public async Task<IActionResult> DeleteDevice(int id)
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            try
            {
                if (!await _deviceTokensService.UnregisterByIdAsync(userId.Value, id, GetSecurityStampHash()))
                    return ApiProblem(StatusCodes.Status404NotFound, "Not Found", "Device token was not found.");

                return NoContent();
            }
            catch (DeviceTokenRegistrationConflictException)
            {
                return ApiProblem(StatusCodes.Status409Conflict, "Stale Device Registration", "A newer device token registration is already active.");
            }
        }

        private static DeviceTokenApiDto MapToDto(DeviceToken device)
        {
            var token = device.Token ?? string.Empty;
            var suffix = token.Length <= 8 ? token : token[^8..];

            return new DeviceTokenApiDto
            {
                Id = device.Id,
                Platform = device.Platform,
                DeviceName = device.DeviceName,
                TokenSuffix = suffix,
                DateCreated = device.DateCreated,
                LastUsedAt = device.LastUsedAt
            };
        }
    }
}
