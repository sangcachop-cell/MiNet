using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Services;

namespace MiNet.Controllers.Api
{
    [Route("api/notifications")]
    [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme, Roles = AppRoles.User)]
    public class NotificationsApiController : BaseApiController
    {
        private readonly INotificationsService _notificationsService;

        public NotificationsApiController(INotificationsService notificationsService)
        {
            _notificationsService = notificationsService;
        }

        [HttpGet]
        public async Task<ActionResult<NotificationsResponseApiDto>> GetNotifications(
            [FromQuery] int skip = 0, [FromQuery] int take = 20)
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            skip = Math.Max(0, skip);
            take = take < 1 ? 20 : Math.Min(take, 50);
            return Ok(await _notificationsService.GetNotificationsPageAsync(userId.Value, skip, take));
        }

        [HttpPost("read-all")]
        public async Task<ActionResult<MarkAllNotificationsReadResponseDto>> MarkAllAsRead()
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            return Ok(new MarkAllNotificationsReadResponseDto
            {
                UnreadCount = await _notificationsService.MarkAllAsReadAsync(userId.Value)
            });
        }

        [HttpPost("{id:int}/read")]
        public async Task<ActionResult<MarkNotificationReadResponseDto>> MarkAsRead(int id)
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            var notification = await _notificationsService.GetNotificationByIdAsync(id);
            if (notification == null)
                return ApiProblem(StatusCodes.Status404NotFound, "Not Found", "Notification was not found.");

            if (notification.UserId != userId.Value)
                return ApiProblem(StatusCodes.Status403Forbidden, "Forbidden", "You can only mark your own notifications as read.");

            await _notificationsService.SetNotificationAsReadAsync(id);
            var unreadCount = await _notificationsService.GetUnreadNotificationsCountAsync(userId.Value);

            return Ok(new MarkNotificationReadResponseDto
            {
                NotificationId = id,
                UnreadCount = unreadCount
            });
        }
    }
}
