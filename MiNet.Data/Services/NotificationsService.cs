using System.Globalization;
using MiNet.Data.Models;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Hubs;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MiNet.Data.Services
{
    public class NotificationsService : INotificationsService
    {
        private readonly AppDbContext _context;
        private readonly IHubContext<NotificationHub> _hubContext;
        private readonly IPushNotificationService _pushNotificationService;
        private readonly ILogger<NotificationsService> _logger;

        public NotificationsService(
            AppDbContext context,
            IHubContext<NotificationHub> hubContext,
            IPushNotificationService pushNotificationService,
            ILogger<NotificationsService> logger)
        {
            _context = context;
            _hubContext = hubContext;
            _pushNotificationService = pushNotificationService;
            _logger = logger;
        }

        public async Task AddNewNotificationAsync(int userId, string notificationType, string userFullName, int? postId)
        {
            await AddCustomNotificationAsync(userId, notificationType, GetPostMessage(notificationType, userFullName), postId);
        }

        public async Task AddCustomNotificationAsync(int userId, string notificationType, string message, int? postId = null)
        {
            var newNotification = new Notification()
            {
                UserId = userId,
                Message = message,
                Type = notificationType,
                IsRead = false,
                PostId = postId,
                DateCreated = DateTime.Now,
                DateUpdated = DateTime.Now
            };

            await _context.Notifications.AddAsync(newNotification);
            await _context.SaveChangesAsync();

            var notificationNumber = await GetUnreadNotificationsCountAsync(userId);

            await _hubContext.Clients.User(userId.ToString())
                .SendAsync("ReceiveNotification", notificationNumber);
            await _hubContext.Clients.User(userId.ToString())
                .SendAsync("ReceiveNotificationEvent", new
                {
                    unreadCount = notificationNumber,
                    type = notificationType ?? string.Empty,
                    postId
                });

            try
            {
                var data = new Dictionary<string, string>
                {
                    ["type"] = notificationType ?? string.Empty,
                    ["notificationId"] = newNotification.Id.ToString(CultureInfo.InvariantCulture)
                };

                if (postId.HasValue)
                {
                    data["postId"] = postId.Value.ToString(CultureInfo.InvariantCulture);
                }

                using var pushCts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                await _pushNotificationService.SendToUserAsync(userId, "MiNet", message, data, pushCts.Token);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "Failed to send push notification for notification {NotificationId} to user {UserId}.",
                    newNotification.Id,
                    userId);
            }
        }

        public async Task<int> GetUnreadNotificationsCountAsync(int userId)
        {
            var count = await _context.Notifications
                .Where(n => n.UserId == userId && !n.IsRead)
                .CountAsync();

            return count;
        }

        public async Task<List<Notification>> GetNotifications(int userId)
        {
            var allNotifications = await _context.Notifications.AsNoTracking()
                .Where(n => n.UserId == userId)
                .OrderBy(n => n.IsRead)
                .ThenByDescending(n => n.DateCreated)
                .ThenByDescending(n => n.Id)
                .Take(50)
                .ToListAsync();

            return allNotifications;
        }

        public async Task<Notification?> GetNotificationByIdAsync(int notificationId)
        {
            return await _context.Notifications.FirstOrDefaultAsync(n => n.Id == notificationId);
        }

        public async Task<MiNet.Data.Dtos.Api.NotificationsResponseApiDto> GetNotificationsPageAsync(
            int userId, int skip = 0, int take = 20)
        {
            (skip, take) = ParityQueries.Page(skip, take);
            var query = _context.Notifications.AsNoTracking().Where(n => n.UserId == userId);
            var totalCount = await query.CountAsync();
            var unreadCount = await query.CountAsync(n => !n.IsRead);
            var items = skip >= totalCount ? new List<Notification>() : await query
                .OrderByDescending(n => n.DateCreated).ThenByDescending(n => n.Id)
                .Skip(skip).Take(take).ToListAsync();
            return new MiNet.Data.Dtos.Api.NotificationsResponseApiDto
            {
                TotalCount = totalCount,
                UnreadCount = unreadCount,
                Skip = skip,
                Take = take,
                Items = items.Select(n => new MiNet.Data.Dtos.Api.NotificationApiDto
                {
                    Id = n.Id,
                    Message = n.Message ?? string.Empty,
                    IsRead = n.IsRead,
                    Type = n.Type ?? string.Empty,
                    PostId = n.PostId,
                    DateCreated = n.DateCreated,
                    DateUpdated = n.DateUpdated
                }).ToList()
            };
        }

        public async Task<int> MarkAllAsReadAsync(int userId)
        {
            // Notifications arriving after this snapshot retain their unread state.
            var cutoffId = await _context.Notifications.Where(n => n.UserId == userId)
                .MaxAsync(n => (int?)n.Id) ?? 0;
            var now = DateTime.Now;
            await _context.Notifications.Where(n => n.UserId == userId && n.Id <= cutoffId && !n.IsRead)
                .ExecuteUpdateAsync(setters => setters.SetProperty(n => n.IsRead, true)
                    .SetProperty(n => n.DateUpdated, now));
            return await PublishUnreadCountAsync(userId);
        }

        public async Task SetNotificationAsReadAsync(int notificationId)
        {
            var userId = await _context.Notifications.Where(n => n.Id == notificationId)
                .Select(n => (int?)n.UserId).FirstOrDefaultAsync();
            if (!userId.HasValue)
                return;
            var now = DateTime.Now;
            await _context.Notifications.Where(n => n.Id == notificationId && !n.IsRead)
                .ExecuteUpdateAsync(setters => setters.SetProperty(n => n.IsRead, true)
                    .SetProperty(n => n.DateUpdated, now));
            await PublishUnreadCountAsync(userId.Value);
        }

        private async Task<int> PublishUnreadCountAsync(int userId)
        {
            var unread = await GetUnreadNotificationsCountAsync(userId);
            await _hubContext.Clients.User(userId.ToString()).SendAsync("ReceiveNotification", unread);
            await _hubContext.Clients.User(userId.ToString()).SendAsync("ReceiveNotificationEvent", new
            {
                unreadCount = unread,
                type = "ReadUpdated",
                postId = (int?)null
            });
            return unread;
        }

        private string GetPostMessage(string notificationType, string userFullName)
        {
            var message = "";

            switch (notificationType)
            {
                case NotificationType.Like:
                    message = $"{userFullName} liked your post";
                    break;

                case NotificationType.Favorite:
                    message = $"{userFullName} favorited your post";
                    break;

                case NotificationType.Comment:
                    message = $"{userFullName} added a comment to your post";
                    break;

                case NotificationType.FriendRequest:
                    message = $"{userFullName} added you as friend";
                    break;

                case NotificationType.FriendRequestApproved:
                    message = $"{userFullName} approved your friendship request";
                    break;

                default:
                    message = $"{userFullName} interacted with you";
                    break;
            }

            return message;
        }
    }
}
