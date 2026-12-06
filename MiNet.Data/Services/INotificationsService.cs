using MiNet.Data.Models;

namespace MiNet.Data.Services
{
    public interface INotificationsService
    {
        Task AddNewNotificationAsync(int userId, string notificationType, string userName, int? postId);

        /// <summary>
        /// Adds a notification with a message that is built by the caller (weekly digest, system
        /// messages). Still pushes the live badge update over SignalR.
        /// </summary>
        Task AddCustomNotificationAsync(int userId, string notificationType, string message, int? postId = null);
        Task<int> GetUnreadNotificationsCountAsync(int userId);
        Task<List<Notification>> GetNotifications(int userId);
        Task<MiNet.Data.Dtos.Api.NotificationsResponseApiDto> GetNotificationsPageAsync(int userId, int skip = 0, int take = 20);
        Task<int> MarkAllAsReadAsync(int userId);
        Task<Notification?> GetNotificationByIdAsync(int notificationId);
        Task SetNotificationAsReadAsync(int notificationId);
    }
}
