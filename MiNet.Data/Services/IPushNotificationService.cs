namespace MiNet.Data.Services
{
    public interface IPushNotificationService
    {
        Task SendToUserAsync(
            int userId,
            string title,
            string body,
            Dictionary<string, string>? data = null,
            CancellationToken cancellationToken = default);
    }
}
