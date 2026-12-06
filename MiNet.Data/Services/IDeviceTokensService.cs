using MiNet.Data.Models;

namespace MiNet.Data.Services
{
    public interface IDeviceTokensService
    {
        Task<DeviceToken> RegisterOrUpdateAsync(
            int userId,
            string token,
            string platform,
            string? deviceName,
            long registrationSequence,
            string? expectedStampHash = null);

        Task<bool> UnregisterAsync(
            int userId,
            string token,
            long registrationSequence,
            string? expectedStampHash = null);

        Task<bool> UnregisterByIdAsync(
            int userId,
            int deviceId,
            string? expectedStampHash = null);

        Task<List<DeviceToken>> GetUserTokensAsync(int userId);
        Task RemoveTokensAsync(IEnumerable<string> tokens);
    }
}
