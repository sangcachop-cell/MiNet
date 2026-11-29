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
            var allNotifications = await _context.Notifications.Where(n => n.UserId == userId)
                .OrderBy(n => n.IsRead)
                .ThenByDescending(n => n.DateCreated)
                .ToListAsync();

            return allNotifications;
        }

        public async Task<Notification?> GetNotificationByIdAsync(int notificationId)
        {
            return await _context.Notifications.FirstOrDefaultAsync(n => n.Id == notificationId);
        }

        public async Task SetNotificationAsReadAsync(int notificationId)
        {
            var notificationDb = await _context.Notifications.FirstOrDefaultAsync(n => n.Id == notificationId);

            if (notificationDb != null)
            {
                notificationDb.DateUpdated = DateTime.Now;
                notificationDb.IsRead = true;

                _context.Notifications.Update(notificationDb);
                await _context.SaveChangesAsync();
            }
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
                    message = $"{userFullName} added a coment to your post";
                    break;

                case NotificationType.FriendRequest:
                    message = $"{userFullName} added you as friend";
                    break;

                case NotificationType.FriendRequestApproved:
                    message = $"{userFullName} approved your friendship request";
                    break;

                default:
                    message = "";
                    break;
            }

            return message;
        }
    }
}
