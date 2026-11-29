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
        public async Task<ActionResult<NotificationsResponseApiDto>> GetNotifications()
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            var notifications = await _notificationsService.GetNotifications(userId.Value);
            var unreadCount = notifications.Count(n => !n.IsRead);

            return Ok(new NotificationsResponseApiDto
            {
                UnreadCount = unreadCount,
                Items = notifications.Select(n => new NotificationApiDto
                {
                    Id = n.Id,
                    Message = n.Message ?? string.Empty,
                    IsRead = n.IsRead,
                    Type = n.Type ?? string.Empty,
                    PostId = n.PostId,
                    DateCreated = n.DateCreated,
                    DateUpdated = n.DateUpdated
                }).ToList()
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
